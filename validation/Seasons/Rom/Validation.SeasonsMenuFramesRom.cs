namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsInventoryFramesRom() => ReplaySeasonsMenuFrames(rings: false);
    [Godot.IgnoreMember]
    private void ValidateSeasonsRingFramesRom() => ReplaySeasonsMenuFrames(rings: true);

    private void ReplaySeasonsMenuFrames(bool rings)
    {
        const int inventoryMenu = 1, ringMenu = 4, listMode = 1;
        const int activeState = 0xcbcd, inventoryPage = 0xcbcf, ringPage = 0xcbb6, direction = 0xcbbc;
        const int inventoryScrolling = 3, ringScrolling = 2, windowX = 0xc48f;
        const int buttonA = 1, select = 4, start = 8, left = 0x20, right = 0x10;
        const int allRings = 64, lastPage = 3, settle = 3, seedPanelUpdates = 26;
        const int horonVillage = 0xe8, roomStateModifier = 0xcc4e, loadingRoomPack = 0xcc61;
        const byte fullRingBox = 3, scrollLeft = 0xff, scrollRight = 1;
        foreach (bool batched in BothRomHostSchedules)
        {
            var root = StartSeasonsAfterImpa(batched);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                s.LoadRoom(horonVillage, 0, spawn: false);
                s.Save.SetTextSpeed(4);
                s.Save.WriteField("wRingBoxLevel", fullRingBox);
                for (int ring = 0; ring < allRings; ring++) s.Inventory.GrantAppraisedRingForDebug(ring);
                for (int slot = 0; slot < s.Inventory.RingBoxCapacity; slot++)
                    s.Inventory.SetRingBoxSlotFromList(slot, slot);
                s.Inventory.EquipRingAt(0);
                if (!rings)
                {
                    s.Inventory.GiveTreasure(TreasureId.Sword, 1);
                    s.Inventory.GiveTreasure(TreasureId.Shield, 1);
                    s.Inventory.GiveTreasure(TreasureId.SeedSatchel, 1);
                    s.Inventory.GiveTreasure(TreasureId.EmberSeeds, 8);
                    s.Inventory.GiveTreasure(TreasureId.ScentSeeds, 8);
                    s.Inventory.GiveTreasure(TreasureId.MakuSeed, 0);
                }

                // Both sides start at menu state zero after the entry fade. Native loaders own
                // the retained HUD, tilemaps, palettes, DMA transfers and text thread.
                var rom = new MenuRom(s.Save, s.Room);
                rom[roomStateModifier] = s.Memory.ReadField("wRoomStateModifier");
                rom[loadingRoomPack] = s.Memory.ReadField("wLoadingRoomPack");
                rom.EnableVramDmaTransfers();
                rom.LoadHudGraphics();
                rom.SaveGraphicsBeforeMenu();
                if (rings) s.RingMenu.OpenImmediatelyForValidation(RingMenuMode.List, static () => { });
                else s.Menus!.Inventory.OpenImmediatelyForValidation();
                rom.OpenImmediately(rings ? ringMenu : inventoryMenu, rings ? listMode : 0);
                rom.AdvanceText();

                int update = 0;
                var coverage = MenuPixelCoverage.None;
                var edges = new HashSet<int>();
                string scenario = $"Seasons {(rings ? "ring list" : "inventory")} batched={batched}";
                void Step(int count = 1, int pressed = 0)
                {
                    int edge = pressed;
                    app.Step(count, Vector2.Zero, MenuRomActions(pressed), MenuRomActions(pressed), batched, () =>
                    {
                        rom.Update(edge, pressed, ++update);
                        edge = 0;
                        if (!rings) rom.PublishHudGraphics();
                        rom.AdvanceText();
                        string at = $"{scenario} update={update} WX=${rom[windowX]:x2}";
                        bool scrolling = rom[activeState] == (rings ? ringScrolling : inventoryScrolling);
                        if (scrolling) edges.Add(rom[windowX]);
                        if (rings)
                        {
                            var screen = s.RingMenuScreen;
                            FailIf(!screen.Visible || screen.PageTransitionActive != scrolling || screen.RequestedPage != rom[ringPage],
                                $"{at} page {screen.RequestedPage}/{rom[ringPage]}, scrolling {screen.PageTransitionActive}/{scrolling}.");
                            CompareRingFramePixelsRom(rom, RingMenuMode.List, at, screen, s.Hud, s.Dialogue);
                        }
                        else
                        {
                            var screen = s.InventoryScreen;
                            FailIf(!screen.Visible || screen.PageTransitionActive != scrolling ||
                                !scrolling && (int)screen.Subscreen != rom[inventoryPage],
                                $"{at} page {screen.Subscreen}/{rom[inventoryPage]}, scrolling {screen.PageTransitionActive}/{scrolling}.");
                            using Image frame = screen.ComposeImage();
                            var pixels = CompareMenuFramePixelsRom(rom, frame, at);
                            if (scrolling) coverage |= pixels;
                        }
                    });
                }

                Step(settle);
                if (rings)
                {
                    Step(pressed: buttonA); // Move from the box to the list's first column.
                    Step(settle);
                    Scroll(left, scrollLeft, lastPage);
                    Scroll(select, scrollRight, 0);
                    void Scroll(int key, int delta, int destination)
                    {
                        edges.Clear();
                        Step(pressed: key);
                        FailIf(rom[activeState] != ringScrolling || rom[direction] != delta,
                            $"{scenario} expected page direction ${delta:x2}, got ${rom[direction]:x2}.");
                        Step(1 + RingMenuScreen.PageScrollUpdates + settle);
                        FailIf(s.RingMenuScreen.Page != destination || edges.Count < RingMenuScreen.PageScrollUpdates,
                            $"{scenario} expected page {destination}, got {s.RingMenuScreen.Page} across {edges.Count} window positions.");
                    }
                }
                else
                {
                    var screen = s.InventoryScreen;
                    FailIf(s.Inventory.StorageItemAt(screen.Cursor) != TreasureId.SeedSatchel, "Expected the Seed Satchel under the cursor.");
                    Step(pressed: buttonA);
                    Step(seedPanelUpdates);
                    FailIf(!screen.ItemSubmenuReady, "Seasons seed panel failed to expand.");
                    Step(pressed: right);
                    Step();
                    Step(pressed: start);
                    Step(settle);
                    foreach (var target in new[] { InventorySubscreen.SecondaryItems, InventorySubscreen.EssencesAndSave, InventorySubscreen.Items })
                    {
                        edges.Clear();
                        Step(pressed: select);
                        Step(InventoryScreen.PageScrollUpdates + settle);
                        FailIf(screen.Subscreen != target || edges.Count < InventoryScreen.PageScrollUpdates - 1,
                            $"{scenario} expected {target}, got {screen.Subscreen} across {edges.Count} window positions.");
                        if (target == InventorySubscreen.SecondaryItems)
                            CompareSeasonsRingMarkerPriority(rom, screen, scenario);
                    }
                    const MenuPixelCoverage required = MenuPixelCoverage.VisibleObject | MenuPixelCoverage.HudPriority;
                    FailIf((coverage & required) != required, $"{scenario} missing visible or masked sprites, observed {coverage}.");
                }
                FailIf(rom.VramDmaTransfers == 0, $"{scenario} did not publish any native VRAM transfers.");
            }
            finally { root.Free(); }
        }
    }

    private void CompareSeasonsRingMarkerPriority(MenuRom rom, InventoryScreen screen, string scenario)
    {
        // The normal ring tiles lack priority. For a second composition of the same
        // executed frame, set only bit 7 under the E marker in both private maps.
        // This exercises InventoryScreen's own OBJ pass independently of the HUD.
        const int lcdc = 0xc48b, scy = 0xc48c, bgMapSelect = 0x08, attributes = 1;
        const int ringX = 32, ringY = 96, tileSize = 8, stride = 32, priority = 0x80;
        int map = (rom[lcdc] & bgMapSelect) == 0 ? 0x9800 : 0x9c00;
        // The native map starts below the HUD (gfxRegisterStates $03, SCY=$f0).
        int address = map + ((ringY + rom[scy]) & 0xff) / tileSize * stride + ringX / tileSize;
        var ringMap = SomariaPrivate<byte[]>(screen, "_ringMap");
        byte original = rom.MapGfx(attributes, address);
        FailIf((original & priority) != 0 || ringMap[0] != rom.MapGfx(0, address) || ringMap[1] != original,
            $"{scenario} unexpected Friendship Ring tile/attributes at ${address:x4}.");
        try
        {
            ringMap[1] |= priority; // First tile of Friendship Ring $00 in box slot zero.
            rom.SetMapAttribute(address, (byte)(original | priority));
            using Image masked = screen.ComposeImage();
            var pixels = CompareMenuFramePixelsRom(rom, masked, scenario + " priority behind equipped marker");
            FailIf((pixels & MenuPixelCoverage.BackgroundPriority) == 0,
                $"{scenario} no nonzero background shade hid a distinct marker pixel.");
        }
        finally
        {
            ringMap[1] = original;
            rom.SetMapAttribute(address, original);
        }
    }
}

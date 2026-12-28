namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsFloodgateKeeperRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Inventory.GiveTreasure(TreasureId.Sword, 1);
            s.Inventory.EquipA(ItemId.Sword);
            void Step() => app.Step(1, Vector2.Zero);
            void Until(Func<bool> done, string expected, int limit = 160)
            {
                for (int i = 0; i < limit && !done(); i++) Step();
                FailIf(!done(), $"Floodgate keeper: expected {expected}, room {s.Rooms.ActiveGroup}:{s.RoomId:x2}, Link {s.Link.Position}, text {s.Dialogue.SourceTextId:x4}, mask {s.DisabledObjects:x2}.");
            }
            void Talk(int expected)
            {
                s.Link.WarpTo(new(0x28, 0x55)); s.Link.Face(Vector2I.Up);
                app.Step(3, Vector2.Zero);
                app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                Until(() => s.Dialogue.IsOpen, $"TX_{expected:x4}", 12);
                FailIf(s.Dialogue.SourceTextId != expected, $"Keeper showed TX_{s.Dialogue.SourceTextId:x4}, expected TX_{expected:x4}.");
                s.Dialogue.Close();
                app.Step(4, Vector2.Zero);
            }
            void EnterHouse()
            {
                s.Link.WarpTo(new(0x48, 0x46));
                for (int i = 0; i < 48 && !s.Transitions.IsTransitioning; i++) app.Step(1, Vector2.Up);
                FailIf(!s.Transitions.IsTransitioning, "The house door at $0:62 tile $34 did not start its warp.");
                Until(() => !s.Transitions.IsTransitioning, "house arrival");
                FailIf(s.Rooms.ActiveGroup != 3 || s.RoomId != 0xb5, "The keeper's doorway must arrive in $3:b5.");
                app.Step(4, Vector2.Zero);
            }

            s.LoadRoom(0x62, 0);
            FailIf(s.Room.GetPackedStorageMetatile(0x27) != 0xfd, "Expected deep water outside the undrained house.");
            EnterHouse();
            FailIf(s.Room.GetPackedStorageMetatile(0x37) != 0xfa || s.Entities.Entities<GroundTreasurePickup>().Any(),
                "The house must start with a puddle and no exposed key.");
            // loadGfxHeader($7c) supplies the switch tiles at $8820-$884f before the vase upload at $8860.
            var graphicsRom = new FrontendRom(OracleGame.Seasons) { VramDmaTransfersEnabled = true };
            byte[] loadIndoors = [0x3e, 0x7c, 0xc3, 0x02, 0x06];
            for (int i = 0; i < loadIndoors.Length; i++) graphicsRom[0xc100 + i] = loadIndoors[i];
            graphicsRom.Call(0xc100, 0);
            using (var graphics = s.Room.CaptureLiveGraphics())
            {
                for (int tile = 2; tile <= 4; tile++)
                for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                {
                    int at = 0x8800 + tile * 16 + y * 2;
                    int shade = ((graphicsRom.VramByte(1, at) >> (7 - x)) & 1) |
                        (((graphicsRom.VramByte(1, at + 1) >> (7 - x)) & 1) << 1);
                    FailIf(OracleGraphicsData.PaletteShade(graphics.GetPixel(tile * 8 + x, y), false) != shade,
                        $"Floodgate switch graphics differ from the US ROM at VRAM ${at:x4}, column {x}.");
                }
            }
            Talk(0x2400);
            var rom = new DialogueRom(s.Save);
            rom[0xcc49] = 3; rom[0xcc4c] = 0xb5;
            rom[0xd00b] = 0x68; rom[0xd00d] = 0x78;
            rom[0xcf37] = 0xfa;
            rom.AddNpc(2, 0x6b, 1, 0x78, 0x38);
            rom.AddNpc(3, 0x6b, 4, 0x78, 0x38);
            rom.InitializeNpcInteractions();

            s.Link.WarpTo(new(0x78, 0x68)); s.Link.Face(Vector2I.Right);
            app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
            Until(() => s.Memory.ReadField("wSwitchState") == 1, "sword contact with PART_SWITCH", 24);
            // updateAllObjects runs PARTs before INTERACTIONs. The port has already consumed
            // the part's switch write in the interaction pass of the sword-contact frame.
            rom[0xcc32] = 1;
            rom.InitializeNpcInteractions();
            var drain = s.Entities.EntityAdapters<SeasonsFloodgateRoomEntity>().Single(actor => actor.Npc.Record.SubId == 1);
            for (int i = 0; i < 120; i++)
            {
                rom.InitializeNpcInteractions(); Step();
                FailIf((!drain.Finished && drain.Npc.Visible) != ((rom[0xd25a] & 0x80) != 0),
                    $"Drain animation visibility disagrees with the ROM on update {i + 1}.");
                FailIf((s.Save.GetRoomFlags(3, 0xb5) & 0x40) != (rom[0xc8b5] & 0x40) ||
                    s.Room.GetPackedStorageMetatile(0x37) != rom[0xcf37] ||
                    s.Memory.ReadField("wSwitchState") != rom[0xcc32] || s.DisabledObjects != rom[0xcca4],
                    $"Drain update {i + 1}: flags {s.Save.GetRoomFlags(3,0xb5):x2}/{rom[0xc8b5]:x2}, tile {s.Room.GetPackedStorageMetatile(0x37):x2}/{rom[0xcf37]:x2}, mask {s.DisabledObjects:x2}/{rom[0xcca4]:x2}, switch {s.Memory.ReadField("wSwitchState")}/{rom[0xcc32]} (port/ROM).");
            }
            var keyController = s.Entities.EntityAdapters<SeasonsFloodgateRoomEntity>().Single(actor => actor.Npc.Record.SubId == 4);
            var tracedKey = TasObjectSlots.Capture(s.Engine!, s.Link, true).Slots["interaction"]
                .Single(slot => slot.address == 0xd040 + s.Entities.InteractionSlots.RequireIndex(keyController) * 256);
            FailIf(!keyController.Npc.IsLogicOnly || Convert.ToInt32(tracedKey.fields["anim_counter"]) != rom[0xd360] ||
                Convert.ToInt32(tracedKey.fields["anim_parameter"]) != rom[0xd361],
                "The floodgate key script never initializes native animation or graphics.");
            var key = s.Entities.Entities<GroundTreasurePickup>().Single();
            FailIf(key.Position != new Vector2(0x78, 0x38) || s.Room.GetPackedStorageMetatile(0x37) != 0xaa,
                "The drained pool must expose the key at the native treasure position.");
            s.LoadRoom(0x62, 0);
            FailIf(s.Room.GetPackedStorageMetatile(0x27) == 0xfd, "The outside pool must drain with the house.");
            EnterHouse();
            key = s.Entities.Entities<GroundTreasurePickup>().Single();
            s.Link.WarpTo(key.Position);
            rom[0xd00d] = 0x78; rom[0xd00b] = 0x38;
            int NativeText()
            {
                for (int i = 0; i < 120 && !rom.Active; i++) rom.InitializeNpcInteractions();
                FailIf(!rom.Active, "The ROM keeper/key failed to open its next textbox.");
                return rom.Word(0xcba2) - 0x400;
            }
            Until(() => s.Dialogue.IsOpen, "key pickup");
            FailIf(!s.Save.HasTreasure(SeasonsTreasureId.FloodgateKey) || s.Dialogue.SourceTextId != 0x43 ||
                s.Dialogue.SourceTextId != NativeText() || (rom[0xc8b5] & OracleSaveData.RoomFlagItem) == 0,
                "The exposed key must grant TREASURE_FLOODGATE_KEY and show TX_0043.");
            s.Dialogue.Close();
            rom[0xcba0] = 0;
            Until(() => s.Dialogue.IsOpen, "keeper reaction");
            FailIf(s.Dialogue.SourceTextId != 0x2401 || s.Dialogue.SourceTextId != NativeText(),
                "The keeper must react with TX_2401.");
            // TX_2401 continues into TX_2402 after a stop and newline. Compare each
            // fully printed page before pressing A, including the first directions page.
            const int pageReadUpdates = 180;
            for (int page = 1; page <= 4; page++)
            {
                app.Step(pageReadUpdates, Vector2.Zero);
                for (int frame = 0; frame < pageReadUpdates; frame++)
                    rom.AdvanceText(0, 0);
                FailIf(!s.Dialogue.IsOpen || !rom.Active || s.Dialogue.VisibleGlyphCount != rom.GlyphCount,
                    $"Keeper page {page}: port shows {s.Dialogue.VisibleGlyphCount} glyphs, ROM shows {rom.GlyphCount}.");
                app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                rom.AdvanceText(1, 1);
            }
            Step();
            rom.AdvanceText(0, 0);
            FailIf(s.Dialogue.IsOpen || rom.Active, "The fourth keeper page must dismiss the textbox.");
            Until(() => s.DisabledObjects == 0 && s.Memory.ReadField("wMenuDisabled") == 0, "input release");
            s.LoadRoom(0x62, 0);
            EnterHouse();
            Talk(0x2402);
            FailIf(s.Entities.Entities<GroundTreasurePickup>().Any() || !s.Save.HasRoomFlag(2, 0xb5, OracleSaveData.RoomFlagItem) ||
                s.Save.HasRoomFlag(0, 0x81, OracleSaveData.RoomFlag80),
                "Collecting the key must persist across the house flag aliases and leave the outdoor floodgate closed.");
        }
        finally { root.Free(); }
    }
}

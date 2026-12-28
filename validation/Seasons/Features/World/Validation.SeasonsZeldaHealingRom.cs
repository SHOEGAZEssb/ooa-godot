namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsZeldaHealingRom()
    {
        foreach (bool batched in BothRomHostSchedules) ReplaySeasonsZeldaHealing(batched);
    }

    private void ReplaySeasonsZeldaHealing(bool batched)
    {
        // group1Map82ObjectData is reached via group3WarpDestTable. Impa occupies the first slot.
        const byte group = 3, room = 0x82, zelda = 0x44, subId = 9, slot = 3;
        const int page = 0xd300, enabled = 0x40, id = 0x41, variant = 0x42, wait = 0x46, angle = 0x49, full = 0x7f;
        const int linkedGame = 0xcc01, activeGroup = 0xcc49, activeRoom = 0xcc4c, scrollMode = 0xcd00;
        const int health = 0xc6a2, displayed = 0xcbe4, disabled = 0xcca4, menu = 0xcc02;
        const int textActive = 0xcba0, textIndex = 0xcba2, textOffset = 0x400;
        const int healing = 0x050c, healthy = 0x050d, repeat = 0x050e, settle = 8, timeout = 120;
        const int zeldaX = 0x60, zeldaY = 0x28, talkDistance = 11, missingQuarters = 5;
        var root = StartSeasonsAfterImpa(batched);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            var (graphics, tileBase) = LoadSeasonsNpcGraphics(zelda, subId);
            foreach (bool rescued in new[] { false, true })
            foreach (bool seen in new[] { false, true })
                Visit(rescued, seen, linked: true, injured: true);
            Visit(true, false, linked: true, injured: false);
            Visit(true, false, linked: false, injured: true);
            CheckCanopyRefill();

            void CheckCanopyRefill()
            {
                // Isolate the other caller of checkheartdisplayupdated at the end of the canopy stream.
                const byte canopy = 2, destination = 0x5d, blessing = 8;
                const int first = 0xd200, blessingText = 0x0607, approachTimeout = 360, postRefillWait = 30;
                s.Memory.SetField("wIsLinkedGame", 1);
                s.Save.SetGlobalFlag(SeasonsGlobalFlag.GotMakuSeed);
                s.Save.SetGlobalFlag(SeasonsGlobalFlag.ZeldaKidnappedSeen, false);
                s.Inventory.SetScriptedHealth(s.Inventory.MaxHealthQuarters - missingQuarters);
                s.StatusBar.SynchronizeHealth();
                s.LoadRoom(destination, 0, group: canopy, spawn: false);
                s.Link.WarpTo(new Vector2(80, 104));
                s.Link.Face(Vector2I.Up);
                var source = NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).PlacementInstruction(canopy, destination, null, zelda, blessing);
                var actor = new SeasonsMakuVisitor(s, new(), source, s.Room);
                FailIf(s.Entities.TryAllocateInteraction(() => actor) == null, "Missing $44:$08 canopy interaction slot.");
                var rom = new BraceletRom(s.Room, s.Link.Position, ObjectDirection.Up, s.Inventory.ActiveRing, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom.SetNativeByte(activeGroup, canopy);
                rom.SetNativeByte(activeRoom, destination);
                rom.SetNativeByte(scrollMode, 1);
                rom.SetNativeByte(linkedGame, 1);
                rom.SetNativeByte(displayed, (byte)s.Inventory.HealthQuarters);
                rom.InitializeWalkingAnimation();
                // This row inherits opcode $02 from the preceding Impa row in mainData.s.
                const byte positioned = 0xf2, end = 0xff;
                rom.ParseObjectStream([positioned, zelda, blessing, 0x90, 0x68, end]);
                for (int i = 0; i < approachTimeout && !s.Dialogue.IsOpen; i++) Step();
                FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != blessingText ||
                    rom.ReadNativeByte(textActive) == 0 || rom.Word(textIndex) != blessingText + textOffset,
                    $"Seasons $2:$5d expected the $44:$08 blessing TX_0607, got TX_{s.Dialogue.SourceTextId:x4}/ROM TX_{rom.Word(textIndex) - textOffset:x4}.");
                s.Dialogue.Close();
                rom.SetNativeByte(textActive, 0);
                for (int i = 0; i < timeout; i++)
                {
                    Step();
                    FailIf(actor.ReadByte(wait) != rom[first + wait] || s.StatusBar.DisplayedHealth != rom.ReadNativeByte(displayed) ||
                        s.Inventory.HealthQuarters != rom.ReadNativeByte(health),
                        $"Seasons $44:$08 after TX_0607 update {i} wait {actor.ReadByte(wait)}/{rom[first + wait]}, hearts {s.StatusBar.DisplayedHealth}/{rom.ReadNativeByte(displayed)}.");
                    if (rom[first + wait] == postRefillWait) break;
                }
                FailIf(rom[first + wait] != postRefillWait || s.StatusBar.DisplayedHealth != s.Inventory.MaxHealthQuarters,
                    "Seasons $44:$08 did not enter its post-refill wait at full health.");

                void Step() => app.Step(1, Vector2.Zero, batched: batched, afterUpdate: () =>
                    rom.UpdateLinkItems(s.FrameCounter, 0, interactions: true, statusBar: true));
            }

            void Visit(bool rescued, bool seen, bool linked, bool injured)
            {
                string scenario = $"Seasons $3:$82 $44:$09 saved={rescued} villagers={seen} linked={linked} injured={injured} batched={batched}";
                s.Memory.SetField("wIsLinkedGame", (byte)(linked ? 1 : 0));
                s.Save.SetGlobalFlag(SeasonsGlobalFlag.ZeldaSavedFromVire, rescued);
                s.Save.SetGlobalFlag(SeasonsGlobalFlag.ZeldaVillagersSeen, seen);
                int initial = s.Inventory.MaxHealthQuarters - (injured ? missingQuarters : 0);
                s.Inventory.SetScriptedHealth(initial);
                s.StatusBar.SynchronizeHealth();
                s.LoadRoom(room, 0, group: group);
                s.Link.WarpTo(new Vector2(zeldaX, zeldaY + talkDistance));
                s.Link.Face(Vector2I.Up);
                var rom = new BraceletRom(s.Room, s.Link.Position, ObjectDirection.Up, s.Inventory.ActiveRing, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom.SetNativeByte(activeGroup, group);
                rom.SetNativeByte(activeRoom, room);
                rom.SetNativeByte(scrollMode, 1);
                rom.SetNativeByte(linkedGame, s.Memory.ReadField("wIsLinkedGame"));
                rom.SetNativeByte(displayed, (byte)initial);
                rom.InitializeWalkingAnimation();
                rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(group, room));
                FailIf(rom[page + id] != zelda || rom[page + variant] != subId ||
                    s.Entities.InteractionSlots.Resolve(slot) is not NativeNpcRoomEntity { Npc.Record.Id: zelda, Npc.Record.SubId: subId },
                    $"{scenario} missing placed actor before initialization.");
                int update = 0;
                bool locked = false, recovering = false, waited = false;
                Step(settle);
                FailIf((rom[page + enabled] != 0) != (rescued && !seen), $"{scenario} unexpected visibility.");
                if (!rescued || seen) return;
                var actor = (NativeNpcRoomEntity)s.Entities.InteractionSlots.Resolve(slot)!;
                FailIf(!actor.Npc.Visible || !actor.Npc.ScriptButtonSensitive, $"{scenario} must accept A.");
                var frames = SomariaPrivate<List<NpcCharacterAnimationFrame>>(actor.Npc, "_scriptAnimation");
                var pose = frames[actor.Npc.CurrentAnimationFrame];
                CompareSeasonsInteractionPixels(rom, graphics, pose.Texture, pose.Offset, page + enabled, scenario, tileBase);
                Talk(injured ? healing : healthy);
                Step(timeout);
                FailIf(locked != injured || recovering != injured || !waited || s.DisabledObjects != 0 ||
                    s.Inventory.HealthQuarters != s.Inventory.MaxHealthQuarters || s.StatusBar.DisplayedHealth != s.Inventory.HealthQuarters,
                    $"{scenario} expected refill and release only for injured Link, then the script wait.");
                Talk(repeat);
                Step(settle);

                void Talk(int expected)
                {
                    Step(1, press: true);
                    for (int i = 0; i < settle && !s.Dialogue.IsOpen; i++) Step(1);
                    FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != expected,
                        $"{scenario} expected TX_{expected:x4}, got TX_{s.Dialogue.SourceTextId:x4}.");
                    // Both scripts receive dismissal here. Textbox pacing is outside this replay.
                    s.Dialogue.Close();
                    rom.SetNativeByte(textActive, 0);
                }

                void Step(int count, bool press = false)
                {
                    string[] buttons = press ? ["attack"] : [];
                    app.Step(count, Vector2.Zero, buttons, buttons, batched, () =>
                    {
                        rom.UpdateLinkItems(s.FrameCounter, press ? 1 : 0, interactions: true, statusBar: true);
                        update++;
                        void Compare(string field, int actual, int expected) =>
                            FailIf(actual != expected, $"{scenario} update {update} {field} ${actual:x2}/ROM ${expected:x2}.");
                        var npc = s.Entities.InteractionSlots.Resolve(slot) as NativeNpcRoomEntity;
                        Compare("presence", npc is { Finished: false } ? 1 : 0, rom[page + enabled] == 0 ? 0 : 1);
                        if (npc is not { Finished: false }) return;
                        Compare("angle", npc.ReadByte(angle), rom[page + angle]);
                        Compare("full flag", npc.ReadByte(full), rom[page + full]);
                        Compare("wait", npc.ReadByte(wait), rom[page + wait]);
                        Compare("health", s.Inventory.HealthQuarters, rom.ReadNativeByte(health));
                        Compare("displayed hearts", s.StatusBar.DisplayedHealth, rom.ReadNativeByte(displayed));
                        Compare("objects", s.DisabledObjects, rom.ReadNativeByte(disabled));
                        Compare("menu", s.Memory.ReadField("wMenuDisabled"), rom.ReadNativeByte(menu));
                        int text = rom.ReadNativeByte(textIndex) + (rom.ReadNativeByte(textIndex + 1) << 8) - textOffset;
                        Compare("text", s.Dialogue.IsOpen ? s.Dialogue.SourceTextId ?? -1 : 0, rom.ReadNativeByte(textActive) != 0 ? text : 0);
                        locked |= rom.ReadNativeByte(disabled) != 0;
                        recovering |= rom.ReadNativeByte(displayed) < rom.ReadNativeByte(health);
                        waited |= rom[page + wait] != 0;
                    });
                }
            }
        }
        finally { root.Free(); }
    }
}

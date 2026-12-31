namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsSunkenCityRescueRom()
    {
        int fixture = 0;
        foreach (var (essences, flags, permanent, flippers, completed, bombs) in new (byte, byte, bool, bool, bool, byte)[] {
            (4, 0x20, false, false, false, 0x12), (4, 0x24, false, false, false, 0),
            (0, 0x20, false, false, false, 0), (4, 0, false, false, false, 0),
            (4, 0x20, true, true, false, 0), (4, 0x20, false, true, false, 0),
            (4, 0x60, false, false, true, 0), (4, 0xbf, false, false, false, 0) })
        foreach (bool batched in RomHostSchedules(fixture++))
        foreach (bool enterHouse in bombs == 0 ? new[] { false } : new[] { false, true })
        {
            var root = StartSeasonsAfterImpa(false);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                s.Inventory.AssignAnimalCompanion(permanent ? 0x0c : 0x0b);
                s.Save.WriteField("wEssencesObtained", essences);
                s.Save.WriteField("wDimitriState", flags);
                if (flippers) s.Inventory.GiveTreasure(TreasureId.Flippers, 0);
                if (completed) s.Save.SetGlobalFlag(0x28);
                s.Save.WriteField("wNumBombs", bombs);
                var reference = s.Save.Copy();
                if (bombs != 0)
                {
                    // visit the rest house before loading $6d. Keep the two save images independent.
                    s.Save.WriteField("wDimitriState", 0);
                    reference.WriteField("wDimitriState", 0);
                    s.LoadRoom(0x6f, 0);
                    var restHouse = new BraceletRom(s.Room, new(0x50, 0x38), 0, 0xff, game: OracleGame.Seasons);
                    restHouse.LoadSave(reference);
                    restHouse.ParseObjectAddress(0x69d6);
                    restHouse.AdvanceInteractions(1);
                    app.Step(1, Vector2.Zero);
                    reference.WriteField("wDimitriState", restHouse.ReadNativeByte(0xc644));
                    FailIf(s.Save.ReadField("wDimitriState") != flags || reference.ReadField("wDimitriState") != flags,
                        "$71:$07 must publish the Sunken City prerequisite on the first update.");
                }
                var start = new Vector2(flippers ? 0x48 : 0x58, 0x46);
                s.Link.WarpTo(start);
                s.LoadRoom(0x6d, 0);
                s.Link.Face(Vector2I.Up);
                var rom = new BraceletRom(s.Room, start, 0, 0xff, game: OracleGame.Seasons);
                rom.LoadSave(reference);
                rom.InitializeWalkingAnimation();
                rom.SetNativeByte(0xcd00, 1);
                rom.ParseObjectAddress(0x69b7);
                var slots = s.Entities.InteractionSlots;
                FailIf(slots.Resolve(4) is not CompanionPresetSpawnerRoomEntity { SubId: 4 } ||
                    slots.Resolve(5) is not SeasonsCompanionInteraction { Npc.Record.SubId: 5 } ||
                    rom[0xd441] != 0x5f || rom[0xd541] != 0x71,
                    "Expected the $5f:$04 preset and $71:$05 controller after both fickle girl placements.");
                var physical=TasObjectSlots.Capture(root._gameplaySession!,s.Link,true).Slots["interaction"][4].fields;
                foreach(var (field,offset) in new (string,int)[]{("enabled",0),("id",1),("subid",2),("state",4)})
                    FailIf(!physical.TryGetValue(field,out var value)||Convert.ToInt32(value)!=rom[0xd440+offset],
                        $"Seasons native placed companion preset {field} differs.");

                int tick = 0;
                void Step(int count = 1, int keys = 0)
                {
                    string[] buttons = keys == 1 ? ["attack"] : keys == 0x10 ? ["move_right"] : [];
                    app.Step(count, keys == 0x10 ? Vector2.Right : Vector2.Zero, buttons, buttons, batched, () =>
                    {
                        rom.UpdateLinkItems(++tick, keys, interactions: true);
                        void Compare(string field, int actual, int expected) =>
                            FailIf(actual != expected, $"0:6d flags ${flags:x2} update {tick} {field} ${actual:x} ROM ${expected:x}.");
                        Compare("flags", s.Save.ReadField("wDimitriState"), rom.ReadNativeByte(0xc644));
                        Compare("bombs", s.Inventory.Bombs, rom.ReadNativeByte(0xc6aa));
                        Compare("disabled", s.DisabledObjects, rom.ReadNativeByte(0xcca4));
                        Compare("menu", s.Memory.ReadField("wMenuDisabled"), rom.ReadNativeByte(0xcc02));
                        Compare("instrument lock", s.Memory.ReadField("wInstrumentsDisabledCounter"), rom.ReadNativeByte(0xcc85));
                        Compare("Link object", s.Memory.ReadField("wLinkObjectIndex"), rom.ReadNativeByte(0xcc48));
                        Compare("dialogue", s.Dialogue.IsOpen ? s.Dialogue.SourceTextId ?? -1 : 0,
                            rom.ReadNativeByte(0xcba0) == 0 ? 0 : rom.Word(0xcba2) - 0x400);
                        Compare("controller", slots.Resolve(5) is SeasonsCompanionInteraction { Finished: false } ? 1 : 0,
                            rom[0xd540] != 0 ? 1 : 0);
                        if (tick == 1 && slots.Resolve(5) is SeasonsCompanionInteraction { Finished: false } controller)
                        {
                            FailIf(!controller.Npc.IsLogicOnly || controller.Npc.Visible,
                                "The native Dimitri rescue script controller never initializes a sprite.");
                            var slot = TasObjectSlots.Capture(root._gameplaySession!, s.Link, true).Slots["interaction"][5];
                            Compare("controller state", Convert.ToInt32(slot.fields["state"]), rom[0xd544]);
                            Compare("controller graphics counter", Convert.ToInt32(slot.fields["anim_counter"]), rom[0xd560]);
                            Compare("controller graphics parameter", Convert.ToInt32(slot.fields["anim_parameter"]), rom[0xd561]);
                        }
                        foreach (int address in new[] { 0xd100, 0xd101, 0xd104, 0xd10b, 0xd10d, 0xd13d })
                            Compare($"${address:x4}", s.Memory.ReadWramByte(address), rom[address]);
                        for (int i = 0; i < 3; i++)
                        {
                            int page = 0xd600 + i * 0x100;
                            var actor = slots.Resolve(6 + i) as SeasonsSunkenCityBully;
                            Compare($"$76:${i:x2}", actor is { Finished: false } ? 1 : 0, rom[page + 0x40] == 0 ? 0 : 1);
                            if (actor is not { Finished: false }) continue;
                            Compare("priority", ObjectDrawPriority.ToVisibleBucket(actor.Npc.ZIndex), rom[page + 0x5a] & 3);
                            Compare("draw Y", (int)actor.Npc.ScriptDrawOffset.Y, unchecked((sbyte)rom[page + 0x4f]));
                            foreach (int offset in new[] { 0x42, 0x44, 0x46, 0x47, 0x48, 0x49, 0x4a, 0x4b, 0x4c, 0x4d,
                                0x4e, 0x4f, 0x50, 0x54, 0x55, 0x70, 0x73, 0x77, 0x78, 0x79 })
                                Compare($"${page + offset:x4}", actor.ReadByte(offset), rom[page + offset]);
                            if (tick != 6) continue;
                            var (graphics, tileBase) = LoadSeasonsNpcGraphics(0x76, i);
                            var pose = SomariaPrivate<List<NpcCharacterAnimationFrame>>(actor.Npc, "_scriptAnimation")[actor.Npc.CurrentAnimationFrame];
                            CompareSeasonsInteractionPixels(rom, graphics, pose.Texture, pose.Offset, page + 0x40, $"$76:${i:x2}", tileBase);
                        }
                    });
                }
                void Show(int text)
                {
                    for (int i = 0; i < 120 && (!s.Dialogue.IsOpen || s.Dialogue.AllowsNativeScriptCommands); i++) Step();
                    FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != text,
                        $"Expected TX_{text:x4} at {tick}, got {s.Dialogue.SourceTextId:x4}, Link {s.Link.Position}.");
                }
                void Close()
                {
                    s.Dialogue.Close();
                    rom.SetNativeByte(0xcba0, 0);
                }
                void Approach(int x, int y, bool fromEast = false)
                {
                    s.Link.WarpTo(new(x, y));
                    s.Link.Face(fromEast ? Vector2I.Left : Vector2I.Up);
                    rom.Word(0xd00a, y << 8); rom.Word(0xd00c, x << 8);
                    rom[0xd008] = (byte)(fromEast ? 3 : 0); rom[0xd009] = (byte)(fromEast ? 0x18 : 0);
                    Step(); Step(keys: 1);
                }
                Step(6);
                if (rom[0xd640] == 0) continue;
                if (flippers)
                {
                    Step(keys: 1); Show(0x2118); Close(); Step();
                    Approach(0x58, 0x46); Show(0x2119); Close(); Step();
                    Approach(0x48, 0x66); Show(0x211a); Close(); Step();
                    continue;
                }
                if ((flags & 4) == 0)
                {
                    foreach (int text in new[] { 0x210e, 0x210f, 0x2110 }) { Show(text); Close(); }
                    Step(3);
                }
                Approach(0x68, 0x46); Show(0x2116); Close(); Step();
                Approach(0x48, 0x36); Show(0x2117); Close(); Step();
                Approach(0x70, 0x28, true); Show(0x2103); Close(); Step(2);
                Approach(0x58, 0x46); Show(0x2111); Close();
                if (bombs == 0)
                {
                    Step(36);
                    FailIf(s.Dialogue.IsOpen || s.DisabledObjects != 0, "No bombs must skip the offer.");
                    continue;
                }
                foreach (int choice in new[] { 1, 0 })
                {
                    Show(0x211c);
                    for (int i = 0; i < 300 && !s.Dialogue.ChoiceCursorVisible; i++) Step(keys: i % 2);
                    FailIf(!s.Dialogue.ChoiceCursorVisible, "TX_211c never offered a choice.");
                    Step();
                    if (choice == 1) Step(keys: 0x10);
                    Step(keys: 1);
                    FailIf(s.Dialogue.SelectedChoice != choice || !s.Dialogue.AllowsNativeScriptCommands,
                        "TX_211c must suspend for the leader to replace the text.");
                    // the ROM fixture runs gameplay only. Supply textOptionCode's selection and suspension.
                    rom.SetNativeByte(0xcba5, (byte)choice);
                    rom.SetNativeByte(0xcba0, 0x80);
                    if (choice == 0) break;
                    Show(0x2114); Close(); Step(3);
                    Step(keys: 1); Show(0x2111); Close();
                }
                Step(2);
                FailIf(rom[0xd679] != 1 || s.Inventory.Bombs != bombs, "The script must request payment before collecting bombs.");
                Step();
                FailIf(s.Inventory.Bombs != 0 || s.Dialogue.SourceTextId != 0x2112,
                    "The leader must collect every bomb on the update that opens TX_2112.");
                Close(); Show(0x2113); Close();
                for (int i = 0; i < 100 && s.DisabledObjects != 0; i++) Step();
                Step();
                FailIf(s.DisabledObjects != 0 || s.Entities.EntityAdapters<SeasonsSunkenCityBully>().Any(a => !a.Finished),
                    "The second child must release control as it leaves the room.");

                // stage the approach from the east after the patrol, then let Link's A-button scan select D1.
                var sounds = s.Sound.AttachPlayRequestAudit();
                Approach(0x70, 0x28, true);
                Show(0x2120); Step(8); Close(); Show(0x211f); Step(8); Close();
                FailIf(sounds.Requests.Count(cue => cue == 0xc4) != 2, "Dimitri must call once per rescue message.");
                Show(0x211d); Close(); Step(2);
                FailIf(!s.Link.CompanionRideActive || s.Memory.ReadField("wMenuDisabled") != 0 ||
                    s.Save.ReadField("wDimitriState") != 0xbf, "Dimitri's tutorial must finish mounted with control restored.");

                if (enterHouse)
                {
                    // keep the forced mount and its warp flags through the B-button dismount.
                    void Walk(Vector2 direction, int keys)
                    {
                        string[] buttons = keys == 2 ? ["item"] : [];
                        app.Step(1, direction, buttons, buttons, batched);
                        rom.UpdateLinkItems(++tick, keys, interactions: true);
                        rom.CheckTileWarps();
                        FailIf(s.Memory.ReadField("wDisableWarpTiles") != rom.ReadNativeByte(0xccaa) ||
                            s.Memory.ReadField("wWarpsDisabled") != rom.ReadNativeByte(0xcc88) ||
                            s.Link.CompanionRideActive != (rom[0xcc2c] == 0xd1) ||
                            s.Link.Position != new Vector2(rom[0xd00d], rom[0xd00b]) ||
                            s.Transitions.IsTransitioning != (rom[0xcc4f] == Player.WarpingState),
                            $"0:6d update {tick} Link {s.Link.Position}/{rom[0xd00d]},{rom[0xd00b]}, " +
                            $"warp locks {s.Memory.ReadField("wDisableWarpTiles")}/{rom.ReadNativeByte(0xccaa)}, " +
                            $"{s.Memory.ReadField("wWarpsDisabled")}/{rom.ReadNativeByte(0xcc88)}, " +
                            $"warp {s.Transitions.IsTransitioning}/{rom[0xcc4f]}.");
                    }
                    Walk(Vector2.Zero, 2);
                    Walk(Vector2.Zero, 0);
                    FailIf(s.Link.CompanionRideActive || !s.Link.CompanionJumpActive,
                        "Dimitri must release Link on the update after pressing B.");
                    for (int i = 0; i < 80 && rom[0xd00b] < 0x48; i++) Walk(Vector2.Down, 0x80);
                    for (int i = 0; i < 90 && rom[0xd00d] > 0x28; i++) Walk(Vector2.Left, 0x20);
                    for (int i = 0; i < 24 && rom[0xcc4f] != Player.WarpingState; i++) Walk(Vector2.Up, 0x40);
                    // before applyWarpDest, wWarpDestRoom holds the index into group 3.
                    FailIf(!s.Transitions.IsTransitioning || rom.ReadNativeByte(0xcc63) != 3 || rom.ReadNativeByte(0xcc64) != 0x23,
                        $"0:6d house missed at {s.Link.Position}/{rom[0xd00d]},{rom[0xd00b]}, destination {rom.ReadNativeByte(0xcc64):x2}.");
                    for (int i = 0; i < 160 && s.Transitions.IsTransitioning; i++) app.Step(1, Vector2.Zero);
                    app.Step(1, Vector2.Zero);
                    FailIf(s.Transitions.IsTransitioning || s.Rooms.ActiveGroup != 3 || s.Room.Id != 0x9f || s.Link.CompanionRideActive,
                        "Link must enter the Sunken City house on foot without reloading $6d.");
                    continue;
                }

                // re-enter with D1 occupied. Even the flippers branch must wait for a free slot.
                s.Inventory.GiveTreasure(TreasureId.Flippers, 0);
                s.LoadRoom(0x6d, 0);
                // wObtainedTreasureFlags + ($2e >> 3), bit 6. Retain the ROM's completed rescue flags.
                rom.SetNativeByte(0xc697, (byte)(rom.ReadNativeByte(0xc697) | 0x40));
                rom.ParseObjectAddress(0x69b7);
                rom.AdvanceInteractions(++tick);
                rom.AdvanceInteractions(++tick);
                app.Step(2, Vector2.Zero);
                FailIf(!s.Link.CompanionRideActive || s.Save.ReadField("wDimitriState") != 0xbf ||
                    s.Entities.EntityAdapters<SeasonsSunkenCityBully>().Any(a => !a.Finished) ||
                    s.Entities.EntityAdapters<SeasonsCompanionInteraction>().Any(a => !a.Finished) ||
                    rom[0xd101] != 0x0c || rom.ReadNativeByte(0xc644) != 0xbf ||
                    rom[0xd540] != 0 || rom[0xd640] != 0 || rom[0xd740] != 0 || rom[0xd840] != 0,
                    "Returning mounted must preserve the rider without restarting the rescue.");
            }
            finally { root.Free(); }
        }
    }
}

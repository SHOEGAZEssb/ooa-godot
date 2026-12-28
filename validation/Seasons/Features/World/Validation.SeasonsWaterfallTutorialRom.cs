namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsWaterfallTutorialRom()
    {
        const int flags = 0xc646, voice = 0xc4, textId = 0x2122;
        foreach (var (room, markerY, swimX) in new[] { (0x4f, 0x1f, 0x58), (0x4e, 0x0f, 0x28) })
        foreach (bool batched in RomHostSchedules(room == 0x4f ? 0 : 1))
        {
            var root = StartSeasonsAfterImpa(false);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                string context = $"0:{room:x2} $d0:$03 batched={batched}";
                s.Inventory.AssignAnimalCompanion(0x0c);
                if (room == 0x4f && !batched) CheckWaterfallTutorialGates(s, app);
                s.Save.WriteWramByte(flags, 0x21);
                var entry = new Vector2(swimX, markerY + 0x41);
                void Enter()
                {
                    s.Link.WarpTo(entry);
                    CompanionRuntimeState.BeginAnimalRide(s.Memory, s.Save, 0x0c, entry, ObjectDirection.Up);
                    s.Memory.SetWramByte(0xd138, 4);
                    s.Memory.SetWramByte(0xd110, 0x28);
                    s.LoadRoom(room, 0);
                }
                Enter();
                var marker = s.Entities.Entities<CompanionTutorialRoomEntity>().Single();
                FailIf(marker.Position != new Vector2(0x30, markerY) || marker.Record.SubId != 3 || marker.State != 0,
                    $"{context} missing source placement at ($30,${markerY:x2}).");

                // stage the retained swimmer below the falls and the room's only interaction.
                var text = new DialogueRom(s.Save);
                var rom = new BraceletRom(s.Room, entry, 0, 0xff, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom.SetNativeByte(0xcc48, 0xd1);
                rom[0xd001] = 9;
                rom[0xd100] = 3; rom[0xd101] = 0x0c; rom[0xd104] = 5;
                rom[0xd109] = 0xff; rom[0xd10b] = (byte)entry.Y; rom[0xd10d] = (byte)swimX;
                rom[0xd110] = 0x28; rom[0xd11a] = 0x81; rom[0xd138] = 4; rom[0xd13c] = 0xff;
                void PlaceNativeMarker()
                {
                    rom[0xd140] = 1; rom[0xd141] = 0xd0; rom[0xd142] = 3;
                    rom[0xd14b] = (byte)markerY; rom[0xd14d] = 0x30;
                }
                PlaceNativeMarker();
                var sounds = s.Sound.AttachPlayRequestAudit();
                int tick = 0;
                void Move(int count, bool up)
                {
                    app.Step(count, up ? Vector2.Up : Vector2.Zero, batched: batched, afterUpdate: () =>
                    {
                        rom.UpdateLinkItems(++tick, up ? 0x40 : 0, interactions: true);
                        int live = rom[0xd140];
                        FailIf(marker.Finished != (live == 0) || live != 0 && marker.State != rom[0xd144] ||
                            s.Save.ReadWramByte(flags) != rom.ReadNativeByte(flags) ||
                            s.Dialogue.IsOpen != (rom.ReadNativeByte(0xcba0) != 0),
                            $"{context} update {tick} state {marker.State}/{rom[0xd144]}, retired {marker.Finished}/{live == 0}, " +
                            $"flags {s.Save.ReadWramByte(flags):x2}/{rom.ReadNativeByte(flags):x2}, text {s.Dialogue.IsOpen}/{rom.ReadNativeByte(0xcba0)}.");
                        foreach (int address in new[] { 0xd10a, 0xd10b, 0xd138 })
                            FailIf(s.Memory.ReadWramByte(address) != rom[address],
                                $"{context} update {tick} ${address:x4} port ${s.Memory.ReadWramByte(address):x2} ROM ${rom[address]:x2}.");
                    });
                }
                Move(2, false);
                FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != textId || rom.Word(0xcba2) - 0x400 != textId,
                    $"{context} expected TX_2122 on update 2.");

                // run the native text thread separately while the object pass is frozen.
                text.Open(textId, text[0xc629], rom[0xd00b]);
                text.AdvanceText(0, 0);
                for (int i = 0; i < 400 && text.Active; i++)
                {
                    bool confirm = i >= 8 && i % 4 == 2;
                    string[] keys = confirm ? ["attack"] : [];
                    app.Step(1, Vector2.Zero, keys, keys);
                    text.AdvanceText(confirm ? 1 : 0, confirm ? 1 : 0);
                    FailIf(s.Dialogue.IsOpen != text.Active || marker.Finished || s.Save.ReadWramByte(flags) != 0x21 ||
                        sounds.Requests.Count(id => id == voice) != text.Sounds.Count(id => id == voice),
                        $"{context} TX_2122 dialogue or voice diverged on text update {i + 1}.");
                    if (text.Active) CompareDialogueLineRom(s.Dialogue, text, context);
                }
                FailIf(text.Active || text.Sounds.Count(id => id == voice) != 1,
                    $"{context} expected one $c4 cue and text release, active={text.Active}, sounds [{string.Join(',', text.Sounds)}].");
                rom.SetNativeByte(0xcba0, 0);
                Move(1, false);
                // waterfall resistance leaves only 1/4 pixel of upward travel per update.
                for (int i = 0; i < 256 && !marker.Finished; i++) Move(1, true);
                FailIf(!marker.Finished || rom[0xd10b] != markerY || s.Save.ReadWramByte(flags) != 0x29,
                    $"{context} must set only bit 3 on reaching Y=${markerY:x2}, got ${rom[0xd10b]:x2}.");
                Move(1, true);
                Enter();
                marker = s.Entities.Entities<CompanionTutorialRoomEntity>().Single();
                rom.Word(0xd10a, (int)entry.Y << 8);
                rom[0xd109] = 0xff;
                PlaceNativeMarker();
                Move(3, false);
                FailIf(s.Dialogue.IsOpen || s.Entities.Entities<CompanionTutorialRoomEntity>().Count != 0 ||
                    sounds.Requests.Count(id => id == voice) != 1, $"{context} repeated after completion.");
            }
            finally { root.Free(); }
        }
    }

    private void CheckWaterfallTutorialGates(SeasonsGameplaySession s, ApplicationValidationFixture app)
    {
        // stage only the live slot bytes at the interaction pass to isolate the water gate from terrain.
        foreach (byte animal in new byte[] { 0x0b, 0x0c, 0 })
        {
            s.Save.WriteWramByte(0xc646, 0);
            s.Link.WarpTo(new(0x88, 0x38));
            s.LoadRoom(0x4f, 0);
            var marker = s.Entities.Entities<CompanionTutorialRoomEntity>().Single();
            var rom = new DialogueRom(s.Save);
            rom.AddNpc(1, 0xd0, 3, 0x30, 0x1f);
            rom[0xcc48] = 0xd0;
            void Stage(byte id, byte water)
            {
                if (id != 0) CompanionRuntimeState.BeginIdle(s.Memory, id, new(0x58, 0x1f));
                s.Memory.SetWramByte(0xd138, water);
                rom[0xd100] = (byte)(id == 0 ? 0 : 1);
                rom[0xd101] = id;
                rom[0xd10b] = 0x1f;
                rom[0xd138] = water;
            }
            void Step(bool deleted, int flags)
            {
                app.Step(1, Vector2.Zero);
                rom.InitializeNpcInteractions();
                FailIf(s.Dialogue.IsOpen || rom.Active || marker.Finished != deleted || (rom[0xd140] == 0) != deleted ||
                    s.Save.ReadWramByte(0xc646) != flags || rom[0xc646] != flags,
                    $"0:4f $d0:$03 on foot, initial companion ${animal:x2}, var38=${rom[0xd138]:x2}, expected deleted={deleted}, flags=${flags:x2}.");
            }
            Stage(animal, 0);
            Step(false, 0);
            Step(animal == 0x0b, 0);
            if (animal != 0x0b)
            {
                Step(false, 0);
                Stage(0x0c, 0);
                Step(false, 0);
                Stage(0x0c, 1);
                Step(true, 8);
                Step(true, 8);
            }
            CompanionRuntimeState.Clear(s.Memory, animal == 0x0b ? 0x0b : 0x0c);
        }
    }
}

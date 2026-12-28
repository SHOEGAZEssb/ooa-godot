namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsMooshStompTutorialRom()
    {
        const int flags = 0xc646, voice = 0xc5, textId = 0x2217;
        int fixture = 0;
        foreach (var (room, animal) in new (int, byte)[] { (0x2a, 0x0d), (0xc2, 0x0d), (0x2a, 0x0b) })
        foreach (bool batched in RomHostSchedules(fixture++))
        {
            var root = StartSeasonsAfterImpa(false);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                string context = $"0:{room:x2} $d0:$05 animal ${animal:x2} batched={batched}";
                var entry = room == 0x2a ? new Vector2(0x78, 0x38) : new Vector2(0x68, 0x18);
                s.Inventory.AssignAnimalCompanion(animal);
                s.Save.WriteWramByte(flags, 0x11);
                if (room == 0x2a && animal == 0x0d && !batched)
                    CheckMooshTutorialOnFoot(s, app, entry);

                // stage a retained rider. In $c2 the ROM also places Dimitri's marker first.
                s.Link.WarpTo(entry);
                CompanionRuntimeState.BeginAnimalRide(s.Memory, s.Save, animal, entry, 1);
                s.Memory.SetWramByte(0xd110, 0x28);
                s.Memory.SetWramByte(0xd11a, 0x81);
                s.LoadRoom(room, 0);
                var text = new DialogueRom(s.Save);
                var rom = new BraceletRom(s.Room, entry, 1, 0xff, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom.SetNativeByte(0xcc48, 0xd1);
                rom[0xd001] = 9;
                rom[0xd100] = 3; rom[0xd101] = animal; rom[0xd104] = 5; rom[0xd108] = 1;
                rom[0xd109] = 0xff; rom[0xd10b] = (byte)entry.Y; rom[0xd10d] = (byte)entry.X;
                rom[0xd110] = 0x28; rom[0xd11a] = 0x81; rom[0xd13c] = 0xff;
                var sounds = s.Sound.AttachPlayRequestAudit();
                int update = 0;
                void CheckEntry(bool completed)
                {
                    var marker = s.Entities.Entities<CompanionTutorialRoomEntity>().Single(m => m.Record.SubId == 5);
                    FailIf(marker.Position != new Vector2(0x58, 0x48) || marker.State != 0,
                        $"{context} missing state-zero marker at ($58,$48).");
                    if (room == 0xc2)
                    {
                        rom[0xd140] = 1; rom[0xd141] = 0xd0; rom[0xd142] = 2;
                        rom[0xd14b] = 0x48; rom[0xd14d] = 0x30;
                    }
                    int slot = room == 0x2a ? 0xd140 : 0xd240;
                    rom[slot] = 1; rom[slot + 1] = 0xd0; rom[slot + 2] = 5;
                    rom[slot + 0x0b] = 0x48; rom[slot + 0x0d] = 0x58;
                    int tick = 0;
                    bool show = animal == 0x0d && !completed;
                    app.Step(show ? 2 : 3, Vector2.Zero, batched: batched, afterUpdate: () =>
                    {
                        rom.UpdateLinkItems(++update, 0, interactions: true);
                        bool first = ++tick == 1;
                        FailIf((rom[slot] != 0) != first || marker.Finished == first ||
                            first && (marker.State != 1 || rom[slot + 4] != 1) ||
                            s.Dialogue.IsOpen != (!first && show) || s.Dialogue.IsOpen != (rom.ReadNativeByte(0xcba0) != 0) ||
                            s.Memory.ReadField("wLinkObjectIndex") != 0xd1 || rom.ReadNativeByte(0xcc48) != 0xd1 ||
                            s.Save.ReadWramByte(flags) != rom.ReadNativeByte(flags) || rom.ReadNativeByte(flags) != (completed ? 0x31 : 0x11) ||
                            s.Memory.ReadWramByte(0xccb1) != 0 || rom.ReadNativeByte(0xccb1) != 0,
                            $"{context} entry update {tick}, completed={completed}, slot ${rom[slot]:x2}, text {s.Dialogue.IsOpen}.");
                    });
                }
                CheckEntry(false);
                if (animal != 0x0d) continue;
                FailIf(s.Dialogue.SourceTextId != textId || rom.Word(0xcba2) - 0x400 != textId,
                    $"{context} expected TX_2217 on update 2.");
                text.Open(textId, text[0xc629], rom[0xd00b]);
                text.AdvanceText(0, 0);
                for (int i = 0; i < 500 && text.Active; i++)
                {
                    bool confirm = i >= 8 && i % 4 == 2;
                    string[] keys = confirm ? ["attack"] : [];
                    app.Step(1, Vector2.Zero, keys, keys);
                    text.AdvanceText(confirm ? 1 : 0, confirm ? 1 : 0);
                    FailIf(s.Dialogue.IsOpen != text.Active || s.Save.ReadWramByte(flags) != 0x11 ||
                        sounds.Requests.Count(id => id == voice) != text.Sounds.Count(id => id == voice),
                        $"{context} TX_2217 dialogue or voice diverged on text update {i + 1}.");
                    if (text.Active) CompareDialogueLineRom(s.Dialogue, text, context);
                }
                FailIf(text.Active || text.Sounds.Count(id => id == voice) != 1, $"{context} expected one $c5 cue and release.");
                rom.SetNativeByte(0xcba0, 0);
                void Ride(int count, bool charge = false)
                {
                    string[] keys = charge ? ["attack"] : [];
                    app.Step(count, Vector2.Zero, keys, keys, batched, () =>
                    {
                        rom.UpdateLinkItems(++update, charge ? 1 : 0, interactions: true);
                        FailIf(s.Save.ReadWramByte(flags) != rom.ReadNativeByte(flags) || s.Dialogue.IsOpen ||
                            s.Memory.ReadWramByte(0xd104) != rom[0xd104] || !s.Link.CompanionRideActive ||
                            rom[0xd104] == 8 && s.Memory.ReadWramByte(0xd105) != rom[0xd105],
                            $"{context} update {update}, state ${s.Memory.ReadWramByte(0xd104):x2}/${rom[0xd104]:x2}, " +
                            $"flags ${s.Save.ReadWramByte(flags):x2}/${rom.ReadNativeByte(flags):x2}.");
                    });
                }
                Ride(1);
                // the charge counter only starts on descent, after the initial jump.
                Ride(90, charge: true);
                FailIf(rom[0xd13b] < 40 || rom.ReadNativeByte(flags) != 0x11,
                    $"{context} expected a charged stomp before release, counter ${rom[0xd13b]:x2}.");
                Ride(65);
                FailIf(rom.ReadNativeByte(flags) != 0x31 || rom[0xd104] != 5,
                    $"{context} expected flags $31 and riding state $05, got ${rom.ReadNativeByte(flags):x2}/${rom[0xd104]:x2}.");
                s.LoadRoom(room, 0);
                CheckEntry(true);
                FailIf(sounds.Requests.Count(id => id == voice) != 1, $"{context} repeated the voice after completion.");
            }
            finally { root.Free(); }
        }
    }

    private void CheckMooshTutorialOnFoot(SeasonsGameplaySession s, ApplicationValidationFixture app, Vector2 entry)
    {
        // stage the live companion slot after placement to isolate the on-foot gate.
        foreach (bool present in new[] { false, true })
        {
            s.Link.WarpTo(entry);
            s.LoadRoom(0x2a, 0);
            var rom = new DialogueRom(s.Save);
            rom.AddNpc(1, 0xd0, 5, 0x58, 0x48);
            rom[0xcc48] = 0xd0;
            if (present)
            {
                CompanionRuntimeState.BeginIdle(s.Memory, 0x0d, new(0x58, 0x38));
                rom[0xd100] = 1;
                rom[0xd101] = 0x0d;
            }
            for (int tick = 1; tick <= 3; tick++)
            {
                app.Step(1, Vector2.Zero);
                rom.InitializeNpcInteractions();
                FailIf(rom.Active || s.Dialogue.IsOpen || rom[0xc646] != 0x11 || s.Save.ReadWramByte(0xc646) != 0x11 ||
                    (rom[0xd140] != 0) != (tick == 1) ||
                    s.Entities.Entities<CompanionTutorialRoomEntity>().Count != (tick == 1 ? 1 : 0),
                    $"0:2a $d0:$05 on foot, Moosh present={present}, update {tick}.");
            }
            if (present) CompanionRuntimeState.Clear(s.Memory, 0x0d);
        }
    }
}

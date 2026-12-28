namespace Oracles;

public sealed partial class ValidationRoot
{
    private static BraceletRom DragonKeyRoomRom(SeasonsGameplaySession s, Vector2 entry, int direction)
    {
        var rom = new BraceletRom(s.Room, entry, direction, 0xff, game: OracleGame.Seasons);
        rom.LoadSave(s.Save);
        rom.InitializeWalkingAnimation();
        rom.SetResidentObjectGraphics(1, 0x5e);
        rom[0xcd00] = 1;
        rom.ParseObjectAddress(0x694d); // $11:694d group0Map1aObjectData
        FailIf(rom[0xd241] != 0x6b || rom[0xd242] != 5 || rom[0xd341] != 0xd0 || rom[0xd342] != 6 ||
            s.Entities.InteractionSlots.Resolve(2) is not SeasonsStaticTreasureRoomEntity ||
            s.Entities.InteractionSlots.Resolve(3) is not CompanionTutorialRoomEntity { Record.SubId: 6 },
            "Seasons 0:1a expected $6b:$05 then $d0:$06 in the first two dynamic slots.");
        return rom;
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsDragonKeyRom()
    {
        CompareSeasonsStaticTreasureProducer(0x1a, 0xff, 5, 0x44, 0x28, 0x38, group: 0, grabMode: 1, graphics: 0x5e);
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            const int child = 0xd440;
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Inventory.EquipA(0);
            s.Inventory.EquipB(0);
            s.LoadRoom(0x1a, 0, group: 0);
            // stage Link on the north side of the pit row and walk down to the key.
            Vector2 start = new(0x38, 0x18);
            s.Link.WarpTo(start);
            s.Link.Face(Vector2I.Down);
            var rom = DragonKeyRoomRom(s, start, ObjectDirection.Down);
            var sounds = s.Sound.AttachPlayRequestAudit();
            int tick = 0;
            void Step(int count, bool walk = false) => app.Step(count, walk ? Vector2.Down : Vector2.Zero,
                batched: batched, afterUpdate: () =>
                {
                    rom.UpdateLinkItems(++tick, walk ? 0x80 : 0, interactions: true);
                    string context = $"Seasons 0:1a $6b:$05 batch={batched} update {tick}";
                    var key = s.Entities.Entities<GroundTreasurePickup>().SingleOrDefault();
                    var marker = s.Entities.Entities<CompanionTutorialRoomEntity>().SingleOrDefault();
                    FailIf(rom[0xd240] != 0 || marker == null || marker.State != rom[0xd344] ||
                        (key != null) != (rom[child] != 0), $"{context} producer, tutorial or key lifetime differs.");
                    if (key != null)
                    {
                        FailIf(s.Entities.InteractionSlot(key) != 4 || rom[child + 1] != 0x60 ||
                            key.ZIndex != ObjectDrawPriority.FromVisible(rom[child + 0x1a]) ||
                            (key.ZIndex > s.Link.ZIndex) != key.Held ||
                            key.Record.TreasureObject != "TREASURE_OBJECT_DRAGON_KEY_00" ||
                            (int)key.State != rom[child + 4] || key.Visible != ((rom[child + 0x1a] & 0x80) != 0) ||
                            key.Position != new Vector2(rom[child + 13], rom[child + 11]),
                            $"{context} key {key.State} at {key.Position}, ROM {rom[child + 4]} at ({rom[child + 13]}, {rom[child + 11]}).");
                        if (tick == 1)
                        {
                            var (graphics, tileBase) = LoadSeasonsNpcGraphics(0x60, 0x46);
                            CompareSeasonsInteractionPixels(rom, graphics, SomariaPrivate<Texture2D>(key, "_texture"),
                                SomariaPrivate<Vector2>(key, "_textureOffset"), child, context, tileBase);
                        }
                    }
                    FailIf(s.Link.PrecisePosition != new Vector2(rom.Word(0xd00c) / 256f, rom.Word(0xd00a) / 256f) ||
                        s.Save.GetRoomFlags(0, 0x1a) != rom[0xc71a] || s.Save.ReadWramByte(0xc69a) != rom.ReadNativeByte(0xc69a) ||
                        s.DisabledObjects != rom.ReadNativeByte(0xcca4) || s.Dialogue.IsOpen != (rom[0xcba0] != 0) ||
                        sounds.RequestsFor(SoundId.SndGetItem) != rom.Sounds.Count(id => id == SoundId.SndGetItem),
                        $"{context} Link {s.Link.PrecisePosition}, flags ${s.Save.GetRoomFlags(0, 0x1a):x2}/${rom[0xc71a]:x2}, text {s.Dialogue.IsOpen}/{rom[0xcba0]}.");
                });
            Step(2);
            for (int i = 0; i < 30 && !s.Dialogue.IsOpen; i++) Step(1, walk: true);
            Step(3);
            // both the $44 grant and the one-handed grab request SND_GETITEM.
            FailIf(!s.Save.HasTreasure(0x44) || !s.Save.HasRoomFlag(0, 0x1a, 0x20) || !s.Link.IsHoldingItemOneHand ||
                s.Dialogue.SourceTextId != 0x0044 || rom.Word(0xcba2) != 0x0444 || sounds.RequestsFor(SoundId.SndGetItem) != 2,
                $"0:1a expected one-handed Dragon Key and TX_0044, Link at {s.Link.Position}, text {s.Dialogue.SourceTextId:x4}, sounds [{string.Join(',', rom.Sounds)}].");
            s.Dialogue.Close();
            rom[0xcba0] = 0;
            Step(5);
            FailIf(s.Link.IsHoldingItemOneHand || s.DisabledObjects != 0, "0:1a did not release Link after TX_0044.");
            s.LoadRoom(0x1a, 0, group: 0);
            app.Step(3, Vector2.Zero);
            FailIf(s.Entities.Entities<GroundTreasurePickup>().Any(), "0:1a respawned the collected Dragon Key.");
        });
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsMooshFloatTutorialRom()
    {
        const int flags = 0xc646, voice = 0xc5, textId = 0x2218;
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            Vector2 entry = new(0x58, 0x58);
            s.Save.WriteWramByte(flags, 0x21);
            var sounds = s.Sound.AttachPlayRequestAudit();
            foreach (var (animal, completed) in new (byte, bool)[] { (0x0b, false), (0x0d, false), (0x0d, true) })
            {
                // stage the retained rider south of the marker, including re-entry after completion.
                s.Inventory.AssignAnimalCompanion(animal);
                s.Link.WarpTo(entry);
                CompanionRuntimeState.BeginAnimalRide(s.Memory, s.Save, animal, entry, ObjectDirection.Up);
                s.Memory.SetWramByte(0xd110, 0x28);
                s.Memory.SetWramByte(0xd11a, 0x81);
                s.LoadRoom(0x1a, 0, group: 0);
                var rom = DragonKeyRoomRom(s, entry, ObjectDirection.Up);
                rom.SetNativeByte(flags, completed ? (byte)0x31 : (byte)0x21);
                rom.SetNativeByte(0xcc48, 0xd1);
                rom[0xd001] = 9;
                rom[0xd100] = 3; rom[0xd101] = animal; rom[0xd104] = 5;
                rom[0xd109] = 0xff; rom[0xd10b] = (byte)entry.Y; rom[0xd10d] = (byte)entry.X;
                rom[0xd110] = 0x28; rom[0xd11a] = 0x81; rom[0xd13c] = 0xff;
                string context = $"0:1a $d0:$06 animal ${animal:x2} batched={batched}";
                var marker = s.Entities.Entities<CompanionTutorialRoomEntity>().Single();
                FailIf(marker.Position != new Vector2(0x58, 0x49) || marker.State != 0, $"{context} missing marker at ($58,$49).");
                int tick = 0;
                void Move(int count, bool up = false) => app.Step(count, up ? Vector2.Up : Vector2.Zero,
                    batched: batched, afterUpdate: () =>
                    {
                        rom.UpdateLinkItems(++tick, up ? 0x40 : 0, interactions: true);
                        FailIf(marker.Finished != (rom[0xd340] == 0) || !marker.Finished && marker.State != rom[0xd344] ||
                            s.Save.ReadWramByte(flags) != rom.ReadNativeByte(flags) ||
                            s.Dialogue.IsOpen != (rom[0xcba0] != 0) || s.Memory.ReadWramByte(0xd10b) != rom[0xd10b],
                            $"{context} update {tick} Y ${s.Memory.ReadWramByte(0xd10b):x2}/${rom[0xd10b]:x2}, state {marker.State}/{rom[0xd344]}, flags {s.Save.ReadWramByte(flags):x2}/{rom.ReadNativeByte(flags):x2}.");
                    });
                Move(2);
                if (animal != 0x0d || completed)
                {
                    Move(1);
                    FailIf(!marker.Finished || s.Dialogue.IsOpen || sounds.RequestsFor(voice) != (completed ? 1 : 0),
                        $"{context} must retire without text or voice.");
                    continue;
                }
                FailIf(s.Dialogue.SourceTextId != textId || rom.Word(0xcba2) != 0x2618 || marker.Finished,
                    $"{context} expected TX_2218 on update 2.");
                var text = new DialogueRom(s.Save);
                text.Open(textId, text[0xc629], rom[0xd00b]);
                text.AdvanceText(0, 0);
                for (int i = 0; i < 500 && text.Active; i++)
                {
                    bool confirm = i >= 8 && i % 4 == 2;
                    string[] keys = confirm ? ["attack"] : [];
                    app.Step(1, Vector2.Zero, keys, keys);
                    text.AdvanceText(confirm ? 1 : 0, confirm ? 1 : 0);
                    FailIf(s.Dialogue.IsOpen != text.Active || marker.Finished || s.Save.ReadWramByte(flags) != 0x21 ||
                        sounds.RequestsFor(voice) != text.Sounds.Count(id => id == voice), $"{context} text update {i + 1} differs.");
                    if (text.Active) CompareDialogueLineRom(s.Dialogue, text, context);
                }
                FailIf(text.Active || sounds.RequestsFor(voice) != 1, $"{context} expected one $c5 cue and release.");
                rom[0xcba0] = 0;
                Move(1);
                for (int i = 0; i < 40 && !marker.Finished; i++) Move(1, true);
                FailIf(!marker.Finished || rom[0xd10b] != 0x49 || s.Save.ReadWramByte(flags) != 0x31,
                    $"{context} must set bit 4 at Y=$49, got ${rom[0xd10b]:x2}.");
                Move(1, true);
            }
        });
    }
}

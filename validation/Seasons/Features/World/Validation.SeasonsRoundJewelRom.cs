namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsRoundJewelRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            const int group = 1, room = 0x94, objectStream = 0x660e, actorPage = 0xd240;
            const int roomFlags = 0xc894, obtainedFlags = 0xc69b, jewelMask = 0x10, rewardFlag = 0x40;
            const int textActive = 0xcba0, textIndex = 0xcba2, textOffset = 0x400;
            const int hint = 0x3601, gift = 0x3602, claimed = 0x3603, itemText = 0x0047;
            const int attack = 1, up = 0x40;
            var start = new Vector2(80, 80);
            s.Inventory.EquipA(0);
            s.Save.SetRoomFlag(group, room, rewardFlag, false);
            BraceletRom rom = null!;
            int tick = 0;
            var (graphics, tileBase) = LoadSeasonsNpcGraphics(SeasonsInteractionId.OldManWithJewel, 0);

            void Enter(int essences)
            {
                s.Save.WriteField("wEssencesObtained", (byte)essences);
                s.LoadRoom(room, 0, group: group);
                s.Link.WarpTo(start);
                s.Link.Face(Vector2I.Up);
                rom = new BraceletRom(s.Room, start, ObjectDirection.Up, s.Inventory.ActiveRing, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom.InitializeWalkingAnimation();
                rom.SetNativeByte(0xcc49, group);
                rom.SetNativeByte(0xcc4c, room);
                rom.SetNativeByte(0xcd00, 1);
                rom.ParseObjectAddress(objectStream);
            }

            void Step(int count = 1, int keys = 0)
            {
                string[] buttons = keys == attack ? ["attack"] : [];
                app.Step(count, keys == up ? Vector2.Up : Vector2.Zero, buttons, buttons, batched, () =>
                {
                    rom.UpdateLinkItems(s.FrameCounter, keys, interactions: true);
                    tick++;
                    void Compare(string field, int actual, int expected) =>
                        FailIf(actual != expected, $"Round Jewel update {tick} {field} ${actual:x}/ROM ${expected:x}.");
                    var actor = s.Entities.InteractionSlots.Resolve(2) as SeasonsTalkNpcRoomEntity ??
                        throw new InvalidOperationException("The Round Jewel old man did not occupy the first interaction slot.");
                    Compare("actor id", actor.Npc.Record.Id, rom[actorPage + 1]);
                    foreach (int offset in new[] { 0x44, 0x4b, 0x4d, 0x66, 0x67, 0x70, 0x73, 0x78 })
                        Compare($"actor +${offset:x2}", actor.ReadByte(offset), rom[actorPage - 0x40 + offset]);
                    Compare("animation counter", actor.Npc.CurrentAnimationCounter, rom[actorPage + 0x20]);
                    var frames = SomariaPrivate<List<NpcCharacterAnimationFrame>>(actor.Npc, "CurrentAnimation");
                    var pose = frames[actor.Npc.CurrentAnimationFrame];
                    CompareSeasonsInteractionPixels(rom, graphics, pose.Texture, pose.Offset, actorPage,
                        $"Round Jewel update {tick}", tileBase);
                    Compare("room flags", s.Save.GetRoomFlags(group, room), rom.ReadNativeByte(roomFlags));
                    Compare("jewel", s.Inventory.HasTreasure(SeasonsTreasureId.RoundJewel) ? 1 : 0,
                        (rom.ReadNativeByte(obtainedFlags) & jewelMask) != 0 ? 1 : 0);
                    Compare("input mask", s.DisabledObjects, rom.ReadNativeByte(0xcca4));
                    Compare("dialogue", s.Dialogue.IsOpen ? s.Dialogue.SourceTextId ?? -1 : 0,
                        rom.ReadNativeByte(textActive) != 0 ? rom.Word(textIndex) - textOffset : 0);
                });
            }

            void Text(int expected)
            {
                for (int i = 0; i < 180 && !s.Dialogue.IsOpen; i++) Step();
                FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != expected,
                    $"Round Jewel expected TX_{expected:x4}, got TX_{s.Dialogue.SourceTextId:x4} at {s.Link.Position}.");
                s.Dialogue.Close();
                rom.SetNativeByte(textActive, 0);
            }

            void ApproachAndTalk(int expected)
            {
                Step(8);
                Step(12, up);
                Step(keys: attack);
                Text(expected);
            }

            // four set bits, including a non-consecutive essence, are insufficient.
            Enter(0x17);
            ApproachAndTalk(hint);
            Step(8);
            FailIf(s.Inventory.HasTreasure(SeasonsTreasureId.RoundJewel) || s.Save.HasRoomFlag(group, room, rewardFlag),
                "Four Essences must not unlock the Round Jewel.");
            // the gate is latched at state-zero, not recomputed while talking.
            s.Save.WriteField("wEssencesObtained", 0x37);
            rom.SetNativeByte(0xc6bb, 0x37);
            Step(keys: attack);
            Text(hint);
            Step(8);

            Enter(0x37);
            ApproachAndTalk(gift);
            Text(itemText);
            for (int i = 0; i < 180 && !s.Save.HasRoomFlag(group, room, rewardFlag); i++) Step();
            Step(8);
            FailIf(!s.Inventory.HasTreasure(SeasonsTreasureId.RoundJewel) ||
                !s.Save.HasRoomFlag(group, room, rewardFlag) || s.DisabledObjects != 0,
                "Five Essences must give exactly one Round Jewel and release Link.");
            Step(keys: attack);
            Text(claimed);
            Step(8);

            Enter(0x37);
            ApproachAndTalk(claimed);
            Step(8);
            FailIf(!s.Inventory.HasTreasure(SeasonsTreasureId.RoundJewel) || !s.Save.HasRoomFlag(group, room, rewardFlag),
                "The old man's reward must persist across room re-entry.");
        });
    }
}

namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsSwordShieldFrypolarRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Save.SetRoomFlag(5, 0x72, 0x80, false);
            s.DebugTravel(5, 0x72);
            s.Link.WarpTo(new(120, 120));
            s.Link.BeginCutsceneControl();
            var owner = s.Entities;
            owner.DisableLinkCollisionsAndMenu();
            var slot = owner.EnemySlots.OccupiedSlots().Single(x => x.Entity.Node is FrypolarCharacter);
            var boss = (FrypolarCharacter)slot.Entity.Node;
            var native = SharedNativeEnemyReference(s.Rooms, s.Link, FrypolarCharacter.Id);
            native.LoadDungeon(8);
            native[0xcc49] = 5; native[0xcc4c] = 0x72; native[0xcd00] = 1;
            native.ParseObjectAddress(0x7a9f);
            native.SetNativeByte(s.Memory.FieldAddress("wNumEnemies"), 1);
            native[0xccad] = s.Memory.ReadField("wcc93");
            var seed = owner.Random.CaptureState();
            native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;
            int at = 0xd080 + slot.Index * 256;
            FailIf(native[at + 1] != FrypolarCharacter.Id, "Room $5:72 must allocate the original Frypolar slot.");
            var states = new HashSet<int>();
            for (int tick = 0; tick < 600; tick++)
            {
                if (tick == 6) { s.Memory.SetField("wcc93", 0); native[0xccad] = 0; }
                native[0xffa8] = (byte)(-(int)owner.ToScreen(Vector2.Zero).Y);
                native[0xffaa] = (byte)(-(int)owner.ToScreen(Vector2.Zero).X);
                native[0xffae] = native[0xd00b] = (byte)s.Link.Position.Y;
                native[0xffaf] = native[0xd00d] = (byte)s.Link.Position.X;
                app.Step(1, Vector2.Zero, batched: batched);
                native.AdvanceEnemies(owner.FrameCounter);
                native.AdvanceParts();
                native.AdvanceInteractions(owner.FrameCounter);
                var xy = new Vector2(native.Word(at + 12), native.Word(at + 10)) / 256;
                FailIf(boss.SubId != native[at + 2] || boss.State != native[at + 4] || boss.Substate != native[at + 5] ||
                    boss.Counter1 != native[at + 6] || boss.Counter2 != native[at + 7] ||
                    boss.Position != xy || boss.Speed != native[at + 16] || boss.Angle != native[at + 9] ||
                    boss.Health != native[at + 0x29] || boss.ZHigh != unchecked((sbyte)native[at + 15]),
                    $"Frypolar update {tick}: state {boss.State}/{native[at+4]}, substate {boss.Substate}/{native[at+5]}, counters {boss.Counter1},{boss.Counter2}/{native[at+6]},{native[at+7]}, XY {boss.Position}/{xy}, speed {boss.Speed:x2}/{native[at+16]:x2}, angle {boss.Angle}/{native[at+9]}, health {boss.Health}/{native[at+0x29]}, z {boss.ZHigh}/{unchecked((sbyte)native[at+15])}.");
                var parts = owner.PartSlots.OccupiedSlots().Where(x => x.Entity.Node is FrypolarFirePart or FrypolarIcePart).ToArray();
                FailIf(parts.Length != Enumerable.Range(0, 16).Count(i => native[0xd0c0 + 256 * i] != 0 &&
                    native[0xd0c1 + 256 * i] is 0x3d or 0x3e),
                    $"Frypolar actual fire/ice allocation count differs at update {tick}: clone {string.Join(",",parts.Select(p => $"{p.Index}:{p.Entity.Node.GetType().Name}@{p.Entity.Node.Position}"))}; native {string.Join(",",Enumerable.Range(0,16).Where(i=>native[0xd0c0+256*i]!=0 && native[0xd0c1+256*i] is 0x3d or 0x3e).Select(i=>$"{i}:{native[0xd0c1+256*i]:x2}:{native[0xd0c2+256*i]:x2}:{native[0xd0c4+256*i]:x2}@{native[0xd0cd+256*i]},{native[0xd0cb+256*i]}"))}.");
                foreach (var part in parts)
                {
                    int address = 0xd0c0 + part.Index * 256;
                    int id = part.Entity.Node is FrypolarFirePart ? 0x3d : 0x3e;
                    FailIf(native[address + 1] != id ||
                        part.Entity.Node.Position != new Vector2(native.Word(address + 12), native.Word(address + 10)) / 256,
                        $"Frypolar part {id:x2} at slot {part.Index} differs on {tick}.");
                }
                FailIf(owner.Random.CaptureState().Rng1 != native[0xff94] || owner.Random.CaptureState().Rng2 != native[0xff95],
                    $"Frypolar RNG differs on update {tick}.");
                states.Add(boss.State);
            }
            FailIf(!states.Contains(12), "Original Frypolar did not reach active attack phase.");
        });
    }
}

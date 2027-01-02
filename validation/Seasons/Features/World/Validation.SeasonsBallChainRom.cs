namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsAncientRuinsBallChainRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.DebugTravel(4, 0xcf);
            s.Link.WarpTo(new(112, 120));
            s.Link.BeginCutsceneControl();
            var world = s.Entities;
            world.DisableLinkCollisionsAndMenu();
            var slot = world.EnemySlots.OccupiedSlots().Single(x => x.Entity.Node is BallChainSoldierCharacter);
            var soldier = (BallChainSoldierCharacter)slot.Entity.Node;
            var native = SharedNativeEnemyReference(s.Rooms, s.Link, EnemyId.BallAndChainSoldier);
            native.LoadDungeon(6);
            native.ParseObjectAddress(0x77f8);
            var seed = world.Random.CaptureState();
            native[0xff94] = seed.Rng1;
            native[0xff95] = seed.Rng2;
            native.LoadNativeRoomCollisions(s.Room);
            int at = 0xd080 + slot.Index * 256;
            FailIf(soldier.Health != native[at + 0x29],
                $"Ball-and-chain slot health before its first native dispatch: {soldier.Health}/{native[at + 0x29]}.");
            var states = new HashSet<int>();
            for (int tick = 0; tick < 320; tick++)
            {
                app.Step(1, Vector2.Zero, batched: batched);
                native[0xffae] = native[0xd00b] = (byte)s.Link.Position.Y;
                native[0xffaf] = native[0xd00d] = (byte)s.Link.Position.X;
                native.AdvanceEnemies(s.FrameCounter);
                native.AdvanceParts();
                var xy = new Vector2(native.Word(at + 12), native.Word(at + 10)) / 256;
                FailIf(soldier.State != native[at + 4] || soldier.Counter1 != native[at + 6] ||
                    soldier.BallSignal != native[at + 0x30] || soldier.Position != xy || soldier.Health != native[at + 0x29],
                    $"Seasons ball-and-chain update {tick}: state {soldier.State}/{native[at+4]}, counter {soldier.Counter1}/{native[at+6]}, signal {soldier.BallSignal}/{native[at+0x30]}, XY {soldier.Position}/{xy}, health {soldier.Health}/{native[at+0x29]}.");
                var parts = world.PartSlots.OccupiedSlots().Where(x => x.Entity.Node is SpikedBallPart).ToArray();
                FailIf(parts.Length != Enumerable.Range(0, 16).Count(index => native[0xd0c0 + index * 256] != 0 &&
                    native[0xd0c1 + index * 256] == 0x2a), $"Ball and chain physical allocation differs at {tick}.");
                foreach (var part in parts)
                {
                    var ball = (SpikedBallPart)part.Entity.Node;
                    int address = 0xd0c0 + part.Index * 256;
                    var expected = new Vector2(native.Word(address + 12), native.Word(address + 10)) / 256;
                    FailIf(ball.SubId != native[address + 2] || ball.State != native[address + 4] ||
                        ball.Angle != native[address + 9] || ball.Radius != native[address + 0x30] || ball.Position != expected,
                        $"Seasons spiked ball {ball.SubId}, update {tick}: state {ball.State}/{native[address+4]}, angle {ball.Angle}/{native[address+9]}, radius {ball.Radius}/{native[address+0x30]}, XY {ball.Position}/{expected}.");
                }
                states.Add(soldier.State);
            }
            FailIf(!states.Contains(9) || !states.Contains(10), "The Ancient Ruins soldier must wind up and throw its source-linked ball.");
        });
    }
}

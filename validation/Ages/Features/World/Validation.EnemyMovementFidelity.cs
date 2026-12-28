
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateEnemyMovementReturnFlags()
    {
        LoadValidationRoom(4, 0x44);
        var node = new ValidationMovementCharacter();
        var movement = new EnemyTerrainMovement(node, _currentRoom);
        void Check(string branch, Vector2 start, int speed, int angle,
            int walls, Vector2 expected, bool expectedMoving)
        {
            node.Position = start;
            bool moving = movement.MoveGivenAdjacentWalls(angle, speed,
                new EnemyAdjacentWallProbe(walls, (walls & 0x0c) != 0, (walls & 3) != 0));
            FailIf(node.Position != expected || moving != expectedMoving,
                $"ecom_applyGivenVelocityGivenAdjacentWalls {branch}, speed=${speed:x2}, " +
                $"angle=${angle:x2}, walls=${walls:x2}: expected {expected}/{expectedMoving}, " +
                $"got {node.Position}/{moving}.");
        }

        // commonCode.s slides by signed $0060, setting hFF8D only below
        // SPEED_140 ($32). Both cumulative probe tables use these same bits.
        Vector2 center = new(64.5f, 64.5f);
        Check("upper right probe, slow", center, 0x2d, ObjectAngle.Right, 2, center + new Vector2(0, 0.375f), true);
        Check("upper right probe, charge", center, 0x32, ObjectAngle.Right, 2, center + new Vector2(0, 0.375f), false);
        Check("lower right probe, charge", center, 0x32, ObjectAngle.Right, 1, center + new Vector2(0, -0.375f), false);
        Check("left upward probe, charge", center, 0x32, ObjectAngle.Up, 8, center + new Vector2(0.375f, 0), false);
        Check("right upward probe, charge", center, 0x32, ObjectAngle.Up, 4, center + new Vector2(-0.375f, 0), false);
        Check("two slides, charge", center, 0x32, 0x0c, 9, center + new Vector2(0.375f, -0.375f), false);
        Check("two slides, slow", center, 0x2d, 0x0c, 9, center + new Vector2(0.375f, -0.375f), true);
        Check("full wall", center, 0x32, ObjectAngle.Right, 3, center, false);

        // bank3.objectSpeedTable gives +/-$16 at SPEED_20, angle $04/$0c,
        // and +/-$3e for X at SPEED_140, angle $01/$1f. A negative low byte
        // passes cp $20/$60 even without a pixel carry. Expectations are
        // source literals, not calculations using the runtime speed table.
        Check("small positive component", center, 0x05, 0x0c, 3, center + new Vector2(0, 22 / 256.0f), false);
        Check("small negative component", center, 0x05, 0x04, 3, center + new Vector2(0, -22 / 256.0f), true);
        Check("small positive component with carry", new(64.5f, 64.96875f), 0x05, 0x0c, 3, new(64.5f, 65.0546875f), true);
        Check("charge component below $60", center, 0x32, 0x01, 0x0c, center + new Vector2(62 / 256.0f, 0), false);
        Check("negative charge component", center, 0x32, 0x1f, 0x0c, center + new Vector2(-62 / 256.0f, 0), true);
        Check("X word overflow", new(255.875f, 64.5f), 0x0a, ObjectAngle.Right, 0, new(0.125f, 64.5f), true);
        Check("Y word underflow", new(64.5f, 0), 0x05, ObjectAngle.Up, 0, new(64.5f, 255.875f), true);
        var memory = OracleRuntimeState.CreateInitialized(OracleGame.Ages);
        node.BindMovementMemory(memory);
        for (int repeat = 0; repeat < 2; repeat++)
        {
            foreach (var sample in new (int Speed, int Angle, int Y, int X)[]
            {
                (Speed: 0x28, Angle: 0x00, Y: 0xff00, X: 0x0000),
                (0x28, 0x08, 0x0000, 0x0100),
                (0x28, 0x10, 0x0100, 0x0000),
                (0x28, 0x18, 0x0000, 0xff00),
                (0x00, 0x08, 0x0000, 0x0000),
                (0x28, 0x80, 0x0000, 0x0000)
            })
            {
                for (int offset = 0; offset < 5; offset++) memory.SetWramByte(0xcec0 + offset, 0xa5);
                // pure lookup is also used by geometry/rendering. It must not
                // publish a native getPositionOffsetForVelocity execution.
                OracleObjectMovement.Shared.Velocity(0x28, ObjectAngle.Up);
                FailIf(memory.ReadWramByte(AgesWramAddress.wTmpcec0) != 0xa5,
                    "A geometry-only velocity lookup must not overwrite live scratch.");
                Vector2 before = node.Position;
                movement.MoveGivenAdjacentWalls(sample.Angle, sample.Speed,
                    new EnemyAdjacentWallProbe(0x0f, true, true));
                FailIf(node.Position != before ||
                    memory.ReadWramByte(AgesWramAddress.wTmpcec0) != (sample.Y & 0xff) ||
                    memory.ReadWramByte(0xcec1) != (sample.Y >> 8) ||
                    memory.ReadWramByte(0xcec2) != (sample.X & 0xff) ||
                    memory.ReadWramByte(0xcec3) != (sample.X >> 8) ||
                    memory.ReadWramByte(0xcec4) != 0xa5,
                    "Blocked ecom movement must write exactly four Y/X velocity bytes, including zero-speed/invalid-angle clearing.");
            }
        }
        // clean US SPEED_100 angle4 is -181/+181. Multiplication by $ff
        // wraps to $4bb5/$b44b; cardinal up wraps -$ff00 to $0100.
        foreach (var sample in new (int Angle, int Y, int X, Vector2I Offset)[]
        {
            (0, 0x0100, 0, new(0, 1)),
            (4, 0x4bb5, 0xb44b, new(-76, 75))
        })
        {
            Vector2I offset = node.MovementCircleArcOffset(255, sample.Angle);
            FailIf(offset != sample.Offset || memory.ReadWramByte(AgesWramAddress.wTmpcec0) != (sample.Y & 255) ||
                memory.ReadWramByte(0xcec1) != (sample.Y >> 8) || memory.ReadWramByte(0xcec2) != (sample.X & 255) ||
                memory.ReadWramByte(0xcec3) != (sample.X >> 8) || memory.ReadWramByte(0xcec4) != 0xa5,
                "Scaled circle movement must publish wrapping words and return their signed high bytes.");
        }
        node.Free();
        GD.Print("Validated enemy movement status independently of displacement, " +
            "SPEED_140 slide threshold, signed fractional components, and 8.8 wrap.");
    }

    [Godot.IgnoreMember]
    private void ValidateEnemyCornerCharges()
    {
        // actual room geometry with the source's right-facing probes:
        // center twice, (x+$06,y-$01), (x+$06,y+$05).
        int RightWalls(Vector2 position)
        {
            int x = Mathf.FloorToInt(position.X);
            int y = Mathf.FloorToInt(position.Y);
            bool Solid(int px, int py) => _currentRoom.IsSolidForEnemyMovement(
                new Vector2(px, py), holesAreWalls: true);
            return (Solid(x, y) ? 0x0c : 0) | (Solid(x + 6, y - 1) ? 2 : 0) |
                (Solid(x + 6, y + 5) ? 1 : 0);
        }
        Vector2 FindCorner(int distance)
        {
            for (int y = 24; y < _currentRoom.Height - 24; y++)
            for (int x = distance + 24; x < _currentRoom.Width - 24; x++)
            {
                var corner = new Vector2(x, y);
                if (RightWalls(corner) is not (1 or 2)) continue;
                if (Enumerable.Range(1, distance).All(offset =>
                    RightWalls(corner - new Vector2(offset, 0)) == 0)) return corner;
            }
            throw new InvalidOperationException(
                $"Room 4:${_currentRoom.Id:x2} lacks a {distance}-pixel path into a source corner probe.");
        }
        string Run(bool beetle, bool batched)
        {
            ReinitializeGameplayForValidation();
            LoadValidationRoom(4, beetle ? 0x44 : 0x1c);
            EnemyCharacter enemy = beetle ? _entities.Entities<SpikedBeetleCharacter>()[0]
                : _entities.Entities<RopeCharacter>()[0];
            int distance = beetle ? 48 : 12;
            Vector2 corner = FindCorner(distance);
            enemy.Position = corner - new Vector2(distance, 0) + new Vector2(0.25f, 0.5f);
            _player.WarpTo(enemy.Position + new Vector2(20, 0), recordSafe: false);
            Vector2 start = enemy.Position;
            Application.StepLogicalUpdates(2, Vector2.Zero, batched: batched);
            bool Charging() => beetle
                ? ((SpikedBeetleCharacter)enemy).State == SpikedBeetleState.Charging
                : ((RopeCharacter)enemy).State == RopeState.Charging;
            FailIf(!Charging() || enemy.Position != start,
                $"ENEMY_${(beetle ? 0x14 : 0x10):x2} did not acquire a rightward charge after state 0.");
            // move Link off the locked line before contact, also preventing
            // the resting beetle from immediately reacquiring him.
            _player.WarpTo(new Vector2(start.X, start.Y > 64 ? 32 : 96), recordSafe: false);
            int frames = 0;
            bool charging = true;
            Vector2 expectedPosition = enemy.Position;
            while (charging && frames < 120)
            {
                Vector2 before = expectedPosition;
                int walls = RightWalls(before);
                frames++;
                int speed = beetle ? Math.Min(60, 10 + 5 * ((frames + 2) / 4)) : 50;
                expectedPosition = walls == 0 ? before + new Vector2(speed / 40.0f, 0)
                    : before + new Vector2(0, walls == 1 ? -0.375f : 0.375f);
                charging = walls == 0 || speed < 50;
                if (batched) continue;
                int randomCalls = _entities.RandomCalls;
                var expectedRandom = new OracleRandom();
                expectedRandom.RestoreState(_random.CaptureState());
                OracleRandomResult directionRoll = expectedRandom.Next();
                Application.StepLogicalUpdates(1, Vector2.Zero);
                FailIf(enemy.Position != expectedPosition || Charging() != charging,
                    $"ENEMY_${(beetle ? 0x14 : 0x10):x2} corner charge update {frames}: " +
                    $"walls=${walls:x2}, speed=${speed:x2}, expected {expectedPosition}, got {enemy.Position}.");
                if (!beetle && !charging)
                {
                    var rope = (RopeCharacter)enemy;
                    FailIf(_entities.RandomCalls != randomCalls + 1 ||
                        rope.Angle != (directionRoll.High & 0x18) ||
                        rope.Counter != 0x70 + (directionRoll.Low & 0x70),
                        "Rope $10 corner stop did not consume exactly one shared RNG call " +
                        "for angle=high&$18 and counter1=$70+(low&$70).");
                }
            }
            FailIf(frames >= 120, "Corner charge never reached the source blocked return.");
            int Remaining() => beetle ? ((SpikedBeetleCharacter)enemy).Counter1 : ((RopeCharacter)enemy).Cooldown;
            FailIf(!batched && Remaining() != (beetle ? 30 : 0x40),
                "The corner slide did not install the source 30-update rest / $40-update cooldown.");
            // the batched host call crosses charge movement, the blocked
            // update, and the first eight recovery ticks together.
            if (batched) Application.StepLogicalUpdates(frames + 8, Vector2.Zero, batched: true);
            else for (int i = 0; i < 8; i++) Application.StepLogicalUpdates(1, Vector2.Zero);
            FailIf(Remaining() != (beetle ? 22 : 0x38),
                "Corner rest/cooldown did not advance on the following eight gameplay updates.");
            string snapshot = $"{frames}:{enemy.Position}:{Remaining()}:{enemy.AnimationFrame}:" +
                $"{_random.CaptureState()}:{_inventory.HealthQuarters}";
            int recovery = beetle ? 22 : 0x38;
            if (batched) Application.StepLogicalUpdates(recovery, Vector2.Zero, batched: true);
            else for (int i = 0; i < recovery; i++) Application.StepLogicalUpdates(1, Vector2.Zero);
            FailIf(beetle
                ? ((SpikedBeetleCharacter)enemy).State != SpikedBeetleState.Wandering ||
                    ((SpikedBeetleCharacter)enemy).Speed != 10
                : Remaining() != 0 || ((RopeCharacter)enemy).State != RopeState.Wandering,
                "Corner recovery did not complete on the source 30th/$40th update.");
            // repeat the charge after recovery with the same real corner.
            enemy.Position = start;
            _player.WarpTo(start + new Vector2(20, 0), recordSafe: false);
            Application.StepLogicalUpdates(1, Vector2.Zero);
            FailIf(!Charging() || enemy.Position != start,
                "The enemy could not acquire another charge after corner recovery.");
            return snapshot + $":{_random.CaptureState()}:{enemy.AnimationFrame}";
        }
        foreach (bool beetle in new[] { false, true })
            FailIf(Run(beetle, false) != Run(beetle, true),
                $"ENEMY_${(beetle ? 0x14 : 0x10):x2} corner recovery diverged in batched host updates.");
        GD.Print("Validated Rope $10 and Spiked Beetle $14 corner slides through real room " +
            "geometry, charge termination, recovery counters and split/batched gameplay updates.");
    }
}

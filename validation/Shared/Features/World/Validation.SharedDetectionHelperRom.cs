namespace Oracles;

public sealed partial class ValidationRoot
{
    private sealed class DetectionFixtureSource : IDetectionSource
    {
        public Vector2 DetectionPosition { get; set; }
        public int DetectionAngle { get; set; }
        public bool Detected { get; private set; }
        public void SignalDetection() => Detected = true;
    }

    [Godot.IgnoreMember]
    private void ValidateSharedOutgoingDetectionHelperStateZeroRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(1, 0x80);
                else root._seasonsGameplay!.DebugTravel(0, 0x9b);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                world.Clear(); player.WarpTo(new(40, 40));
                var position = new Vector2(86, 90);
                var source = new DetectionFixtureSource { DetectionPosition = position, DetectionAngle = 16 };
                var native = new BraceletRom(rooms.CurrentRoom, player.PrecisePosition, 2, 0xff, game: game);
                const int first = 0xd0c0;
                void Stage(int address)
                {
                    native.SetNativeByte(address, 1); native.SetNativeByte(address + 1, PartId.DetectionHelper);
                    native.SetNativeByte(address + 2, 1); native.SetNativeByte(address + 9, 16);
                    native.Word(address + 10, (int)position.Y * 256); native.Word(address + 12, (int)position.X * 256);
                }
                var warm = new DetectionHelperRoomEntity(world, () => source, subid: 1, position: position, angle: 16);
                world.AddEntity(warm); Stage(first);
                warm.UpdateFrame(new RoomEntityFrame(player, 0, false, null), []); native.AdvanceParts();
                var cold = new DetectionHelperRoomEntity(world, () => source, subid: 1, position: position, angle: 16);
                world.AddEntity(cold); Stage(first + 0x100);
                var destination = rooms.GetRoom(rooms.ActiveGroup, ages ? 0x81 : 0x9c);
                world.BeginScreenTransition(rooms.ActiveGroup, destination, Vector2.Right * destination.Width, player);
                foreach (var entity in world.EntityAdapters<IRoomEntity>().ToArray()) world.RetireEntity(entity);
                rooms.RuntimeState.SetField("wScrollMode", 8); native.BeginScroll();
                FailIf(!world.IsOutgoingEntity(warm) || !world.IsOutgoingEntity(cold) || warm.State != 1 || cold.State != 0,
                    $"{game}: scroll fixture must retain one warm and one cold outgoing detector.");
                for (int visit = 0; visit < 2; visit++)
                {
                    world.DispatchScrollingObjects(player); native.AdvanceParts();
                    foreach (var (ray, slot) in new[] { (warm, first), (cold, first + 0x100) })
                        FailIf(ray.State != native.ReadNativeByte(slot + 4) || ray.Health != native.ReadNativeByte(slot + 0x29) ||
                            ray.State != 1 || ray.Node.Position != position || native.Word(slot + 10) != (int)position.Y * 256,
                            $"{game}: outgoing detector ${slot:x4} state-zero admission differs on scroll visit {visit}.");
                }
                world.FinishScreenTransition(); rooms.RuntimeState.SetField("wScrollMode", 1);
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedDetectionHelperRetainedPaddingRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(4, 0x70);
                else root._seasonsGameplay!.DebugTravel(4, 0x38);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                var memory = rooms.RuntimeState;
                var large = rooms.CurrentRoom;
                FailIf(large.HeightInTiles != OracleRoomData.LargeRoomHeightInTiles, $"{game}: expected a large source room.");
                var native = new BraceletRom(large, new Vector2(40, 40), 2, 0xff, game: game);
                native.SetNativeByte(memory.FieldAddress("wActiveGroup"), (byte)rooms.ActiveGroup);
                native.LoadNativeRoomCollisions(large);
                if (ages) root.LoadDebugRoom(1, 0x80);
                else root._seasonsGameplay!.DebugTravel(0, 0x9b);
                var room = rooms.CurrentRoom;
                FailIf(room.HeightInTiles == OracleRoomData.LargeRoomHeightInTiles, $"{game}: expected a small destination room.");
                world.Clear(); player.WarpTo(new(40, 40));
                native.SetNativeByte(memory.FieldAddress("wActiveGroup"), (byte)rooms.ActiveGroup);
                native.LoadNativeRoomCollisions(room);
                for (int column = 0; column < 16; column++)
                {
                    int at = 0xceb0 + column;
                    FailIf(native.ReadNativeByte(at) != 0xff || memory.ReadWramByte(at) != native.ReadNativeByte(at),
                        $"{game}: large-room bottom padding must survive into small-room collision page at ${at:x4}.");
                }
                var position = new Vector2(86, 170);
                var source = new DetectionFixtureSource { DetectionPosition = position, DetectionAngle = 16 };
                var ray = new DetectionHelperRoomEntity(world, () => source, subid: 1, position: position, angle: 16);
                world.AddEntity(ray);
                const int slot = 0xd0c0;
                native.SetNativeByte(slot, 1); native.SetNativeByte(slot + 1, PartId.DetectionHelper);
                native.SetNativeByte(slot + 2, 1); native.SetNativeByte(slot + 9, 16);
                native.Word(slot + 10, (int)position.Y * 256); native.Word(slot + 12, (int)position.X * 256);
                var app = new ApplicationValidationFixture(root);
                for (int visit = 0; visit < 2; visit++)
                {
                    app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                    native.Word(0xd00c, (int)(256 * player.PrecisePosition.X));
                    native.Word(0xd00a, (int)(256 * player.PrecisePosition.Y));
                    native.AdvanceParts();
                    FailIf(ray.Finished != (native.ReadNativeByte(slot) == 0) || ray.Finished != (visit == 1),
                        $"{game}: downward detector must retire when it reaches retained row $b, visit {visit}.");
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedDetectionHelperRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(1, 0x80);
                else root._seasonsGameplay!.DebugTravel(0, 0x9b);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var room = rooms.CurrentRoom;
                var player = root._scene.Player;
                var memory = rooms.RuntimeState;
                world.Clear();
                // The native detector can pass through unused small-room WRAM
                // columns, then through the left/right boundary via byte wrap.
                var link = (from y in new[] { 16, 24, 88, 96 }
                            from x in Enumerable.Range(2, 15).Select(n => n * 8)
                            let p = new Vector2(x, y)
                            where room.GetTerrainInfo(p) is { Collision: 0, Hazard: HazardType.None }
                            select p).First();
                player.WarpTo(link);
                var native = new BraceletRom(room, link, 2, 0xff, game: game);
                native.SetNativeByte(memory.FieldAddress("wActiveGroup"), (byte)rooms.ActiveGroup);
                native.LoadNativeRoomCollisions();
                for (int position = 0; position < OracleRoomData.LargeRoomHeightInTiles * 16; position++)
                {
                    byte raw = native.ReadNativeByte(0xce00 + position);
                    FailIf(room.ReadNativeCollisionByte((byte)position, memory) != raw,
                        $"{game}: native collision page ${position:x2} differs.");
                }
                var source = new DetectionFixtureSource { DetectionPosition = new Vector2(245.5f, 56.75f), DetectionAngle = 24 };
                var controller = new DetectionHelperRoomEntity(world, () => source, position: source.DetectionPosition);
                world.AddEntity(controller);
                const int parent = 0xd440, first = 0xd0c0;
                native.SetNativeByte(parent, 1);
                native.SetNativeByte(parent + 9, (byte)source.DetectionAngle);
                native.Word(parent + 10, (int)(256 * source.DetectionPosition.Y));
                native.Word(parent + 12, (int)(256 * source.DetectionPosition.X));
                native.SetNativeByte(first, 1); native.SetNativeByte(first + 1, PartId.DetectionHelper);
                native.Word(first + 0x16, parent);
                native.SetNativeByte(first + 11, (byte)source.DetectionPosition.Y);
                native.SetNativeByte(first + 13, (byte)source.DetectionPosition.X);
                var app = new ApplicationValidationFixture(root);
                bool paddingRay = false, sideRay = false;
                for (int visit = 0; visit < 48; visit++)
                {
                    app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                    native.Word(0xd00c, (int)(256 * player.PrecisePosition.X));
                    native.Word(0xd00a, (int)(256 * player.PrecisePosition.Y));
                    native.AdvanceParts();
                    var slots = TasObjectSlots.Capture(session, player, true).Slots["part"];
                    for (int i = 0; i < slots.Length; i++)
                    {
                        int at = first + i * 0x100;
                        var actual = slots[i];
                        bool alive = native.ReadNativeByte(at) != 0;
                        FailIf(actual.occupied != alive, $"{game}: detection part ${at:x4} occupancy differs at visit {visit}.");
                        if (!alive) continue;
                        foreach (var (key, offset) in new (string, int)[]
                            { ("enabled", 0), ("id", 1), ("subid", 2), ("var03", 3), ("state", 4), ("counter1", 6), ("counter2", 7), ("angle", 9), ("speed", 16), ("visible_flags", 0x1a), ("anim_counter", 0x20), ("health", 0x29) })
                            FailIf(Convert.ToInt32(actual.fields[key]) != native.ReadNativeByte(at + offset),
                                $"{game}: detection part ${at:x4} {key} {actual.fields[key]}/{native.ReadNativeByte(at + offset)} at visit {visit}.");
                        FailIf(Convert.ToInt32(actual.fields["x_fixed"]) != native.Word(at + 12) ||
                            Convert.ToInt32(actual.fields["y_fixed"]) != native.Word(at + 10),
                            $"{game}: detection part ${at:x4} fixed coordinates differ at visit {visit}.");
                        paddingRay |= native.ReadNativeByte(at + 2) == 1 && native.ReadNativeByte(at + 13) is > 160 and < 240;
                        sideRay |= native.ReadNativeByte(at + 2) >= 2;
                    }
                    FailIf(source.Detected != (native.ReadNativeByte(parent + 0x3b) != 0), $"{game}: detection signal differs at visit {visit}.");
                }
                FailIf(!paddingRay || !sideRay, $"{game}: detector fixture must visit straight and side rays in native padded WRAM.");
            });
    }
}

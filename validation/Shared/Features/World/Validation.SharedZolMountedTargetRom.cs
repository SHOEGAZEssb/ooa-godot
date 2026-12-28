namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedZolMountedTargetRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(4, 0x70);
                else root._seasonsGameplay!.DebugTravel(4, 0x65);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var room = rooms.CurrentRoom;
                var world = session.Entities;
                var player = root._scene.Player;
                var memory = rooms.RuntimeState;
                world.Clear();
                // Declared flat fixture separates target selection from adjacent walls.
                for (int y = 4; y <= 8; y++)
                for (int x = 2; x <= 8; x++)
                    room.SetPositionTileAndCollision(new(x * 16 + 8, y * 16 + 8), 0xa0, 0, 0);
                var point = new Vector2(86, 98);
                var cart = new Vector2(48, 136);
                player.SetMinecartRidePosition(cart, ObjectDirection.Left, 0, Vector2.Zero);
                memory.SetField("wLinkObjectIndex", 0xd1);
                const int id = EnemyId.Zol, slot = 0xd080;
                FailIf(!world.TrySpawnEnemy(id, 1, point, "mounted target fixture", out string error), error);
                var actor = world.Entities<ZolCharacter>().Single();
                var adapter = (ZolRoomEntity)world.EnemySlots.At(0)!;
                var native = SharedNativeEnemyReference(rooms, player, id);
                native[memory.FieldAddress("wLinkObjectIndex")] = 0xd1;
                native[0xd100] = 3; native[0xd101] = SpecialObjectId.Minecart;
                native[0xd10b] = (byte)cart.Y; native[0xd10d] = (byte)cart.X;
                native[slot] = 1; native[slot + 1] = id; native[slot + 2] = 1;
                native.Word(slot + 10, (int)point.Y * 256); native.Word(slot + 12, (int)point.X * 256);
                var rng = world.Random.CaptureState();
                native[0xff94] = rng.Rng1; native[0xff95] = rng.Rng2;
                actor.InitializeState(); native.AdvanceEnemies(0);
                actor.SetStateForValidation(ZolState.RedWaiting, counter1: 1);
                native[slot + 6] = 1;
                // Choose an existing RNG state whose next result selects slide, not hop.
                var probe = new OracleRandom(); probe.RestoreState(world.Random.CaptureState());
                OracleRandomState seed;
                do { seed = probe.CaptureState(); } while ((probe.Next().Value & 7) == 0);
                world.Random.RestoreState(seed); native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;
                native.PublishEnemyTarget();
                var frame = new RoomEntityFrame(player, 1, false, LinkTarget: player.EnemyContactPosition);
                adapter.UpdateFrame(frame, []); native.AdvanceEnemies(1);
                FailIf(actor.State != ZolState.RedSliding || native[slot + 4] != 9 || native[slot + 9] != 0x14 ||
                    OracleObjectMovement.Shared.RelativeAngle(point, player.Position) == native[slot + 9],
                    $"{game}: native Zol must target the active cart rather than the offset rider.");
                adapter.UpdateFrame(frame with { Counter = 2 }, []); native.AdvanceEnemies(2);
                FailIf(actor.Position != new Vector2(native.Word(slot+12), native.Word(slot+10)) / 256,
                    $"{game}: Zol slide towards mounted target differs (clone {actor.Position}, ROM {native.Word(slot+12)/256f},{native.Word(slot+10)/256f}).");
            });
    }
}

namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedArmosInitializationRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                if (game == OracleGame.Ages) root.LoadDebugRoom(4, 0x56);
                else root._seasonsGameplay!.DebugTravel(4, 0x34);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var link = root._scene.Player;
                var room = rooms.CurrentRoom;
                var memory = rooms.RuntimeState;
                world.Clear();
                world.DisableLinkCollisionsAndMenu();

                // Selected-game fixture: a single tile transformed by the shared
                // native spawner, independently of story placements.
                const byte statueTile = 0x26;
                byte floorTile = game == OracleGame.Ages ? (byte)0xa0 : (byte)0x04;
                Vector2 center = new(72, 72);
                for (int y = 0; y < room.HeightInTiles; y++)
                for (int x = 0; x < room.WidthInTiles; x++)
                {
                    Vector2 p = new(x * 16 + 8, y * 16 + 8);
                    if (room.GetMetatile(p) == statueTile || p.DistanceTo(center) <= 32)
                        room.SetPositionTileAndCollision(p, floorTile, 0, 0);
                }
                room.SetPositionTileAndCollision(center, statueTile, 15, 0);
                link.WarpTo(new(120, 24));
                world.Spawn<ArmosSpawnerRoomEntity>(new ArmosSpawnerSpawn(statueTile, floorTile));
                var native = SharedNativeEnemyReference(rooms, link, EnemyId.Armos);
                const int spawner = 0xd080, child = 0xd180;
                native[spawner] = 1; native[spawner + 1] = EnemyId.Armos;
                native[spawner + 0x0b] = statueTile; native[spawner + 0x0d] = floorTile;
                native.SetNativeByte(memory.FieldAddress("wActiveGroup"), (byte)rooms.ActiveGroup);
                native[0xcd00] = 1;
                var seed = world.Random.CaptureState();
                native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;

                void Step()
                {
                    int frame = world.IncrementNativeFrameCounter();
                    native.AdvanceEnemies(frame);
                    using var pass = world.RunObjectPass(FixedUpdateClock.UpdateDelta, link);
                    while (pass.MoveNext()) { }
                    var rng = world.Random.CaptureState();
                    FailIf(rng.Rng1 != native[0xff94] || rng.Rng2 != native[0xff95],
                        $"{game}: shared Armos native RNG differs after visit {frame}.");
                }

                Step();
                FailIf(native[spawner + 4] != 1 || world.Entities<ArmosSpawnerRoomEntity>().Single().State != 1,
                    $"{game}: spawner state zero must initialize before scanning tiles.");
                Step();
                var actor = world.Entities<ArmosCharacter>().Single();
                FailIf(native[spawner] != 0 || native[child + 1] != EnemyId.Armos ||
                    native[child + 2] != 0x80 || native[child + 4] != 8 ||
                    actor.State != ArmosState.Waiting || actor.Health != native[child + 0x29] ||
                    world.Random.Calls != seed.Calls + 2 || actor.NativeStandardRandom != native[child + 0x3d],
                    $"{game}: later-slot child state zero must consume its own native initialization draw and publish health.");

                memory.SetField("wDisabledObjects", 0x84);
                native.SetNativeByte(memory.FieldAddress("wDisabledObjects"), 0x84);
                Step();
                FailIf(actor.State != ArmosState.Waiting || native[child + 4] != 8,
                    $"{game}: initialized Armos must wait under the restricted enemy pass.");
                memory.SetField("wDisabledObjects", 0);
                native.SetNativeByte(memory.FieldAddress("wDisabledObjects"), 0);
                memory.SetField("wcca2", 1);
                native.SetNativeByte(memory.FieldAddress("wcca2"), 1);
                for (int visit = 0; visit < 64; visit++)
                {
                    Step();
                    FailIf((int)actor.State != native[child + 4] || actor.Counter != native[child + 6] ||
                        actor.Position != new Vector2(native.Word(child + 0x0c), native.Word(child + 0x0a)) / 256,
                        $"{game}: shared red Armos visit {visit + 1} state/counter/position differs from the original.");
                }
                FailIf(!actor.CollisionEnabled || actor.ActiveCollisionMode != native[child + 0x25] ||
                    room.GetMetatile(center) != floorTile || native[0xcf00 + room.GetPackedPosition(center)] != floorTile,
                    $"{game}: red Armos must activate using its own ROM's collision mode and tile replacement.");
            });
    }
}

namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedFlyingTileInitializationRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var world = session.Entities;
                var link = root._scene.Player;
                var memory = rooms.RuntimeState;
                if (game == OracleGame.Ages) root.LoadDebugRoom(4, 0x5b);
                world.Clear();
                world.DisableLinkCollisionsAndMenu();
                var definition = EnemyDefinitionDatabase.For(rooms.AssetRoot).Get(EnemyId.FlyingTile);
                var profile = FlyingTileBehaviorProfile.For(rooms.AssetRoot);
                var spawner = new FlyingTileSpawnerRoomEntity(0, definition, true, world.Random);
                world.AddEntity(spawner);
                int parent = 0xd080 + world.EnemySlots.IndexOf(spawner) * 0x100;
                int child = parent + 0x100;
                var native = SharedNativeEnemyReference(rooms, link, EnemyId.FlyingTile);
                native[parent] = 1; native[parent + 1] = EnemyId.FlyingTile;
                native.SetNativeByte(memory.FieldAddress("wActiveGroup"), (byte)rooms.ActiveGroup);
                native.SetNativeByte(memory.FieldAddress("wDisabledObjects"), 0);
                memory.SetField("wDisabledObjects", 0);
                // Actual incoming scroll is mode $08, which selects the
                // native state-zero-only enemy dispatch (wScrollMode & $0e).
                memory.SetField("wScrollMode", 8);
                native[0xcd00] = 8;
                var seed = world.Random.CaptureState();
                native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;

                // Native incoming state-zero visit, before the next scroll
                // updates freeze all already-initialized enemy objects.
                world.DispatchScrollingObjects(link);
                native.AdvanceEnemies(world.FrameCounter);
                FailIf(spawner.State != FlyingTileSpawnerState.Initializing ||
                    native[parent + 4] != 1 || spawner.NativeStandardRandom != native[parent + 0x3d] ||
                    world.Random.Calls != seed.Calls + 1 ||
                    world.Random.CaptureState().Rng1 != native[0xff94] || world.Random.CaptureState().Rng2 != native[0xff95],
                    $"{game}: incoming flying tile spawner must consume one native state-zero RNG draw.");
                world.DispatchScrollingObjects(link);
                native.AdvanceEnemies(world.FrameCounter);
                FailIf(world.Random.Calls != seed.Calls + 1 || native[parent + 5] != 0 ||
                    spawner.State != FlyingTileSpawnerState.Initializing,
                    $"{game}: scrolling must not run the spawner's state-one countdown.");

                memory.SetField("wScrollMode", 1); native[0xcd00] = 1;
                void Step()
                {
                    int frame = world.IncrementNativeFrameCounter();
                    native.AdvanceEnemies(frame);
                    using var pass = world.RunObjectPass(FixedUpdateClock.UpdateDelta, link);
                    while (pass.MoveNext()) { }
                    var rng = world.Random.CaptureState();
                    FailIf(rng.Rng1 != native[0xff94] || rng.Rng2 != native[0xff95],
                        $"{game}: flying tile state-zero/child init RNG differs at visit {frame}.");
                }
                Step();
                FailIf(spawner.State != FlyingTileSpawnerState.Waiting ||
                    spawner.Counter != native[parent + 6] || native[parent + 5] != 1 ||
                    spawner.ChildSubId != native[parent + 3],
                    $"{game}: spawner must load its own ROM layout and active-child subid.");
                for (int visit = 0; visit < profile.InitialSpawnWaitFrames; visit++) Step();
                var tile = world.Entities<FlyingTileCharacter>().Single();
                FailIf(tile.State != FlyingTileState.Preparing || native[child + 4] != 8 ||
                    tile.Record.SubId != native[child + 2] || tile.Record.SubId != profile.Layouts[0].ChildSubId ||
                    tile.Health != native[child + 0x29] || tile.Position != new Vector2(native.Word(child + 12), native.Word(child + 10)) / 256,
                    $"{game}: the later-slot tile must initialize from its selected native layout entry.");
                Step();
                FailIf(tile.State != FlyingTileState.Rising || native[child + 4] != 9 ||
                    rooms.CurrentRoom.GetMetatile(tile.Position) != native[0xcf00 + rooms.CurrentRoom.GetPackedPosition(tile.Position)],
                    $"{game}: selected active tile must perform its actual native metatile replacement.");
            });
    }
}

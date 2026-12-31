namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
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
                var profile = FlyingTileBehaviorProfile.For(rooms.AssetRoot);
                Vector2 spawnerPosition = new(80, 72);
                EnemyPlacementReservations.BeginRoomParse(memory);
                var room = rooms.CurrentRoom;
                var placement = new RoomObjectRecord(rooms.ActiveGroup, room.Id, 0, RoomObjectKind.FixedEnemy,
                    EnemyId.FlyingTile, 0, 1, 1, 72, 80, room.GetPackedPosition(spawnerPosition), 0xff);
                var spawner = world.PlaceRoomObject(placement, room, EnemyPlacementContext.Unrestricted)
                    .OfType<FlyingTileSpawnerRoomEntity>().Single();
                byte packed = profile.Layouts[0].Positions[0];
                Vector2 tileStart = new((packed & 15) * 16 + 8, (packed >> 4) * 16 + 8);
                link.WarpTo(tileStart + new Vector2(18, 12));
                world.AddEntity(spawner);
                int parent = 0xd080 + world.EnemySlots.IndexOf(spawner) * 0x100;
                int child = parent + 0x100;
                var native = SharedNativeEnemyReference(rooms, link, EnemyId.FlyingTile);
                native.ParseObjectStream([0xf7, 1, EnemyId.FlyingTile, 0, 72, 80, 0xff]);
                native.SetNativeByte(memory.FieldAddress("wActiveGroup"), (byte)rooms.ActiveGroup);
                native.SetNativeByte(memory.FieldAddress("wDisabledObjects"), 0);
                memory.SetField("wDisabledObjects", 0);
                // Actual incoming scroll is mode $08, which selects the
                // native state-zero-only enemy dispatch (wScrollMode & $0e).
                memory.SetField("wScrollMode", 8);
                native[0xcd00] = 8;
                var seed = world.Random.CaptureState();
                native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;

                void CheckSlot(int address, params (string Field, int Expected)[] fields)
                {
                    var slot = TasObjectSlots.Capture(session, link, true).Slots["enemy"][(address - 0xd080) / 0x100];
                    FailIf(slot.occupied != true || slot.address != address,
                        $"{game}: flying tile must retain its admitted physical slot ${address:x4}.");
                    foreach (var (field, expected) in fields)
                        FailIf(!slot.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != expected,
                            $"{game}: flying tile slot ${address:x4} field {field} differs; clone={value}, native={expected}.");
                }
                void CheckParent() => CheckSlot(parent, ("enabled", native[parent]), ("id", native[parent + 1]), ("subid", native[parent + 2]),
                    ("state", native[parent + 4]), ("substate", native[parent + 5]), ("var03", native[parent + 3]),
                    ("counter1", native[parent + 6]), ("x_fixed", native.Word(parent + 12)), ("y_fixed", native.Word(parent + 10)));
                void CheckChild() => CheckSlot(child, ("enabled", native[child]), ("id", native[child + 1]), ("subid", native[child + 2]),
                    ("state", native[child + 4]), ("counter1", native[child + 6]), ("angle", native[child + 9]),
                    ("x_fixed", native.Word(child + 12)), ("y_fixed", native.Word(child + 10)),
                    ("z_fixed", unchecked((short)native.Word(child + 14))), ("speed", native[child + 0x10]),
                    ("anim_counter", native[child + 0x20]), ("anim_parameter", native[child + 0x21]),
                    ("health", native[child + 0x29]));
                CheckParent();

                // Native incoming state-zero visit, before the next scroll
                // updates freeze all already-initialized enemy objects.
                world.DispatchScrollingObjects(link);
                native.AdvanceEnemies(world.FrameCounter);
                FailIf(spawner.State != FlyingTileSpawnerState.Initializing ||
                    native[parent + 4] != 1 || spawner.NativeStandardRandom != native[parent + 0x3d] ||
                    world.Random.Calls != seed.Calls + 1 ||
                    world.Random.CaptureState().Rng1 != native[0xff94] || world.Random.CaptureState().Rng2 != native[0xff95],
                    $"{game}: incoming flying tile spawner must consume one native state-zero RNG draw.");
                CheckParent();
                world.DispatchScrollingObjects(link);
                native.AdvanceEnemies(world.FrameCounter);
                FailIf(world.Random.Calls != seed.Calls + 1 || native[parent + 5] != 0 ||
                    spawner.State != FlyingTileSpawnerState.Initializing,
                    $"{game}: scrolling must not run the spawner's state-one countdown.");
                CheckParent();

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
                    CheckParent();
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
                CheckChild();
                Step();
                FailIf(tile.State != FlyingTileState.Rising || native[child + 4] != 9 ||
                    rooms.CurrentRoom.GetMetatile(tile.Position) != native[0xcf00 + rooms.CurrentRoom.GetPackedPosition(tile.Position)],
                    $"{game}: selected active tile must perform its actual native metatile replacement.");
                CheckChild();
                Vector2 beforeCharge = tile.NativeLogicalPosition;
                bool moved = false;
                for (int visit = 0; visit < 40 && !tile.IsDead; visit++)
                {
                    Step();
                    if (tile.IsDead) break;
                    CheckChild();
                    if (tile.NativeLogicalPosition != beforeCharge)
                    {
                        moved = true;
                        break;
                    }
                }
                FailIf(!moved || tile.NativeLogicalPosition == tile.Position,
                    $"{game}: slot diagnostics must retain actual fractional charging motion, logical={tile.NativeLogicalPosition}, presentation={tile.Position}.");
            });
    }
}

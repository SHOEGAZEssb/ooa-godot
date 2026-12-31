namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedBabyCuccoInitializationRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(0, 0x47);
                else root._seasonsGameplay!.DebugTravel(0, 0xb6);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var world = session.Entities;
                var player = root._scene.Player;
                var room = rooms.CurrentRoom;
                world.Clear();
                root._scene.Dialogue.Close();
                rooms.RuntimeState.SetField("wDisabledObjects", 0);
                rooms.RuntimeState.SetField("wScrollMode", 1);
                var position = new Vector2(72, 72);
                player.WarpTo(position + Vector2.Right * 8);
                var seed = world.Random.CaptureState() with { Rng1 = 0xce, Rng2 = 1 };
                world.Random.RestoreState(seed);
                world.ObjectGraphics.ClearResidentHeaders();
                rooms.RuntimeState.SetField("wLoadedObjectGfxIndex", 0);
                var placement = new RoomObjectRecord(rooms.ActiveGroup, room.Id, 0, RoomObjectKind.FixedEnemy,
                    EnemyId.BabyCucco, 0, 0, 1, (int)position.Y, (int)position.X,
                    room.GetPackedPosition(position), 0xff);
                rooms.RuntimeState.SetWramByte(EnemyPlacementMemory.KillableCount, 0);
                foreach (var enemy in world.PlaceEnemies(placement, room, EnemyPlacementContext.Unrestricted))
                    world.AddEntity(enemy);
                var actor = world.Entities<BabyCuccoCharacter>().Single();
                var placed = world.EnemySlots.OccupiedSlots().Single(pair => pair.Entity is BabyCuccoRoomEntity);
                var originalPlacement = SharedNativeEnemyReference(rooms, player, EnemyId.BabyCucco);
                originalPlacement[0xcd00] = 0;
                originalPlacement.GeneratePlacementBuffer();
                originalPlacement.ParseObjectStream([0xf7, (byte)placement.Flags, EnemyId.BabyCucco, 0,
                    (byte)placement.Y, (byte)placement.X, 0xff]);
                int placedAt = 0xd080 + placed.Index * 256;
                FailIf(originalPlacement[placedAt + 1] != EnemyId.BabyCucco ||
                    world.EnemySlots.ReadPublishedEnabled(placed.Entity) != originalPlacement[placedAt],
                    $"{game}: declared Baby Cucco op7 placement must expose the actual checked slot index.");
                var native = new BraceletRom(room, player.PrecisePosition, ObjectDirection.Right, session.Inventory.ActiveRing, game: game);
                native.LoadSave(rooms.SaveData);
                native[0xcd00] = 1;
                native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;
                const int at = 0xd080;
                native[at] = originalPlacement[placedAt]; native[at+1] = EnemyId.BabyCucco;
                native.Word(at + 0x0a, (int)(position.Y * 256));
                native.Word(at + 0x0c, (int)(position.X * 256));
                byte header = EnemyDefinitionDatabase.For(rooms.AssetRoot).GraphicsHeader(EnemyId.BabyCucco);
                int headers = rooms.RuntimeState.FieldAddress("wLoadedObjectGfx");
                int nativeHeaders = ages ? 0xcc08 : 0xcc07;
                for (int offset = -2; offset < 16; offset++)
                {
                    native.SetNativeByte(nativeHeaders + offset, 0);
                    rooms.RuntimeState.SetWramByte(headers + offset, 0);
                }
                FailIf(actor.Visible || actor.Health != 0 || world.Random.Calls != seed.Calls,
                    $"{game}: source physical Baby Cucco state-zero must remain uninitialized until dispatcher visits it.");
                for (int visit = 1; visit <= 2; visit++)
                {
                    native.PublishEnemyTarget();
                    native.AdvanceEnemies(visit);
                    int transfers = 0;
                    using (var pass = world.RunObjectPass(FixedUpdateClock.UpdateDelta, player))
                        while (pass.MoveNext())
                        {
                            FailIf(pass.Current != header, $"{game}: unexpected graphics transfer {pass.Current:x2}.");
                            transfers++;
                        }
                    var rng = world.Random.CaptureState();
                    FailIf(transfers != (visit == 1 ? 1 : 0) || rooms.RuntimeState.ReadWramByte(headers) != header ||
                        native.ReadNativeByte(nativeHeaders) != header ||
                        world.EnemySlots.ReadPublishedEnabled(placed.Entity) != native[at] ||
                        (int)actor.State != native[at+4] || actor.Health != native[at+0x29] ||
                        actor.NativeSpeed != native[at+0x10] || actor.Animation.RemainingUpdates != native[at+0x20] ||
                        actor.Position != new Vector2(native.Word(at+0x0c)/256f, native.Word(at+0x0a)/256f) ||
                        rng.Rng1 != native[0xff94] || rng.Rng2 != native[0xff95] || rng.Calls - seed.Calls != native.RandomCalls,
                        $"{game}: Baby Cucco live visit {visit} differs from clean ROM " +
                        $"(transfers={transfers}, state={actor.State}/{native[at+4]}, health={actor.Health}/{native[at+0x29]}, " +
                        $"speed={actor.NativeSpeed}/{native[at+0x10]}, anim={actor.Animation.RemainingUpdates}/{native[at+0x20]}, calls={rng.Calls-seed.Calls}/{native.RandomCalls}, " +
                        $"header={rooms.RuntimeState.ReadWramByte(headers):x2}/{native.ReadNativeByte(nativeHeaders):x2}/{header:x2}, " +
                        $"pos={actor.Position}/{native.Word(at+0x0c)/256f},{native.Word(at+0x0a)/256f}, " +
                        $"rng={rng.Rng1:x2},{rng.Rng2:x2}/{native[0xff94]:x2},{native[0xff95]:x2}).");
                }
                // Stage nine real source-order Cuccos. An overlapping ninth
                // object must not sneak through the eight-entry native buffer.
                world.Clear();
                session.Inventory.GiveTreasure(TreasureId.Bracelet, 1);
                player.WarpTo(new(72, 72), recordSafe: false);
                player.Face(Vector2I.Right);
                rooms.RuntimeState.SetField("wDisabledObjects", 0);
                rooms.RuntimeState.SetField("wScrollMode", 1);
                var crowd = new BraceletRom(room, player.PrecisePosition, ObjectDirection.Right,
                    session.Inventory.ActiveRing, game: game);
                crowd.LoadSave(rooms.SaveData);
                crowd[0xcd00] = 1;
                rooms.RuntimeState.SetWramByte(EnemyPlacementMemory.KillableCount, 0);
                for (int i = 0; i < 9; i++)
                {
                    Vector2 start = i == 8 ? new(77, 72) : new(24, 24);
                    var record = placement with { Order = i, X = (int)start.X, Y = (int)start.Y,
                        PackedPosition = room.GetPackedPosition(start) };
                    foreach (var enemy in world.PlaceEnemies(record, room, EnemyPlacementContext.Unrestricted))
                        world.AddEntity(enemy);
                    var placedCucco = world.EnemySlots.OccupiedSlots().Last(pair => pair.Entity is BabyCuccoRoomEntity);
                    int address = 0xd080 + placedCucco.Index * 256;
                    crowd[address] = world.EnemySlots.ReadPublishedEnabled(placedCucco.Entity)!.Value;
                    crowd[address + 1] = EnemyId.BabyCucco;
                    crowd.Word(address + 0x0a, (int)start.Y << 8);
                    crowd.Word(address + 0x0c, (int)start.X << 8);
                }
                var flock = world.EnemySlots.OccupiedSlots().Where(pair => pair.Entity is BabyCuccoRoomEntity).ToArray();
                FailIf(flock.Length != 9, "The capacity fixture must allocate nine native enemies.");
                var primitive = SomariaPrivate<LinkCollisionRom>(crowd, "_rom");
                int candidateBuffer = ages ? 0xcc74 : 0xcc8e;
                bool NativeGrab()
                {
                    primitive.Call(ages ? 0x1c97 : 0x1c5d, bank: 0, objectPage: 0xd2, objectOffset: 0);
                    return (primitive[0xc201] & 0x10) != 0;
                }
                void VisitCrowd(int visit)
                {
                    world.ClearSignalsAfterPlayer();
                    for (int offset = 0; offset < 16; offset++) primitive[candidateBuffer + offset] = 0;
                    crowd.PublishEnemyTarget();
                    crowd.AdvanceEnemies(visit);
                    using var pass = world.RunObjectPass(FixedUpdateClock.UpdateDelta, player);
                    while (pass.MoveNext()) { }
                }
                VisitCrowd(1);
                FailIf(NativeGrab() || world.TryUseBracelet(player, Vector2I.Zero),
                    $"{game}: a state-zero Cucco must not be selectable before publishing.");
                VisitCrowd(2);
                FailIf(NativeGrab() || world.TryUseBracelet(player, Vector2I.Zero),
                    $"{game}: the ninth candidate must be excluded by original capacity.");
                // The first two candidates now overlap. The original source
                // buffer has already been published; both consumers see the
                // same staged physical coordinate change before Link's visit.
                Vector2 overlapping = new(77.5f, 72.25f);
                for (int i = 0; i < 2; i++)
                {
                    ((BabyCuccoRoomEntity)flock[i].Entity).Node.Position = overlapping;
                    int address = 0xd080 + flock[i].Index * 256;
                    crowd.Word(address + 0x0c, (int)(overlapping.X * 256));
                    crowd.Word(address + 0x0a, (int)(overlapping.Y * 256));
                    primitive[address + 0x0e] = 0;
                    primitive[address + 0x0f] = 0;
                }
                var first = (BabyCuccoCharacter)flock[0].Entity.Node;
                int firstAt = 0xd080 + flock[0].Index * 256;
                bool nativeGrabbed = NativeGrab(), cloneGrabbed = world.TryUseBracelet(player, Vector2I.Zero);
                FailIf(!nativeGrabbed || !cloneGrabbed ||
                    first.State != BabyCuccoState.Held || first.Position != overlapping ||
                    world.EnemySlots.ReadPublishedEnabled(flock[0].Entity) != crowd[firstAt],
                    $"{game}: overlapping buffered Cuccos must select and retain the same first physical ENEMY " +
                    $"(grab={cloneGrabbed}/{nativeGrabbed}, pos={first.Position}/{overlapping}, " +
                    $"state={first.State}/{crowd[firstAt+4]}, enabled={world.EnemySlots.ReadPublishedEnabled(flock[0].Entity)}/{crowd[firstAt]}, " +
                    $"bracelet={session.Inventory.BraceletLevel}, grounded={player.IsOnGroundForBracelet}, link={player.Position}).");
                // Stage the actual accepted object's lifted-position write in
                // native Link's relation, then move Link after the enemy visit.
                player.SetBraceletEntityLiftFrame(0);
                player.SetScriptedPosition(new(74.75f, 73.5f));
                crowd.Word(0xd00c, (int)(player.PrecisePosition.X * 256));
                crowd.Word(0xd00a, (int)(player.PrecisePosition.Y * 256));
                crowd.Word(0xd018, firstAt);
                primitive[ages ? 0xcc5b : 0xcc76] = 0;
                primitive[ages ? 0xcc5a : 0xcc75] = 0x82;
                primitive.Call(ages ? 0x54df : 0x5429, bank: 6);
                world.UpdateHeldObjectPosition(player);
                Vector2 expectedHeld = new(crowd.Word(firstAt + 0x0c) / 256f,
                    crowd.Word(firstAt + 0x0a) / 256f);
                FailIf(first.Position != expectedHeld || first.ZFixed != unchecked((short)crowd.Word(firstAt + 0x0e)),
                    $"{game}: final carried Cucco must copy native Link high bytes and retain its fractions.");
            });
    }
}

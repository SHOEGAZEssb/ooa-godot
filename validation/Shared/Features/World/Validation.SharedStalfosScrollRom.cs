namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedStalfosScrollRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var world = session.Entities;
                var player = root._scene.Player;
                bool ages = game == OracleGame.Ages;
                // each original room places four green Stalfos. Stage one identical
                // fixed spawn on clear floor to isolate its dispatch from random placement.
                const int group = 4;
                int room = ages ? 0x88 : 0x1b;
                var destination = rooms.GetRoom(group, room);
                Vector2 position = Enumerable.Range(2, 5)
                    .SelectMany(y => Enumerable.Range(2, 8).Select(x => new Vector2(x * 16 + 8, y * 16 + 8)))
                    .First(point => !destination.IsSolid(point) && destination.GetTerrainInfo(point).Hazard == HazardType.None);
                world.Clear();
                world.BeginScreenTransition(group, destination, Vector2.Right * destination.Width, player);
                foreach (var entity in world.EntityAdapters<IRoomEntity>().ToArray())
                    world.RetireEntity(entity);
                world.ClearRecentEnemyDefeats();
                EnemyPlacementReservations.BeginRoomParse(rooms.RuntimeState);
                rooms.RuntimeState.SetField("wScrollMode", 8);
                var seed = world.Random.CaptureState() with { Rng1 = 0xce, Rng2 = 1 };
                world.Random.RestoreState(seed);

                var placement = new RoomObjectRecord(group, room, 0, RoomObjectKind.FixedEnemy,
                    EnemyId.Stalfos, 0, 0, 1, (int)position.Y, (int)position.X,
                    destination.GetPackedPosition(position), 0xff);
                foreach (var enemy in world.PlaceEnemies(placement, destination, EnemyPlacementContext.Unrestricted))
                    world.AddEntity(enemy);
                var actor = world.Entities<StalfosCharacter>().Single();
                int headers = ages ? 0xcc08 : 0xcc07;
                for (int address = headers - 2; address < headers + 16; address++)
                    rooms.RuntimeState.SetWramByte(address, 0);

                var native = new BraceletRom(destination, player.PrecisePosition, ObjectDirection.Left,
                    session.Inventory.ActiveRing, game: game);
                native.LoadSave(rooms.SaveData);
                native[0xcd00] = 8;
                native[0xff94] = seed.Rng1;
                native[0xff95] = seed.Rng2;
                const int at = 0xd080;
                native.ParseObjectStream([0xf7, 0, EnemyId.Stalfos, 0,
                    (byte)position.Y, (byte)position.X, 0xff]);
                FailIf(native[at] != 0x11 || !world.EnemySlots.NativeEnabledKnown(0) ||
                    rooms.RuntimeState.ReadWramByte(at) != native[at],
                    $"{game}: actual Stalfos placement must publish the checked enemy index.");
                byte header = EnemyDefinitionDatabase.For(rooms.AssetRoot).GraphicsHeader(EnemyId.Stalfos);

                for (int visit = 1; visit <= 4; visit++)
                {
                    if (visit == 3)
                    {
                        world.FinishScreenTransition();
                        rooms.RuntimeState.SetField("wScrollMode", 1);
                        native[0xcd00] = 1;
                    }
                    native.AdvanceEnemies(visit);
                    int transfers = 0;
                    using (var pass = world.RunObjectPass(FixedUpdateClock.UpdateDelta, player))
                        while (pass.MoveNext())
                            if (pass.Current == header) transfers++;
                    var random = world.Random.CaptureState();
                    FailIf(rooms.RuntimeState.ReadWramByte(at) != native[at],
                        $"{game}: Stalfos enabled byte differs at visit {visit}.");
                    FailIf(actor.Animation.RemainingUpdates != native[at + 0x20] ||
                        actor.AnimationParameter != native[at + 0x21] || actor.NativeSpeed != native[at + 0x10] ||
                        !actor.InitializationPending && actor.Animation.NativeAnimationPointer != native.Word(at + 0x22),
                        $"{game}: Stalfos scroll visit {visit}: animation {actor.AnimationIndex}:{actor.Animation.RemainingUpdates}/{native[at+0x20]}, parameter {actor.AnimationParameter}/{native[at+0x21]}.");
                    var speedSlot = TasObjectSlots.Capture(session, player, true).Slots["enemy"][0];
                    foreach (var (field, offset) in new[] { ("collision_type", 0x24), ("collision_mode", 0x25),
                        ("collision_radius_y", 0x26), ("collision_radius_x", 0x27), ("var3e", 0x3e), ("visible_flags", 0x1a) })
                        FailIf(speedSlot.fields[field] is not int value || value != native[at + offset],
                            $"{game}: Stalfos physical {field} differs at visit {visit}.");
                    if (!actor.InitializationPending && actor.Visible)
                        FailIf(!speedSlot.fields.TryGetValue("oam_flags",out var palette) || Convert.ToInt32(palette)!=native[at+0x1c],
                            $"{game}: native Stalfos visible palette {palette}/{native[at+0x1c]:x2}.");
                    FailIf(!actor.InitializationPending &&
                        (speedSlot.fields["animation_pointer"] is not int cursor || cursor != native.Word(at + 0x22)),
                        $"{game}: Stalfos source animation cursor differs at visit {visit}.");
                    FailIf(actor.SpeedZ != unchecked((short)native.Word(at + 0x14)) ||
                        speedSlot.fields["speed_z"] is not int speedZ || speedZ != actor.SpeedZ,
                        $"{game}: Stalfos signed vertical velocity differs at visit {visit}.");
                    FailIf(transfers != (visit == 1 ? 1 : 0) || (int)actor.State != native[at + 4] ||
                        actor.Position != new Vector2(native.Word(at + 0x0c) / 256f, native.Word(at + 0x0a) / 256f) ||
                        random.Rng1 != native[0xff94] || random.Rng2 != native[0xff95] ||
                        random.Calls - seed.Calls != native.RandomCalls,
                        $"{game}: Stalfos scroll visit {visit} differs from native state/position/RNG " +
                        $"(state {actor.State}/{native[at + 4]:x2}, transfers {transfers}, calls " +
                        $"{random.Calls - seed.Calls}/{native.RandomCalls}).");
                }

                // Keep body contact out of this check. Both sides stage the
                // same live sword hitbox at each signed summed-radius edge.
                var origin = new Vector2(Mathf.Floor(actor.Position.X), Mathf.Floor(actor.Position.Y) - 24);
                player.WarpTo(origin);
                native.Word(0xd00c, (int)origin.X << 8);
                native.Word(0xd00a, (int)origin.Y << 8);
                const byte radius = 6;
                const int damage = 2;
                foreach (int side in new[] { 1, -1 })
                {
                    int before = actor.Health;
                    var center = new Vector2(origin.X, Mathf.Floor(actor.Position.Y) + side * (radius + actor.Record.CollisionRadiusY));
                    var bounds = new Rect2(center - Vector2.One * radius, Vector2.One * (2 * radius));
                    native.CheckDeclaredItemCollision(ItemCollisionType.L1Sword, damage, center, -2, radius, ItemId.Sword);
                    SwordContactFlags contact = SwordContactFlags.None;
                    world.ApplySwordHit(bounds, origin, damage, EnemyKnockbackStrength.Low, itemZ: -2,
                        deferredContact: value => contact |= value);
                    FailIf(actor.Health != before, $"{game}: Stalfos took damage before the native collision phase.");
                    world.ResolvePostObjectCollisions(player);
                    FailIf((actor.Health < before) != (side == -1) ||
                        actor.Health != native[at + 0x29] ||
                        actor.KnockbackAngle != native[at + 0x2c] ||
                        actor.KnockbackCounter != native[at + 0x2d] ||
                        actor.InvincibilityCounter != native[at + 0x2b] ||
                        actor.NativeHitPending != ((native[at + 0x2a] & 0x80) != 0) ||
                        contact.HasFlag(SwordContactFlags.Enemy) != (side == -1),
                        $"{game}: Stalfos's edge {side} differs from native sword collision " +
                        $"(health {actor.Health}/{native[at + 0x29]}, angle {actor.KnockbackAngle}/{native[at + 0x2c]}).");
                }
            });
    }
    [Godot.IgnoreMember]
    private void ValidateSharedStalfosEmberRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                const int at = 0xd080, part = 0xd0c0;
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var link = root._scene.Player;
                var room = rooms.CurrentRoom;
                world.Clear(); root._scene.Dialogue.Close();
                var position = Enumerable.Range(2, 4)
                    .SelectMany(y => Enumerable.Range(2, 6).Select(x => new Vector2(x * 16 + 8, y * 16 + 8)))
                    .First(point => !room.IsSolid(point) && room.GetTerrainInfo(point).Hazard == HazardType.None);
                link.WarpTo(position + Vector2.Down * 24);
                link.BeginCutsceneControl(); world.DisableLinkCollisionsAndMenu();
                FailIf(!world.TrySpawnDebugEnemy(EnemyId.Stalfos, 0, position, out string error), error);
                var actor = world.Entities<StalfosCharacter>().Single();
                var adapter = world.EntityAdapters<StalfosRoomEntity>().Single();
                var random = world.Random.CaptureState();
                var native = SharedNativeEnemyReference(rooms, link, EnemyId.Stalfos);
                native[at] = 1; native[at + 1] = EnemyId.Stalfos; native[at + 2] = 0;
                native.Word(at + 10, (int)position.Y * 256);
                native.Word(at + 12, (int)position.X * 256);
                native[0xff94] = random.Rng1; native[0xff95] = random.Rng2;
                native[0xcd00] = 1;
                var app = new ApplicationValidationFixture(root);
                app.Step(2, Vector2.Zero, batched: batched,
                    afterUpdate: () => native.AdvanceEnemies(world.FrameCounter));
                FailIf(actor.State != StalfosState.Walking || native[at + 4] != 9,
                    $"{game}: original Stalfos must reach walking before seed collision.");
                FailIf(!new SeedSatchelDatabase(rooms.AssetRoot).TryGet(ItemId.EmberSeed, out var ember),
                    $"{game}: missing original Ember Seed.");
                int collision = ember.Collision & ObjectCollisionFlags.TypeMask;
                int damage = -unchecked((sbyte)ember.Damage);
                var radius = new Vector2(ember.CollisionRadiusX, ember.CollisionRadiusY);
                native[0xcbca] = 0;
                native.CheckDeclaredItemCollision(collision, damage, actor.Position, -2,
                    (byte)ember.CollisionRadiusX, itemId: ItemId.EmberSeed);
                var spawns = new List<RoomEntitySpawn>();
                var response = adapter.ApplySeedCollision(new Rect2(actor.Position - radius, radius * 2),
                    actor.Position, ember, collision, spawns);
                FailIf(!response.Contact || response.Effect != SeedHitResult.Activate || response.DisableCollision != true ||
                    spawns.SingleOrDefault() is not BurningEnemySpawn || native[part] == 0 || native[part + 1] != 0x12,
                    $"{game}: shared Stalfos Ember must allocate the native burning part and consume the seed's collision.");
                foreach (var spawn in spawns) FailIf(!world.TryCreatePart(spawn), $"{game}: expected a free flame part slot.");
                void Compare(int visit)
                {
                    bool nativeAlive = native[at] != 0;
                    FailIf(nativeAlive != (world.EnemySlots.Resolve(0) is StalfosRoomEntity) ||
                        (native[part] != 0 && native[part + 1] == 0x12) != world.Entities<BurningEnemyPart>().Any(),
                        $"{game}: Stalfos/Ember slot lifetime differs at visit {visit}.");
                    if (native[part] != 0 && native[part + 4] != 0 && native[part + 1] == 0x12)
                    {
                        var physical = TasObjectSlots.Capture(root._gameplaySession!,link,link.NativeObjectSlotAllocated).Slots["part"][(part >> 8) & 15];
                        foreach(var (field,offset) in new (string,int)[] { ("visible_flags",0x1a),("oam_flags",0x1c) })
                            FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != native[part+offset],
                                $"{game}: original burning part {field} differs at visit {visit}.");
                    }
                    if (!nativeAlive) return;
                    FailIf(actor.Health != native[at + 0x29] || actor.NativeHitPending != ((native[at + 0x2a] & 0x80) != 0) ||
                        unchecked((byte)actor.InvincibilityCounter) != native[at + 0x2b] || actor.StunCounter != native[at + 0x2e] ||
                        actor.CollisionEnabled != ((native[at + 0x24] & 0x80) != 0) ||
                        actor.ZFixed != unchecked((short)native.Word(at + 14)) ||
                        actor.SpeedZ != unchecked((short)native.Word(at + 0x14)) ||
                        actor.Position != new Vector2(native.Word(at + 12), native.Word(at + 10)) / 256 ||
                        (int)actor.State != native[at + 4] || actor.Counter1 != native[at + 6],
                        $"{game}: Stalfos Ember visit {visit} HP {actor.Health}/{native[at+0x29]}, invincibility {(byte)actor.InvincibilityCounter}/{native[at+0x2b]}, stun {actor.StunCounter}/{native[at+0x2e]}, state {actor.State}/{native[at+4]}.");
                }
                Compare(0);
                bool survives = native[at + 0x29] != 0;
                native[0xcbca] = 1;
                int visit = 0;
                app.Step(61, Vector2.Zero, batched: batched, afterUpdate: () =>
                {
                    native.AdvanceEnemies(world.FrameCounter); native.AdvanceParts();
                    Compare(++visit);
                });
                FailIf((native[at] != 0) != survives || (world.EnemySlots.Resolve(0) is StalfosRoomEntity) != survives,
                    $"{game}: source Ember remaining-health/death result differs.");
                world.EnableLinkCollisionsAndMenu(); link.EndCutsceneControl();
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedStalfosWallRecoilRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var room = rooms.CurrentRoom;
                var world = session.Entities;
                var player = root._scene.Player;
                world.Clear(); root._scene.Dialogue.Close(); player.WarpTo(new(120, 40));
                // The leftward recoil's upper probe hits the top-right quarter,
                // while the lower probe sees clear floor. Its native $60 Y
                // slide sustains recoil until the full counter expires.
                Vector2 position = new(70, 72.25f);
                for (int y = 3; y <= 5; y++)
                for (int x = 3; x <= 5; x++)
                    room.SetPositionTileAndCollision(new(x * 16 + 8, y * 16 + 8), 0xa0, 0, 0);
                room.SetPositionTileAndCollision(new(56, 72), 0xa0, 4, 0);
                FailIf(!world.TrySpawnDebugEnemy(EnemyId.Stalfos, 0, position.Floor(), out string error), error);
                var actor = world.Entities<StalfosCharacter>().Single();
                actor.Position = position;
                var native = SharedNativeEnemyReference(rooms, player, EnemyId.Stalfos);
                const int at = 0xd080;
                native[at] = 1; native[at + 1] = EnemyId.Stalfos;
                native.Word(at + 0x0a, (int)(position.Y * 256));
                native.Word(at + 0x0c, (int)(position.X * 256));
                var seed = world.Random.CurrentBytes;
                native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;
                void Step()
                {
                    native.AdvanceEnemies(world.FrameCounter); native.AdvanceParts();
                    using var pass = world.RunObjectPass(FixedUpdateClock.UpdateDelta, player);
                    while (pass.MoveNext()) { }
                }
                Step();
                Vector2 origin = position + Vector2.Right * 8;
                const int radius = 6, damage = 2;
                native.CheckDeclaredItemCollision(ItemCollisionType.L1Sword, damage, origin, -2, radius, ItemId.Sword);
                world.ApplySwordHit(new Rect2(origin - Vector2.One * radius, Vector2.One * (radius * 2)),
                    origin, damage, EnemyKnockbackStrength.Low, itemZ: -2);
                world.ResolvePostObjectCollisions(player);
                FailIf(actor.Health != 0 || native[at + 0x29] != 0 || !actor.NativeHitPending,
                    $"{game}: native wall recoil fixture must publish a lethal sword contact.");
                int visits = 0; bool slid = false;
                while (native[at] != 0 && visits < 16)
                {
                    Step(); visits++;
                    bool occupied = world.EnemySlots.IsReserved(0);
                    FailIf(occupied != (native[at] != 0), $"{game}: native recoil must not retire the enemy early at visit {visits}.");
                    if (!occupied) break;
                    var expected = new Vector2(native.Word(at + 0x0c) / 256f, native.Word(at + 0x0a) / 256f);
                    slid |= expected.Y != position.Y;
                    FailIf(actor.Position != expected || actor.KnockbackCounter != native[at + 0x2d] ||
                        actor.InvincibilityCounter != native[at + 0x2b] || actor.NativeHitPending != ((native[at + 0x2a] & 0x80) != 0),
                        $"{game}: lethal wall recoil visit {visits} differs in XY/status/counter.");
                }
                FailIf(!slid || visits != 10 || native[at] != 0,
                    $"{game}: original one-sided recoil must slide and survive its eight-counter countdown before death.");
            });
    }

}

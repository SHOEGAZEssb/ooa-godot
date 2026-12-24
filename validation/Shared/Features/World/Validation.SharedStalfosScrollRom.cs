namespace Oracles;

public sealed partial class ValidationRoot
{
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
                native[at] = 1;
                native[at + 1] = EnemyId.Stalfos;
                native.Word(at + 0x0a, (int)(position.Y * 256));
                native.Word(at + 0x0c, (int)(position.X * 256));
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

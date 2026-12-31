namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedProjectileSwordContactRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(5, 0xb4);
                else root._seasonsGameplay!.DebugTravel(4, 0x2b);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var room = rooms.CurrentRoom;
                var player = root._scene.Player;
                foreach (int id in new[] { PartId.EnemyArrow, PartId.OctorokProjectile })
                foreach (var accepted in new[] { (SwordActionState.Swing, ItemCollisionType.L1Sword), (SwordActionState.Spin, ItemCollisionType.SwordSpin) })
                {
                    world.Clear(); player.ClearNativeItemParents(); player.WarpTo(new(72, 72));
                    for (int x = 4; x <= 8; x++)
                        room.SetPositionTileAndCollision(new(x * 16 + 8, 72), ages ? (byte)0xa0 : (byte)0x04, 0, 0);
                    Vector2 start = new(104, 72);
                    TransitionOffsetNode2D actor = id == PartId.EnemyArrow
                        ? world.Spawn<EnemyArrowProjectile>(new EnemyArrowSpawn(start, ObjectAngle.Left))
                        : world.Spawn<OctorokRockProjectile>(new OctorokRockSpawn(start, ObjectAngle.Left));
                    bool Pending() => actor switch
                    {
                        EnemyArrowProjectile arrow => arrow.NativeHitPending,
                        OctorokRockProjectile rock => rock.NativeHitPending,
                        _ => throw new InvalidOperationException()
                    };
                    (HostileProjectileState State, int Counter, int Angle) Motion() => actor switch
                    {
                        EnemyArrowProjectile arrow => (arrow.State, arrow.Counter, arrow.Angle),
                        OctorokRockProjectile rock => (rock.State, rock.Counter, rock.Angle),
                        _ => throw new InvalidOperationException()
                    };
                    var native = SharedNativeEnemyReference(rooms, player, EnemyId.Rope);
                    const int part = 0xd0c0, item = 0xd600, radius = 6;
                    native[part] = 1; native[part + 1] = (byte)id; native[part + 9] = ObjectAngle.Left;
                    native.Word(part + 10, (int)start.Y * 256); native.Word(part + 12, (int)start.X * 256);
                    native.AdvanceParts();
                    using (var pass = world.RunObjectPass(FixedUpdateClock.UpdateDelta, player))
                        while (pass.MoveNext()) { }
                    var physical = TasObjectSlots.Capture(session, player, true).Slots["part"][0];
                    FailIf(!physical.fields.TryGetValue("var3e", out var reactionMask) ||
                        Convert.ToInt32(reactionMask) != native[part + 0x3e],
                        $"{game}: original shared projectile reaction mask differs.");
                    var center = actor.Position;
                    FailIf(center != new Vector2(native.Word(part + 12), native.Word(part + 10)) / 256,
                        $"{game}: projectile allocation/initialization differs.");
                    var bounds = new Rect2(center - Vector2.One * radius, Vector2.One * (radius * 2));
                    foreach (var (state, column) in new[] { (SwordActionState.Held, ItemCollisionType.SwordHeld), accepted })
                    {
                        native[item] = 3; native[item + 1] = ItemId.Sword;
                        native[item + 0x24] = (byte)(0x80 | column);
                        native[item + 0x28] = 0xff;
                        native[item + 0x26] = native[item + 0x27] = radius;
                        native.Word(item + 10, (int)center.Y * 256); native.Word(item + 12, (int)center.X * 256);
                        native.CheckEnemyAndPartCollisions();
                        SwordContactFlags contact = SwordContactFlags.None;
                        world.ApplySwordHit(bounds, player.Position, 1, EnemyKnockbackStrength.Normal,
                            swordState: state, swordLevel: 1, itemZ: 0, deferredContact: value => contact |= value);
                        FailIf(Pending() || Motion().State != HostileProjectileState.Flying,
                            $"{game}: projectile sword collision must wait for the post-object pass.");
                        world.ResolvePostObjectCollisions(player);
                        bool pending = (native[part + 0x2a] & 0x80) != 0;
                        FailIf(Pending() != pending || (byte)contact != native[item + 0x2a] ||
                            Motion().State != HostileProjectileState.Flying || pending != (state != SwordActionState.Held),
                            $"{game}: PART ${id:x2} held/{accepted.Item1} mask, native hit status or weapon flags differ.");
                    }
                    native.AdvanceParts();
                    using (var pass = world.RunObjectPass(FixedUpdateClock.UpdateDelta, player))
                        while (pass.MoveNext()) { }
                    var motion = Motion();
                    FailIf(Pending() || motion.State != HostileProjectileState.Bouncing ||
                        motion.Counter != native[part + 6] || motion.Angle != native[part + 9] ||
                        actor.Position != new Vector2(native.Word(part + 12), native.Word(part + 10)) / 256,
                        $"{game}: projectile must begin its native bounce on the next PART visit.");
                    var bouncePhysical = TasObjectSlots.Capture(session,player,true).Slots["part"][0];
                    foreach(var (field,offset) in new (string,int)[] {("visible_flags",0x1a),("oam_flags",0x1c)})
                        FailIf(!bouncePhysical.fields.TryGetValue(field,out var render)||Convert.ToInt32(render)!=native[part+offset],
                            $"{game}: actual projectile {field} differs on bounce entry.");
                    for (int visit = 1; visit <= 0x20; visit++)
                    {
                        native.AdvanceParts();
                        using (var pass = world.RunObjectPass(FixedUpdateClock.UpdateDelta, player))
                            while (pass.MoveNext()) { }
                        bool live = world.PartSlots.Resolve(0) != null;
                        FailIf(live != (native[part] != 0) || live != (visit < 0x20) ||
                            live && Motion().Counter != native[part + 6],
                            $"{game}: PART ${id:x2} {accepted.Item1} bounce lifetime differs at visit {visit}.");
                    }
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedMeleeBumpRom() => CompareSharedMeleeBumpRom(EnemyId.ArrowMoblin);
    [Godot.IgnoreMember]
    private void ValidateSharedHardhatMeleeBumpRom() => CompareSharedMeleeBumpRom(EnemyId.HardhatBeetle);

    private void CompareSharedMeleeBumpRom(int enemyId)
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                var center = new Vector2(72, 64);
                var origin = new Vector2(48, 64);
                world.Clear();
                rooms.CurrentRoom.SetPositionTileAndCollision(center,
                    game == OracleGame.Ages ? (byte)0xa0 : (byte)0x04, 0, 0);
                player.WarpTo(origin);
                FailIf(!world.TrySpawnCountedEnemy(enemyId, 0, center, "ROM melee bump validation"),
                    $"{game}: could not stage native enemy ${enemyId:x2}.");
                var actor = world.Entities<EnemyCharacter>().Single();
                using (var pass = world.RunObjectPass(FixedUpdateClock.UpdateDelta, player))
                    while (pass.MoveNext()) { }
                var native = SharedNativeEnemyReference(rooms, player, enemyId);
                const int target = 0xd080, item = 0xd600, radius = 6, damage = 1;
                native[target] = 3; native[target + 1] = (byte)enemyId;
                native[target + 11] = (byte)center.Y; native[target + 13] = (byte)center.X;
                native.AdvanceEnemies(world.FrameCounter);
                int itemId = enemyId == EnemyId.HardhatBeetle ? ItemId.Sword :
                    game == OracleGame.Ages ? ItemId.Shovel : ItemId.RodOfSeasons;
                var data = ObjectCollisionDatabase.For(rooms.AssetRoot);
                int column = itemId == ItemId.Sword ? ItemCollisionType.L1Sword : data.ItemType(itemId);
                FailIf(data.Effect(data.EnemyMode(enemyId), column) != CollisionEffect.Bump,
                    $"{game}: source item must select the native non-damaging bump row.");
                native[item] = 3; native[item + 1] = (byte)itemId;
                native[item + 0x24] = (byte)(0x80 | column);
                native[item + 0x28] = unchecked((byte)-damage);
                native[item + 0x26] = native[item + 0x27] = radius;
                native[item + 11] = (byte)center.Y; native[item + 13] = (byte)center.X;
                native.CheckEnemyAndPartCollisions();
                int health = actor.Health;
                var bounds = new Rect2(center - Vector2.One * radius, Vector2.One * (radius * 2));
                SwordContactFlags contact = SwordContactFlags.None;
                world.ApplySwordHit(bounds, origin, damage, EnemyKnockbackStrength.Normal,
                    itemZ: 0, deferredContact: value => contact |= value, itemCollisionType: enemyId == EnemyId.HardhatBeetle ? null : column, deferAll: enemyId != EnemyId.HardhatBeetle);
                FailIf(actor.NativeHitPending || actor.Health != health,
                    $"{game}: native melee bump must wait for the post-object collision pass.");
                world.ResolvePostObjectCollisions(player);
                FailIf(actor.Health != health || actor.Health != native[target + 0x29] ||
                    actor.InvincibilityCounter != unchecked((sbyte)native[target + 0x2b]) ||
                    actor.KnockbackAngle != native[target + 0x2c] || actor.KnockbackCounter != native[target + 0x2d] ||
                    actor.NativeHitPending != ((native[target + 0x2a] & 0x80) != 0) ||
                    (byte)contact != native[item + 0x2a],
                    $"{game}: live melee bump differs from original ROM (HP {actor.Health}/{native[target + 0x29]}, " +
                    $"invincibility {actor.InvincibilityCounter}/{(sbyte)native[target + 0x2b]}, recoil {actor.KnockbackCounter}/{native[target + 0x2d]}). ");
                if (enemyId != EnemyId.HardhatBeetle) return;

                // Put the already accepted diagonal recoil next to a real
                // one-sided wall. The shared source routine uses the actor's
                // SPEED_60 byte for the $60 perpendicular slide.
                const int diagonal = 27;
                var room = rooms.CurrentRoom;
                var start = Enumerable.Range(16, room.Height - 32)
                    .SelectMany(y => Enumerable.Range(16, room.Width - 32)
                        .Select(x => new Vector2(x + 0.25f, y + 0.75f)))
                    .FirstOrDefault(p => EnemyAdjacentWallResolver.Shared.Probe(p, diagonal,
                        point => room.IsSolid(point)).Bitset == 4 && !room.IsSolid(p) &&
                        room.GetTerrainInfo(p + new Vector2(-4, 3)).Hazard == HazardType.None &&
                        room.GetTerrainInfo(p + new Vector2(4, 3)).Hazard == HazardType.None);
                FailIf(start == Vector2.Zero, $"{game}: no one-sided wall for a Hardhat recoil fixture.");
                actor.Position = start;
                native.Word(target + 12, (int)(start.X * 256));
                native.Word(target + 10, (int)(start.Y * 256));
                typeof(EnemyCharacter).GetProperty("KnockbackAngle",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)!
                    .SetValue(actor, diagonal);
                native[target + 0x2c] = diagonal;
                native[item] = 0;
                for (int visit = 1; visit <= 2; visit++)
                {
                    using (var pass = world.RunObjectPass(FixedUpdateClock.UpdateDelta, player))
                        while (pass.MoveNext()) { }
                    native.AdvanceEnemies(world.FrameCounter);
                    Vector2 expected = new(native.Word(target + 12) / 256f, native.Word(target + 10) / 256f);
                    FailIf(actor.Position != expected || actor.KnockbackCounter != native[target + 0x2d] ||
                        actor.NativeHitPending != ((native[target + 0x2a] & 0x80) != 0),
                        $"{game}: Hardhat wall recoil visit {visit}: XY {actor.Position}/{expected}, counter {actor.KnockbackCounter}/{native[target + 0x2d]}.");
                    if (visit == 2)
                        FailIf(expected != start - new Vector2(521 / 256f, 0),
                            $"{game}: native diagonal wall recoil must include the $60 perpendicular slide.");
                }
            });
    }
}

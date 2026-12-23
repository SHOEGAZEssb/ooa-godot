namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedMeleeBumpRom()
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
                FailIf(!world.TrySpawnCountedEnemy(EnemyId.ArrowMoblin, 0, center, "ROM melee bump validation"),
                    $"{game}: could not stage a native Moblin.");
                var actor = world.Entities<ArrowMoblinCharacter>().Single();
                using (var pass = world.RunObjectPass(FixedUpdateClock.UpdateDelta, player))
                    while (pass.MoveNext()) { }
                var native = SharedNativeEnemyReference(rooms, player, EnemyId.ArrowMoblin);
                const int target = 0xd080, item = 0xd600, radius = 6, damage = 1;
                native[target] = 3; native[target + 1] = EnemyId.ArrowMoblin;
                native[target + 11] = (byte)center.Y; native[target + 13] = (byte)center.X;
                native.AdvanceEnemies(world.FrameCounter);
                int itemId = game == OracleGame.Ages ? ItemId.Shovel : ItemId.RodOfSeasons;
                var data = ObjectCollisionDatabase.For(rooms.AssetRoot);
                int column = data.ItemType(itemId);
                FailIf(data.Effect(data.EnemyMode(EnemyId.ArrowMoblin), column) != CollisionEffect.Bump,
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
                    itemZ: 0, deferredContact: value => contact |= value, itemCollisionType: column, deferAll: true);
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
            });
    }
}

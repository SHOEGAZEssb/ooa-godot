namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedCompanionWeaponRecoilRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (bool moosh in new[] { false, true })
        foreach (bool likeLike in new[] { false, true })
        foreach (int linkZ in new[] { 0, -4, -5 })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var room = rooms.CurrentRoom;
                var player = root._scene.Player;
                world.Clear();
                player.ClearNativeItemParents();
                var link = new Vector2(72, 64);
                player.WarpTo(link);
                var frame = new RoomEntityFrame(player, world.FrameCounter, false, LinkObjectPose: new NativeLinkObjectPose(link, linkZ));
                IPlayerProjectileRoomEntity attack;
                if (moosh)
                {
                    var stomp = world.Spawn<MooshStompAttackRoomEntity>(new MooshStompAttackSpawn(link, room.Group, room.Id));
                    stomp.UpdateFrame(frame, []);
                    attack = stomp;
                }
                else
                {
                    var ricky = world.Spawn<RickyCompanionRoomEntity>(new RickyCompanionSpawn(link, ObjectDirection.Right, room.Group, room.Id, Riding: true));
                    var punch = world.Spawn<RickyPunchAttackRoomEntity>(new RickyPunchAttackSpawn(ricky, room.Group, room.Id));
                    punch.UpdateFrame(frame, []);
                    attack = punch;
                }

                // Isolate collision admission from target AI, with the collision centre
                // offset from D0 so the recoil origin is distinguishable as well.
                Vector2 center = attack.CollisionBounds.GetCenter() + new Vector2(-4, 8);
                int enemyId = likeLike ? EnemyId.LikeLike : EnemyId.Pincer;
                int subId = likeLike ? 0 : PincerCharacter.Head;
                FailIf(!world.TrySpawnCountedEnemy(enemyId, subId, center, "ROM companion weapon recoil"),
                    $"{game}: no free enemy slot.");
                EnemyCharacter actor;
                if (likeLike)
                {
                    var like = world.Entities<LikeLikeCharacter>().Single();
                    ((LikeLikeRoomEntity)world.EnemySlots.Resolve(0)!).UpdateFrame(frame, []);
                    F1Set(like, "_enabled", true);
                    actor = like;
                }
                else
                {
                    var pincer = world.Entities<PincerCharacter>().Single();
                    ((PincerRoomEntity)world.EnemySlots.Resolve(pincer.NativeSlot)!).UpdateFrame(frame, []);
                    F1Set(pincer, "_collision", true);
                    actor = pincer;
                }
                actor.Visible = true;
                var native = SharedNativeEnemyReference(rooms, player, enemyId);
                const int target = 0xd080, item = 0xd600;
                native[target] = 3; native[target + 1] = (byte)enemyId;
                native[target + 2] = (byte)subId;
                native[target + 11] = (byte)center.Y; native[target + 13] = (byte)center.X;
                native.AdvanceEnemies(world.FrameCounter);
                native[target + 0x24] |= 0x80;
                var weapon = CompanionWeaponDatabase.For(rooms.AssetRoot).Weapon(0x28);
                native[item] = 3; native[item + 1] = 0x28;
                native[item + 0x24] = (byte)(0x80 | weapon.CollisionType);
                native[item + 0x28] = unchecked((byte)-weapon.Damage);
                var bounds = attack.CollisionBounds;
                native[item + 0x26] = (byte)(bounds.Size.Y / 2);
                native[item + 0x27] = (byte)(bounds.Size.X / 2);
                native[item + 11] = (byte)bounds.GetCenter().Y;
                native[item + 13] = (byte)bounds.GetCenter().X;
                native[item + 15] = unchecked((byte)(linkZ - 2));
                native.CheckEnemyAndPartCollisions();

                world.ResolvePostObjectCollisions(player);
                bool hit = (native[target + 0x2a] & 0x80) != 0;
                bool pending = actor is LikeLikeCharacter likeActor ? likeActor.PendingHit : actor.NativeHitPending;
                string context = $"{game} {(moosh ? "Moosh stomp" : "Ricky punch")} target {enemyId:x2} item Z={linkZ - 2}";
                FailIf(hit != (linkZ >= -4),
                    $"{context}: native fixture did not exercise the expected height edge.");
                FailIf(actor.Health != native[target + 0x29] || pending != hit,
                    $"{context}: native health {actor.Health}/{native[target + 0x29]} or hit state {pending}/{hit} differs.");
                if (hit)
                {
                    int wrongAngle = OracleObjectMovement.Shared.RelativeAngle(center, bounds.GetCenter()) ^ ObjectAngle.HalfTurn;
                    FailIf(native[target + 0x2c] == wrongAngle,
                        $"{context}: recoil must distinguish D0 from the item centre.");
                    FailIf(actor.KnockbackAngle != native[target + 0x2c] || actor.KnockbackCounter != native[target + 0x2d],
                        $"{context}: native recoil angle {actor.KnockbackAngle}/{native[target + 0x2c]} or counter differs.");
                }
            });
    }
}

namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedCompanionWeaponRecoilRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (bool moosh in new[] { false, true })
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
                var frame = new RoomEntityFrame(player, world.FrameCounter, false);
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

                // Isolate the native collision scan from the moving Pincer AI:
                // the weapon overlaps a fully exposed head, offset from D0.
                Vector2 center = attack.CollisionBounds.GetCenter() + new Vector2(-4, 8);
                FailIf(!world.TrySpawnCountedEnemy(EnemyId.Pincer, PincerCharacter.Head, center, "ROM companion weapon recoil"),
                    $"{game}: no free Pincer head slot.");
                var actor = world.Entities<PincerCharacter>().Single();
                var entity = (PincerRoomEntity)world.EnemySlots.Resolve(actor.NativeSlot)!;
                entity.UpdateFrame(frame, []);
                F1Set(actor, "_collision", true);
                actor.Visible = true;
                var native = SharedNativeEnemyReference(rooms, player, EnemyId.Pincer);
                const int target = 0xd080, item = 0xd600;
                native[target] = 3; native[target + 1] = EnemyId.Pincer;
                native[target + 2] = PincerCharacter.Head;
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
                native[item + 15] = 0xfe;
                native.CheckEnemyAndPartCollisions();

                world.ResolvePostObjectCollisions(player);
                int wrongAngle = OracleObjectMovement.Shared.RelativeAngle(center, bounds.GetCenter()) ^ ObjectAngle.HalfTurn;
                FailIf(native[target + 0x2c] == wrongAngle || (native[target + 0x2a] & 0x80) == 0,
                    $"{game}: fixture must distinguish D0 recoil from the item centre.");
                FailIf(actor.KnockbackAngle != native[target + 0x2c] || actor.Health != native[target + 0x29] ||
                    !actor.NativeHitPending || actor.KnockbackCounter != native[target + 0x2d],
                    $"{game}: {(moosh ? "Moosh stomp" : "Ricky punch")} native recoil angle {actor.KnockbackAngle}/{native[target + 0x2c]} or hit state differs.");
            });
    }
}

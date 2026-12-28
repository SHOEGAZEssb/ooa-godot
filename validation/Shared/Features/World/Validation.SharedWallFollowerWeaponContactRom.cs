namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedWallFollowerWeaponContactRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (int id in new[] { EnemyId.Spark, EnemyId.Whisp })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                if (game == OracleGame.Ages) root.LoadDebugRoom(4, 0xa8);
                else root._seasonsGameplay!.DebugTravel(4, 0x23);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                world.Clear();
                player.ClearNativeItemParents();
                player.Inventory.EquipA(0);
                player.Inventory.EquipB(0);
                player.WarpTo(new(40, 72));
                var position = new Vector2(120, 72);
                FailIf(!world.TrySpawnEnemy(id, 0, position, "native wall follower contact fixture", out var error), error);
                var actor = world.Entities<EnemyCharacter>().Single();
                var adapter = world.EntityAdapters<IRoomEntity>().Single(e => ReferenceEquals(e.Node, actor));
                var native = SharedNativeEnemyReference(rooms, player, id);
                const int slot = 0xd080;
                const int sword = 0xd600;
                native[slot] = 3;
                native[slot + 1] = (byte)id;
                native.Word(slot + 10, (int)position.Y * 256);
                native.Word(slot + 12, (int)position.X * 256);
                var rng = world.Random.CaptureState();
                native[0xff94] = rng.Rng1;
                native[0xff95] = rng.Rng2;
                var app = new ApplicationValidationFixture(root);
                void Advance()
                {
                    app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                    native.AdvanceEnemies(world.FrameCounter);
                    FailIf(actor.Position != new Vector2(native.Word(slot+12), native.Word(slot+10)) / 256 ||
                        actor.Health != native[slot+0x29] || actor.NativeHitPending != ((native[slot+0x2a]&0x80)!=0) ||
                        actor.Animation.RemainingUpdates != native[slot+0x20],
                        $"{game} enemy ${id:x2}: next original enemy visit must advance normal motion/animation and consume JUST_HIT.");
                }
                Advance();
                int health = actor.Health;
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    const int item = ItemCollisionType.L1Sword;
                    var mode = ObjectCollisionDatabase.For(rooms.AssetRoot);
                    FailIf(mode.Effect(mode.EnemyMode(id), item) != CollisionEffect.Effect1c,
                        $"{game} enemy ${id:x2}: expected original sword effect $1c.");
                    var collision = new ObjectCollisionRom(game);
                    collision[slot] = 1;
                    collision[slot+1] = (byte)id;
                    for (int offset = 0x24; offset <= 0x2d; offset++)
                        collision[slot+offset] = native[slot+offset];
                    collision[slot+11] = collision[sword+11] = (byte)actor.Position.Y;
                    collision[slot+13] = collision[sword+13] = (byte)actor.Position.X;
                    collision[sword] = 1; collision[sword+1] = 5;
                    collision[sword+0x24] = (byte)(0x80 | item);
                    collision[sword+0x26] = collision[sword+0x27] = 6;
                    collision[sword+0x28] = 0xfe;
                    collision.Call(collision.ScanAddress);
                    ((ILinkSwordStateAwareRoomEntity)adapter).SetLinkSwordState(SwordActionState.Swing, 1, item);
                    FailIf(!((ISwordHittableRoomEntity)adapter).ApplySwordHit(actor.CollisionBounds, actor.Position, 2,
                        EnemyKnockbackStrength.Low, []), "The shared sword collision must report contact.");
                    FailIf(collision.Dispatches.Single().Effect != CollisionEffect.Effect1c ||
                        collision[slot+0x2a] != (0x80 | item) || !actor.NativeHitPending ||
                        actor.Health != health || actor.Health != collision[slot+0x29] ||
                        actor.InvincibilityCounter != 0 || actor.KnockbackCounter != 0,
                        $"{game} enemy ${id:x2}: effect $1c must publish JUST_HIT without damage, recoil or invincibility.");
                    // Carry the original collision write into the independent enemy CPU.
                    native[slot+0x2a] = collision[slot+0x2a];
                    Advance();
                    FailIf(actor.NativeHitPending, "The next eligible visit must consume the native hit latch.");
                }
            });
    }
}

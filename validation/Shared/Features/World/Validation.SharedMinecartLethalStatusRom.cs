namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedMinecartSwordContactRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                if (game == OracleGame.Ages) root.LoadDebugRoom(4, 0x81);
                else root._seasonsGameplay!.DebugTravel(4, 0xa0);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var memory = rooms.RuntimeState;
                var link = root._scene.Player;
                world.Clear();
                root._scene.Dialogue.Close();
                // stage a mounted cart between track centers, with a resting Keese beside the blade.
                Vector2 cart = new(120, 119), target = new(126, 93);
                MinecartValidationView.PrepareMountedBody(memory, cart, 0);
                world.BindNativeSpecialObjectPresentation(SpecialObjectId.Minecart, new MinecartBodySpawn());
                link.WarpTo(cart);
                link.FinishMinecartMount(cart, 0, 0);
                link.Face(Vector2I.Up);
                link.Inventory.GiveTreasure(TreasureId.Sword, 1);
                link.Inventory.EquipB(TreasureId.Sword);
                FailIf(!world.TrySpawnEnemy(EnemyId.Keese, 0, target, "Mounted sword fixture", out var error), error);
                var keese = world.Entities<KeeseCharacter>().Single();
                var native = SharedNativeEnemyReference(rooms, link, EnemyId.Keese);
                native.InitializeWalkingAnimation();
                native[0xd008] = native[0xd009] = 0;
                native[0xcbca] = 0;
                native[0xcc2c] = 0xd1;
                native[0xcd00] = 1;
                native[0xd100] = 3;
                native[0xd101] = SpecialObjectId.Minecart;
                native[0xd10b] = (byte)cart.Y;
                native[0xd10d] = (byte)cart.X;
                native[0xd080] = 1;
                native[0xd081] = EnemyId.Keese;
                native[0xd08b] = (byte)target.Y;
                native[0xd08d] = (byte)target.X;
                var rng = world.Random.CaptureState();
                native[0xff94] = rng.Rng1;
                native[0xff95] = rng.Rng2;
                var app = new ApplicationValidationFixture(root);
                bool hit = false;
                for (int update = 0; update < 9; update++)
                {
                    bool attack = update == 2;
                    string[] keys = attack ? ["item"] : [];
                    app.StepLogicalUpdates(1, Vector2.Up, keys, keys, batched);
                    native.UpdateCombatFrame(world.FrameCounter, attack ? 0x42 : 0x40);
                    FailIf(link.Position != new Vector2(native[0xd00d], native[0xd00b]) ||
                        keese.Health != native[0xd0a9] || keese.KnockbackAngle != native[0xd0ac] ||
                        keese.KnockbackCounter != native[0xd0ad] || (int)link.PendingSwordContact != native[0xd62a],
                        $"{game} cart sword +{update}: Link {link.Position}/{native[0xd00d]},{native[0xd00b]}, " +
                        $"Keese HP {keese.Health}/{native[0xd0a9]}, angle {keese.KnockbackAngle}/{native[0xd0ac]}, " +
                        $"recoil {keese.KnockbackCounter}/{native[0xd0ad]}, contact {(int)link.PendingSwordContact}/{native[0xd62a]}.");
                    hit |= native[0xd0ad] != 0;
                }
                FailIf(!hit, $"{game}: the mounted swing must produce Keese recoil.");
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedMinecartLethalStatusRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var link = root._scene.Player;
                if (game == OracleGame.Ages) root.LoadDebugRoom(4, 0x81);
                else root._seasonsGameplay!.DebugTravel(4, 0x34);
                var room = rooms.CurrentRoom;
                foreach (int id in game == OracleGame.Ages ? new[] { EnemyId.Stalfos, EnemyId.Gibdo } : new[] { EnemyId.Stalfos })
                {
                    world.Clear(); root._scene.Dialogue.Close();
                    for (int y = 2; y <= 6; y++)
                    for (int x = 2; x <= 8; x++)
                        room.SetPositionTileAndCollision(new(x * 16 + 8, y * 16 + 8), 0xa0, 0, 0);
                    var position = new Vector2(104, 72);
                    link.WarpTo(new(72, 152)); link.BeginCutsceneControl(); world.DisableLinkCollisionsAndMenu();
                    FailIf(!world.TrySpawnEnemy(id, 0, position, "Native Minecart lethal collision", out var error), error);
                    var adapter = world.EnemySlots.Resolve(0)!;
                    var actor = (EnemyCharacter)adapter.Node;
                    var native = SharedNativeEnemyReference(rooms, link, id);
                    const int slot = 0xd080, part = 0xd0c0;
                    native[slot] = 1; native[slot + 1] = (byte)id;
                    native.Word(slot + 10, (int)position.Y * 256); native.Word(slot + 12, (int)position.X * 256);
                    var rng = world.Random.CaptureState();
                    native[0xff94] = rng.Rng1; native[0xff95] = rng.Rng2; native[0xcd00] = 1;
                    var app = new ApplicationValidationFixture(root);
                    app.StepLogicalUpdates(2, Vector2.Zero, batched: batched, afterUpdate: () => native.AdvanceEnemies(world.FrameCounter));
                    FailIf(actor.InitializationPending || actor.Health != native[slot+0x29], $"{game} ENEMY${id:x2}: initialization failed.");
                    // Exercise the real ITEM $1d collision adapter, including its response flags.
                    var memory = new OracleRuntimeState(game);
                    var cart = new MinecartCollisionRoomEntity(memory, MinecartData.For(rooms.AssetRoot));
                    cart.BindNativeItemSlot(0xd7);
                    cart.UpdateFrame(new RoomEntityFrame(link, 0, false, null), new List<RoomEntitySpawn>());
                    var origin = actor.Position.Floor() + Vector2.Right * 4;
                    memory.SetWramByte(0xd70b, (byte)origin.Y); memory.SetWramByte(0xd70d, (byte)origin.X);
                    // Both real carts deal eight damage; declare a one-hit target for all variants.
                    actor.Health = native[slot+0x29] = (byte)Math.Min(8, actor.Health);
                    native[0xcbca] = 0;
                    native.CheckDeclaredItemCollision(cart.CollisionType, cart.Damage, origin, 0, itemId:ItemId.MinecartCollision);
                    var requests = new List<RoomEntitySpawn>();
                    FailIf(!((IMinecartCollisionRoomEntity)adapter).ApplyMinecartCollision(cart, requests) || actor.Health != 0 ||
                           native[slot+0x29] != 0 || !actor.NativeHitPending || (native[slot+0x2a]&0x80)==0 ||
                           memory.ReadWramByte(cart.Address+0x2a)!=native[0xd72a],
                        $"{game} ENEMY${id:x2}: lethal ITEM $1d must publish zero HP, JUST_HIT and reaction flags without deletion.");
                    for (int update = 1; update <= 2; update++)
                    {
                        app.StepLogicalUpdates(1, Vector2.Zero, batched: batched, afterUpdate: () =>
                        {
                            native.AdvanceEnemies(world.FrameCounter);
                            native.AdvanceParts();
                        });
                        bool alive = world.EnemySlots.Resolve(0)?.Node == actor;
                        bool puff = world.EntityAdapters<DeathPuffRoomEntity>().Any();
                        FailIf(alive != (native[slot] != 0) || puff != (native[part] != 0) ||
                               alive && actor.NativeHitPending != ((native[slot+0x2a]&0x80)!=0),
                            $"{game} ENEMY${id:x2} visit {update}: hit consumption, death or physical puff timing differs (alive {alive}/{native[slot]!=0}, puff {puff}/{native[part]!=0}).");
                    }
                    world.EnableLinkCollisionsAndMenu(); link.EndCutsceneControl();
                }
            });
    }
}

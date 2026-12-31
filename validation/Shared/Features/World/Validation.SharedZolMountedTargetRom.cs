namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedZolMountedTargetRom()
    {
        // The red Zol's native state-zero handler owns its actual reaction
        // byte. Check the collision boundary without dispatching an unrelated
        // movement fixture (red Zol is not the standard walking enemy).
        foreach (var contactGame in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(contactGame, (root, _) =>
            {
                if (contactGame == OracleGame.Ages) root.LoadDebugRoom(4,0x70);
                else root._seasonsGameplay!.DebugTravel(4,0x65);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var player = root._scene.Player;
                world.Clear(); player.ClearNativeItemParents();
                player.Inventory.EquipA(0); player.Inventory.EquipB(0);
                player.WarpTo(new(80,72)); player.ClearInteractionKnockback(clearInvincibility:true);
                world.EnableLinkCollisionsAndMenu();
                const int slot=0xd080;
                var position = player.Position + Vector2.Right;
                FailIf(!world.TrySpawnEnemy(EnemyId.Zol,1,position,"red Zol body contact source",out var error),error);
                var actor=world.Entities<ZolCharacter>().Single();
                var adapter=(ZolRoomEntity)world.EnemySlots.At(0)!;
                var native=SharedNativeEnemyReference(session.Rooms,player,EnemyId.Zol);
                native.SetNativeByte(session.Rooms.RuntimeState.FieldAddress("wDisableLinkCollisionsAndMenu"),0);
                native[0xcd00]=1; native[slot]=1; native[slot+1]=EnemyId.Zol; native[slot+2]=1;
                native.Word(slot+10,(int)(position.Y*256)); native.Word(slot+12,(int)(position.X*256));
                var random=world.Random.CaptureState(); native[0xff94]=random.Rng1; native[0xff95]=random.Rng2;
                actor.InitializeState(); native.AdvanceEnemies(0);
                native.CheckEnemyAndPartCollisions(); adapter.HandleLinkContact(player);
                var physical=TasObjectSlots.Capture(session,player,true).Slots["special"][0];
                FailIf(native[slot+0x3e]!=1 || native[0xd02a]==0 || player.NativeContactMask!=native[0xd02a] ||
                    !physical.fields.TryGetValue("var2a",out var mask) || Convert.ToInt32(mask)!=native[0xd02a] ||
                    (player.PendingContactDamageRaw&255)!=native[0xd025],
                    $"{contactGame}: actual red Zol body contact reaction mask differs.");
            });
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (int weapon in new[] { ItemId.Sword, ItemId.Bomb })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(4, 0x70);
                else root._seasonsGameplay!.DebugTravel(4, 0x65);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var room = rooms.CurrentRoom;
                var world = session.Entities;
                var player = root._scene.Player;
                var memory = rooms.RuntimeState;
                world.Clear();
                // Declared flat fixture separates target selection from adjacent walls.
                for (int y = 4; y <= 8; y++)
                for (int x = 2; x <= 8; x++)
                    room.SetPositionTileAndCollision(new(x * 16 + 8, y * 16 + 8), 0xa0, 0, 0);
                var point = new Vector2(86, 98);
                var cart = new Vector2(48, 136);
                player.SetMinecartRidePosition(cart, ObjectDirection.Left, 0, Vector2.Zero);
                memory.SetField("wLinkObjectIndex", 0xd1);
                const int id = EnemyId.Zol, slot = 0xd080;
                FailIf(!world.TrySpawnEnemy(id, 1, point, "mounted target fixture", out string error), error);
                var actor = world.Entities<ZolCharacter>().Single();
                var adapter = (ZolRoomEntity)world.EnemySlots.At(0)!;
                var native = SharedNativeEnemyReference(rooms, player, id);
                native[memory.FieldAddress("wLinkObjectIndex")] = 0xd1;
                native[0xd100] = 3; native[0xd101] = SpecialObjectId.Minecart;
                native[0xd10b] = (byte)cart.Y; native[0xd10d] = (byte)cart.X;
                native[slot] = 1; native[slot + 1] = id; native[slot + 2] = 1;
                native.Word(slot + 10, (int)point.Y * 256); native.Word(slot + 12, (int)point.X * 256);
                var rng = world.Random.CaptureState();
                native[0xff94] = rng.Rng1; native[0xff95] = rng.Rng2;
                actor.InitializeState(); native.AdvanceEnemies(0);
                CheckZolNativePayload(game, actor, adapter, native, slot, 0);
                actor.SetStateForValidation(ZolState.RedWaiting, counter1: 1);
                native[slot + 6] = 1;
                // Choose an existing RNG state whose next result selects slide, not hop.
                var probe = new OracleRandom(); probe.RestoreState(world.Random.CaptureState());
                OracleRandomState seed;
                do { seed = probe.CaptureState(); } while ((probe.Next().Value & 7) == 0);
                world.Random.RestoreState(seed); native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;
                native.PublishEnemyTarget();
                var frame = new RoomEntityFrame(player, 1, false, LinkTarget: player.EnemyContactPosition);
                adapter.UpdateFrame(frame, []); native.AdvanceEnemies(1);
                CheckZolNativePayload(game, actor, adapter, native, slot, 1);
                FailIf(actor.State != ZolState.RedSliding || native[slot + 4] != 9 || native[slot + 9] != 0x14 ||
                    OracleObjectMovement.Shared.RelativeAngle(point, player.Position) == native[slot + 9],
                    $"{game}: native Zol must target the active cart rather than the offset rider.");
                adapter.UpdateFrame(frame with { Counter = 2 }, []); native.AdvanceEnemies(2);
                CheckZolNativePayload(game, actor, adapter, native, slot, 2);
                FailIf(actor.Position != new Vector2(native.Word(slot+12), native.Word(slot+10)) / 256,
                    $"{game}: Zol slide towards mounted target differs (clone {actor.Position}, ROM {native.Word(slot+12)/256f},{native.Word(slot+10)/256f}).");
                var data = ObjectCollisionDatabase.For(rooms.AssetRoot);
                int collision = weapon == ItemId.Sword ? ItemCollisionType.L1Sword : data.ItemType(ItemId.Bomb);
                FailIf(data.Effect(data.EnemyMode(id), collision) != CollisionEffect.SwordNoKnockback,
                    $"{game}: source Zol weapon must select shared ENEMYDMG_0c.");
                int damage = weapon == ItemId.Bomb ? actor.Health : 2;
                Vector2 origin = actor.Position.Floor() + Vector2.Left * 2;
                native.CheckDeclaredItemCollision(collision, damage, origin, 0, 6, (byte)weapon);
                FailIf(!adapter.ApplyMeleeItemCollision(collision,
                    new Rect2(origin - new Vector2(6, 6), new(12, 12)), origin, damage, []),
                    $"{game}: shared no-knockback weapon contact rejected.");
                FailIf(actor.Health != native[slot + 0x29] || !actor.DamageHitPending ||
                    (native[slot + 0x2a] & 0x80) == 0,
                    $"{game}: source weapon must publish damage and JUST_HIT before dispatch.");
                CheckZolNativePayload(game, actor, adapter, native, slot, 2);
                adapter.UpdateFrame(frame with { Counter = 3 }, []); native.AdvanceEnemies(3);
                CheckZolNativePayload(game, actor, adapter, native, slot, 3);
                FailIf(actor.NativeState != 0x0c || actor.NativeHitPending ||
                    (native[slot + 0x2a] & 0x80) != 0,
                    $"{game}: red Zol weapon JUST_HIT must enter split state without advancing its old timer.");

            });
    }

    private static void CheckZolNativePayload(OracleGame game, ZolCharacter actor, ZolRoomEntity adapter, BraceletRom native, int slot, int update)
    {
        FailIf(actor.NativeVisibleFlags != native[slot + 0x1a],
            $"{game} Zol update {update}: actual draw/terrain flags {actor.NativeVisibleFlags:x2}/{native[slot+0x1a]:x2}.");
        FailIf(actor.NativeState != native[slot + 4] || actor.Counter1 != native[slot + 6] ||
            actor.Counter2 != native[slot + 7] || actor.NativeAngle != native[slot + 9] ||
            actor.NativeSpeed != native[slot + 0x10] || actor.ZFixed != unchecked((short)native.Word(slot + 0x0e)) ||
            actor.SpeedZ != unchecked((short)native.Word(slot + 0x14)) ||
            actor.StunCounter != native[slot + 0x2e] ||
            actor.Animation.RemainingUpdates != native[slot + 0x20] || actor.AnimationParameter != native[slot + 0x21] ||
            !actor.InitializationPending && actor.Animation.NativeAnimationPointer != native.Word(slot + 0x22) ||
            !actor.InitializationPending && (actor.NativeCollisionRadiusY != native[slot + 0x26] ||
                actor.NativeCollisionRadiusX != native[slot + 0x27] ||
                ((ITasEnemySlotIdentity)adapter).NativeCollisionTypeByte != native[slot + 0x24] ||
                adapter.DimitriCollisionMode != native[slot + 0x25] ||
                actor.Record.RawDamage != native[slot + 0x28] ||
                actor.NativeStandardRandom != native[slot + 0x3d]) ||
            actor.Record.SubId == 0 && actor.NativeEmergenceLatch != native[slot + 0x30],
            $"{game} Zol native payload update {update}: state {actor.NativeState}/{native[slot+4]}, " +
            $"counters {actor.Counter1}/{native[slot+6]}, {actor.Counter2}/{native[slot+7]}, " +
            $"angle {actor.NativeAngle}/{native[slot+9]}, speed {actor.NativeSpeed}/{native[slot+0x10]}, " +
            $"Z {actor.ZFixed}/{unchecked((short)native.Word(slot+0x0e))}, " +
            $"animation {actor.AnimationIndex}:{actor.Animation.RemainingUpdates}/{native[slot+0x20]}, parameter {actor.AnimationParameter}/{native[slot+0x21]}.");
    }

    [Godot.IgnoreMember]
    private void ValidateSharedGreenZolPayloadRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                if (game == OracleGame.Ages) root.LoadDebugRoom(4, 0x70);
                else root._seasonsGameplay!.DebugTravel(4, 0x65);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var room = rooms.CurrentRoom;
                var world = session.Entities;
                var player = root._scene.Player;
                world.Clear();
                for (int y = 2; y <= 8; y++)
                for (int x = 2; x <= 8; x++)
                    room.SetPositionTileAndCollision(new(x * 16 + 8, y * 16 + 8), 0xa0, 0, 0);
                player.WarpTo(new(80, 80));
                var point = new Vector2(100, 96);
                const int slot = 0xd080;
                FailIf(!world.TrySpawnEnemy(EnemyId.Zol, 0, point, "green Zol payload fixture", out string error), error);
                var actor = world.Entities<ZolCharacter>().Single();
                var adapter = (ZolRoomEntity)world.EnemySlots.At(0)!;
                var native = SharedNativeEnemyReference(rooms, player, EnemyId.Zol);
                native[slot] = 1; native[slot+1] = EnemyId.Zol; native[slot+2] = 0;
                native.Word(slot+10, (int)point.Y*256); native.Word(slot+12, (int)point.X*256);
                var rng = world.Random.CaptureState();
                native[0xff94] = rng.Rng1; native[0xff95] = rng.Rng2;
                native.PublishEnemyTarget();
                var observed = new HashSet<int>();
                for (int update = 0; update < 450; update++)
                {
                    adapter.UpdateFrame(new RoomEntityFrame(player, update & 255, false,
                        LinkTarget: player.EnemyContactPosition), []);
                    native.AdvanceEnemies(update & 255);
                    CheckZolNativePayload(game, actor, adapter, native, slot, update);
                    observed.Add(actor.NativeState);
                }
                FailIf(!Enumerable.Range(8, 6).All(observed.Contains),
                    $"{game}: green Zol must visit all six native active states.");
            });
    }
}

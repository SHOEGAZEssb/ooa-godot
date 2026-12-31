
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateRoom2e3Interactions()
    {
        const double frame = 1.0 / 60.0;
        var database = new Room2e3Database();
        Room2e3InteractionRecord record = database.Record;
        EnemyHandlerDescriptor cuccoHandler =
            new EnemyDatabase(AgesGameContent.AssetRoot).EnemyHandlers.ResolveHandler(
                0x33, 0x00, "validation:room2e3");
        FailIf(
            record.Group != 2 ||
            record.Room != 0xe3 ||
            record.Order != 0 ||
            record.Id != 0x6b ||
            record.SubId != 0x0a ||
            record.Y != 0x28 ||
            record.X != 0x28 ||
            record.Var03 != 0 ||
            record.ItemRoomFlag != OracleSaveData.RoomFlagItem ||
            record.TreasureId != TreasureId.Bombs ||
            record.TreasureSubId != 0x04 ||
            record.TreasureParameter != 0 ||
            record.PostGrantWait != 30 ||
            record.PickupDistance != 0x0e ||
            record.AnimationIndex != 0x01 ||
            cuccoHandler.Classification !=
                EnemyHandlerClassification.OrderedImplemented ||
            cuccoHandler.Handler != EnemyHandlerKind.BabyCucco ||
            cuccoHandler.CollisionMode != 0 ||
            cuccoHandler.SupportsCombatSource,
            "Room 2:e3 lost its imported Bombs interaction or non-combat " +
            "ENEMY_BABY_CUCCO $33:$00 handler contract.");

        _dialogue.Close();
        _inventory.GiveTreasure(TreasureId.Bombs, 0x10);
        while (_inventory.Bombs != 0x02)
        {
            FailIf(!_inventory.TryConsumeBomb(),
                "Could not arrange a partial Bomb count for room 2:e3.");
        }
        _saveData.SetRoomFlag(
            record.Group,
            record.Room,
            checked((byte)record.ItemRoomFlag),
            value: false);
        LoadValidationRoom(record.Group, record.Room);

        MiscellaneousTreasureRoomEntity pickup =
            _entities.EntityAdapters<MiscellaneousTreasureRoomEntity>().Single();
        BabyCuccoCharacter[] cuccos =
            _entities.Entities<BabyCuccoCharacter>().ToArray();
        FailIf(
            pickup.Npc.Record.Id != 0x6b || pickup.Npc.Record.SubId != 0x0a ||
            pickup.Npc.Position != new Vector2(0x28, 0x28) ||
            pickup.RewardRecord.TreasureObject != "TREASURE_OBJECT_BOMBS_04" ||
            pickup.RewardRecord.Sprite != "spr_common_items" ||
            pickup.RewardRecord.TileBase != 0x10 ||
            pickup.RewardRecord.Palette != 0x04 ||
            pickup.RewardRecord.Animation != record.Animation ||
            pickup.Npc.CurrentAnimationPixelHash == 0 ||
            cuccos.Length != 3 ||
            _entities.RoomEnemyCount != 3 ||
            !cuccos.Select(cucco => cucco.Position).SequenceEqual(
                [
                    new Vector2(0x28, 0x48),
                    new Vector2(0x38, 0x48),
                    new Vector2(0x58, 0x48)
                ]) ||
            cuccos.Any(cucco =>
                cucco.Record is not
                    {
                        Id: EnemyId.BabyCucco,
                        SubId: 0x00,
                        RadiusY: 6,
                        RadiusX: 6,
                        Health: 127,
                        DamageQuarters: 0,
                        Animations.Length: 2
                    }),
            "Room 2:e3 did not create its source-positioned Bombs pickup " +
            "followed by the three ordered Baby Cuccos.");

        _saveData.SetRoomFlag(
            record.Group,
            record.Room,
            checked((byte)record.ItemRoomFlag));
        LoadValidationRoom(record.Group, record.Room);
        pickup = _entities.EntityAdapters<MiscellaneousTreasureRoomEntity>().Single();
        FailIf(!pickup.NativeInitializationPending || pickup.Npc.Visible,
            "Collected producer must retain its hidden placement up to the physical state-zero visit.");
        _entities.AdvanceEntityFrames(frame, _player);
        FailIf(
            _entities.EntityAdapters<MiscellaneousTreasureRoomEntity>().Count() != 0 ||
            _entities.Entities<BabyCuccoCharacter>().Count != 3,
            "ROOMFLAG_ITEM did not suppress only room 2:e3's Bombs pickup.");

        _saveData.SetRoomFlag(
            record.Group,
            record.Room,
            checked((byte)record.ItemRoomFlag),
            value: false);
        LoadValidationRoom(record.Group, record.Room);
        pickup = _entities.EntityAdapters<MiscellaneousTreasureRoomEntity>().Single();
        _player.WarpTo(new Vector2(0x36, 0x28), recordSafe: false);
        _entities.AdvanceEntityFrames(frame, _player);
        _entities.AdvanceEntityFrames(frame, _player);
        FailIf(
            pickup.NativeInitializationPending || pickup.ReadByte(0x78) != 0 || pickup.ReadByte(0x45) != 0 ||
            _inventory.Bombs != 0x02,
            "Room 2:e3's Bombs collected at the excluded Manhattan-$0e boundary.");
        _player.WarpTo(new Vector2(0x35, 0x28), recordSafe: false);
        GroundTreasurePickup child = AdvanceMiscellaneousTreasureToHeld(pickup);
        FailIf(
            child.State != PickupState.Collected ||
            _inventory.Bombs != _inventory.MaxBombs ||
            !_saveData.HasRoomFlag(
                record.Group,
                record.Room,
                checked((byte)record.ItemRoomFlag)) ||
            !_dialogue.IsOpen ||
            !_dialogue.CurrentMessage.Contains(
                "Bombs back", StringComparison.Ordinal) ||
            !_player.World.MovementDisabled ||
            !_entities.PlayerItemUsageDisabled ||
            !_entities.PlayerMenusDisabled,
            "Room 2:e3 did not refill wNumBombs before the $03:$04 grant, " +
            "set ROOMFLAG_ITEM, show TX_0076, and retain the input lease.");

        StepGameplayUpdates(3, Vector2.Zero);
        _dialogue.Close();
        StepGameplayUpdates(1, Vector2.Zero);
        StepGameplayUpdates(1, Vector2.Zero); // resume producer and install wait30.
        for (int update = 0;
            update < record.PostGrantWait - 1;
            update++)
        {
            StepGameplayUpdates(1, Vector2.Zero);
        }
        FailIf(_entities.EntityAdapters<MiscellaneousTreasureRoomEntity>().Count() != 1 || !_player.World.MovementDisabled,
            "Room 2:e3's $6b:$0a released its source wait before the 30th decrement.");
        StepGameplayUpdates(1, Vector2.Zero);
        FailIf(
            _entities.EntityAdapters<MiscellaneousTreasureRoomEntity>().Count() != 0 ||
            _player.World.MovementDisabled ||
            _entities.PlayerItemUsageDisabled ||
            _entities.PlayerMenusDisabled,
            "Room 2:e3's $6b:$0a did not release input and delete on its " +
            "30-update post-grant boundary.");

        // keep the pickup suppressed while exercising the ordered enemy
        // stream. bank0.s:enemyStandardUpdate draws var3d once for each state-0
        // Cucco; each near state-8 Cucco later consumes one shared hop value.
        LoadValidationRoom(record.Group, record.Room);
        cuccos = _entities.Entities<BabyCuccoCharacter>().ToArray();
        _player.WarpTo(new Vector2(0x90, 0x20), recordSafe: false);
        int callsBeforeInitialization = _random.Calls;
        _entities.AdvanceEntityFrames(frame, _player);
        FailIf(
            _random.Calls != callsBeforeInitialization + 3 ||
            cuccos.Any(cucco =>
                cucco.State != BabyCuccoState.Following ||
                !cucco.Visible ||
                cucco.CurrentAnimationPixelHash == 0),
            "Baby Cucco state 0 must draw common var3d once per slot and enter visible state 8.");

        _player.WarpTo(new Vector2(0x50, 0x48), recordSafe: false);
        foreach (BabyCuccoCharacter cucco in cuccos)
            cucco.Position = _player.Position;
        OracleRandomState randomState = _random.CaptureState();
        _random.RestoreState(randomState with { Rng1 = 0x40, Rng2 = 0x00 });
        int callsBeforeHops = _random.Calls;
        _entities.AdvanceEntityFrames(frame, _player);
        FailIf(
            _random.Calls != callsBeforeHops + 3 ||
            cuccos.Any(cucco =>
                cucco.State != BabyCuccoState.Hopping ||
                cucco.ZFixed != 0 ||
                cucco.SpeedZ != -0xc0),
            "The three near Baby Cuccos did not consume one shared RNG value " +
            "each and enter the 1-in-64 hop in source order.");

        for (int update = 0; update < 22; update++)
        {
            _entities.ClearSignalsAfterPlayer();
            _entities.AdvanceEntityFrames(frame, _player);
        }
        FailIf(cuccos.Any(cucco =>
                cucco.State != BabyCuccoState.Hopping ||
                cucco.ZFixed != -66 ||
                cucco.SpeedZ != 204),
            "Baby Cucco hopping lost the $ff40 speedZ / $12 gravity boundary.");
        _entities.ClearSignalsAfterPlayer();
        _entities.AdvanceEntityFrames(frame, _player);
        FailIf(cuccos.Any(cucco =>
                cucco.State != BabyCuccoState.Following ||
                cucco.ZFixed != 0),
            "Baby Cucco hopping did not land on its 23rd airborne update.");

        BabyCuccoCharacter carried = cuccos[0];
        carried.Position = new Vector2(0x50, 0x48);
        cuccos[1].Position = new Vector2(0x20, 0x20);
        cuccos[2].Position = new Vector2(0x30, 0x20);
        _player.WarpTo(new Vector2(0x4a, 0x48), recordSafe: false);
        _player.Face(Vector2I.Right);
        _inventory.GiveTreasure(_treasures.GetObject("TREASURE_OBJECT_BRACELET_00"));
        FailIf(_entities.TryUseBracelet(_player, Vector2I.Zero),
            "A Cucco which just returned to state eight must wait to publish a grabbable candidate.");
        _random.RestoreState(_random.CaptureState() with { Rng1 = 1, Rng2 = 2 });
        _entities.AdvanceEntityFrames(frame, _player);
        Vector2 preGrab = carried.Position;
        FailIf(!_entities.TryUseBracelet(_player, Vector2I.Zero) ||
            carried.State != BabyCuccoState.Held || carried.Position != preGrab ||
            !_player.IsCarryingObject,
            "The first buffered Baby Cucco was not admitted, or moved during Link's earlier visit.");
        _entities.ClearSignalsAfterPlayer();
        // Dispatch only the physical enemy's held-state handler; the
        // component-frame helper also runs the final carried-position copy.
        _entities.EntityAdapters<BabyCuccoRoomEntity>().First().UpdateFrame(
            new RoomEntityFrame(_player, _entities.FrameCounter, false), []);
        FailIf(carried.Position != preGrab || carried.CurrentAnimationFrame != 0,
            "The held handler must initialize animation without copying Link's position early.");
        _entities.UpdateHeldObjectPosition(_player);
        FailIf(carried.Position != _player.PrecisePosition.Floor() +
            new Vector2(CarriedObjectMotion.HeldOffset(_player).X, 0),
            "The native tail must copy the held Cucco's position after object visits.");
        for (int update = 0; update < 3; update++)
            _entities.AdvanceEntityFrames(frame, _player);
        FailIf(
            carried.CurrentAnimationFrame != 0,
            "Held Baby Cucco advanced before its source four-update " +
            "animation boundary.");
        _entities.AdvanceEntityFrames(frame, _player);
        FailIf(
            carried.CurrentAnimationFrame != 1,
            "Held Baby Cucco did not run enemyAnimate on its source " +
            "four-update frame boundary.");
        FailIf(!_entities.TryUseBracelet(_player, Vector2I.Right) ||
            carried.State != BabyCuccoState.Thrown ||
            carried.ThrowDirection != Vector2I.Right ||
            carried.SpeedZ != -0xf0 ||
            carried.ThrowSpeedRaw != 0x3c ||
            _player.IsCarryingObject,
            "Baby Cucco release did not start the shared weight-0 throw path.");

        int landingSounds =
            _sound.PlayRequestsFor(SoundId.SndBombLand);
        for (int update = 0;
            update < 180 && carried.State == BabyCuccoState.Thrown;
            update++)
        {
            _entities.AdvanceEntityFrames(frame, _player);
        }
        FailIf(
            carried.State != BabyCuccoState.Following ||
            _sound.PlayRequestsFor(SoundId.SndBombLand) <=
                landingSounds ||
            _entities.RoomEnemyCount != 3,
            "Thrown Baby Cucco did not bounce with SND_BOMB_LAND and return " +
            "to counted, grabbable state 8.");

        GD.Print(
            "Validated room 2:e3 $6b:$0a and $33:$00: imported Bombs " +
            "placement/visual/refill/item flag/input lease plus three ordered " +
            "Baby Cuccos with shared-RNG chase/hop, held animation, and " +
            "bracelet throw/bounce.");
    }
}

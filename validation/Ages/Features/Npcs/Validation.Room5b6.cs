
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateRoom5b6Interactions()
    {
        const double frame = 1.0 / 60.0;
        var database = new Room5b6Database();
        Room5b6InteractionRecord record = database.Record;
        FailIf(
            record.Group != 5 ||
            record.Room != 0xb6 ||
            record.Order != 0 ||
            record.Id != 0x6b ||
            record.SubId != 0x0b ||
            record.Var03 != 0x01 ||
            record.ItemRoomFlag != OracleSaveData.RoomFlagItem ||
            record.TreasureId != 0x52 ||
            record.TreasureSubId != 0 ||
            record.TreasureParameter != 0 ||
            record.PostGrantWait != 30 ||
            record.CollisionRadiusY != 0x02 ||
            record.CollisionRadiusX != 0x02 ||
            record.PickupDistance != 0x0e ||
            record.RememberedIdValue != 0 ||
            record.AnimationIndex != 0x02,
            "Room 5:b6 lost its imported $6b:$0b Cheval Rope placement, " +
            "var03 branch, item flag, collision radius, or script constants.");

        _dialogue.Close();
        // give/Lose preserves the behaviour variable, letting the test prove
        // TREASURE_CHEVAL_ROPE parameter $00 clears the death-respawn copy.
        _inventory.GiveTreasure(
            record.TreasureId, SpecialObjectId.Moosh);
        FailIf(!_inventory.LoseTreasure(record.TreasureId),
            "Could not arrange an unowned Cheval Rope for room 5:b6.");
        CompanionRuntimeState.Remember(
            _entities.RuntimeState,
            SpecialObjectId.Moosh,
            group: 0,
            room: 0x80,
            new Vector2(0x58, 0x68));
        RememberedCompanion remembered =
            CompanionRuntimeState.ReadRemembered(_entities.RuntimeState);
        _saveData.SetRoomFlag(
            record.Group,
            record.Room,
            checked((byte)record.ItemRoomFlag),
            value: false);
        LoadValidationRoom(record.Group, record.Room);

        MiscellaneousTreasureRoomEntity pickup =
            _entities.EntityAdapters<MiscellaneousTreasureRoomEntity>().Single();
        FailIf(
            pickup.Npc.Record.Id != 0x6b || pickup.Npc.Record.SubId != 0x0b ||
            pickup.Npc.Position != new Vector2(0x28, 0x48) ||
            pickup.RewardRecord.TreasureObject != record.TreasureObject ||
            pickup.RewardRecord.Sprite != "spr_quest_items_2" ||
            pickup.RewardRecord.TileBase != 0x10 ||
            pickup.RewardRecord.Palette != 0x03 ||
            pickup.RewardRecord.Animation != record.Animation ||
            pickup.RewardRecord.Source != "mainData.s:group5Mapb6ObjectData" ||
            pickup.Npc.CurrentAnimationPixelHash == 0,
            "Room 5:b6 did not create the source-positioned and source-drawn " +
            "$6b:$0b Cheval Rope interaction.");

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
            _entities.EntityAdapters<MiscellaneousTreasureRoomEntity>().Count() != 0,
            "ROOMFLAG_ITEM did not suppress room 5:b6's $6b:$0b interaction " +
            "on re-entry.");

        _saveData.SetRoomFlag(
            record.Group,
            record.Room,
            checked((byte)record.ItemRoomFlag),
            value: false);
        LoadValidationRoom(record.Group, record.Room);
        pickup = _entities.EntityAdapters<MiscellaneousTreasureRoomEntity>().Single();
        _player.WarpTo(new Vector2(0x36, 0x48), recordSafe: false);
        _entities.AdvanceEntityFrames(frame, _player);
        _entities.AdvanceEntityFrames(frame, _player);
        FailIf(
            pickup.NativeInitializationPending || pickup.ReadByte(0x78) != 0 || pickup.ReadByte(0x45) != 0 ||
            _inventory.HasTreasure(record.TreasureId),
            "Room 5:b6's $6b:$0b collected at objectCheckLinkWithinDistance's " +
            "excluded Manhattan-distance $0e boundary.");
        _player.WarpTo(new Vector2(0x2f, 0x4f), recordSafe: false);
        _entities.AdvanceEntityFrames(frame, _player);
        FailIf(
            pickup.NativeInitializationPending || pickup.ReadByte(0x78) != 0 || pickup.ReadByte(0x45) != 0 ||
            _inventory.HasTreasure(record.TreasureId),
            "Room 5:b6's $6b:$0b lost objectCheckLinkWithinDistance's " +
            "Manhattan geometry at the $07+$07 diagonal boundary.");

        _player.WarpTo(new Vector2(0x35, 0x48), recordSafe: false);
        GroundTreasurePickup child = AdvanceMiscellaneousTreasureToHeld(pickup);
        RememberedCompanion duringHeldItem =
            CompanionRuntimeState.ReadRemembered(_entities.RuntimeState);
        FailIf(
            child.State != PickupState.Collected ||
            !child.Held ||
            !_inventory.HasTreasure(record.TreasureId) ||
            !_saveData.HasRoomFlag(
                record.Group,
                record.Room,
                checked((byte)record.ItemRoomFlag)) ||
            _inventory.RememberedCompanionId != 0 ||
            duringHeldItem.Id != SpecialObjectId.Moosh ||
            !_dialogue.IsOpen ||
            !_dialogue.CurrentMessage.Contains(
                "Cheval", StringComparison.Ordinal) ||
            !_dialogue.CurrentMessage.Contains(
                "Rope", StringComparison.Ordinal) ||
            !_player.World.MovementDisabled ||
            !_entities.PlayerItemUsageDisabled ||
            !_entities.PlayerMenusDisabled,
            "Touching room 5:b6's $6b:$0b did not grant and display " +
            "TREASURE_CHEVAL_ROPE $52:$00, set ROOMFLAG_ITEM, clear the " +
            "death-respawn companion ID, and retain the source input lease.");

        StepGameplayUpdates(3, Vector2.Zero);
        _dialogue.Close();
        StepGameplayUpdates(1, Vector2.Zero);
        FailIf(
            !child.Finished || pickup.Finished ||
            CompanionRuntimeState.ReadRemembered(_entities.RuntimeState).Id !=
                SpecialObjectId.Moosh,
            "The room 5:b6 Rope did not finish its held-item command before " +
            "the following wRememberedCompanionId write.");

        StepGameplayUpdates(1, Vector2.Zero);
        RememberedCompanion afterScriptWrite =
            CompanionRuntimeState.ReadRemembered(_entities.RuntimeState);
        FailIf(
            afterScriptWrite.Id != 0 ||
            afterScriptWrite.Group != remembered.Group ||
            afterScriptWrite.Room != remembered.Room ||
            afterScriptWrite.Y != remembered.Y ||
            afterScriptWrite.X != remembered.X ||
            _entities.EntityAdapters<MiscellaneousTreasureRoomEntity>().Count() != 1,
            "Room 5:b6 did not write only wRememberedCompanionId after " +
            "giveitem returned and before wait 30 began.");
        for (int update = 0;
            update < record.PostGrantWait - 1;
            update++)
        {
            StepGameplayUpdates(1, Vector2.Zero);
        }
        FailIf(
            _entities.EntityAdapters<MiscellaneousTreasureRoomEntity>().Count() != 1 ||
            !_player.World.MovementDisabled,
            "Room 5:b6's $6b:$0b released input before wait 30 completed.");
        StepGameplayUpdates(1, Vector2.Zero);
        FailIf(
            _entities.EntityAdapters<MiscellaneousTreasureRoomEntity>().Count() != 0 ||
            _player.World.MovementDisabled ||
            _entities.PlayerItemUsageDisabled ||
            _entities.PlayerMenusDisabled,
            "Room 5:b6's $6b:$0b did not delete and release input on the " +
            "30th post-dialogue update.");

        GD.Print(
            "Validated room 5:b6 $6b:$0b: imported Cheval Rope placement/" +
            "visual, strict Manhattan-$0e touch boundary, $52:$00 grant and item flag, " +
            "held-item ordering, both companion-ID writes, input lease, and " +
            "30-update deletion boundary.");
    }
}

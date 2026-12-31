
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateLeverSlidingBlockPreloadRom()
    {
        LoadValidationRoom(5, 0xbf);
        _player.WarpTo(new Vector2(28, 168), recordSafe: false);
        var memory = _entities.RuntimeState;
        var native = new BraceletRom(_rooms.CurrentRoom, _player.Position, 2, 0xff);
        native.LoadSave(_saveData);
        int scrollAddress = memory.FieldAddress("wScrollMode");
        memory.SetField("wScrollMode", 8);
        native.SetNativeByte(scrollAddress, 8);
        var blocks = _entities.Entities<LeverSlidingBlockRoomEntity>()
            .OrderBy(block => block.BaseRecord.X).ToArray();
        FailIf(blocks.Length != 2, "The imported lever-linked shape requires two blocks.");
        for (int i = 0; i < blocks.Length; i++)
        {
            var block = blocks[i];
            int address = 0xd140 + i * 0x100;
            native[address] = 1;
            native[address + 1] = 0x6b;
            native[address + 2] = 0x0d;
            native[address + 0x0b] = (byte)block.Position.Y;
            native[address + 0x0d] = (byte)block.Position.X;
            FailIf(!block.NativeInitializationPending || block.Visible || block.NativeState![0x43] != 0,
                "Lever block placement must remain hidden in native state0.");
        }
        native.AdvanceInteractions(_entities.FrameCounter);
        for (int i = 0; i < blocks.Length; i++)
        {
            var block = blocks[i];
            int address = 0xd140 + i * 0x100;
            var presentation = block.PrepareForScreenTransition(_player, []);
            FailIf(presentation != ScreenTransitionPresentation.Visible ||
                block.NativeState![0x44] != native[address + 4] ||
                block.NativeState[0x43] != native[address + 3] ||
                block.NativeState[0x7d] != native[address + 0x3d] ||
                block.NativeDrawFlags != native[address + 0x1a] ||
                block.CurrentAnimationCounter != native[address + 0x20] ||
                block.Position != new Vector2(native[address + 0x0d], native[address + 0x0b]),
                $"Lever-linked block {i} native scrolling state0 fallthrough differs.");
            int animation = block.CurrentAnimationCounter;
            block.PrepareForScreenTransition(_player, []);
            FailIf(block.CurrentAnimationCounter != animation,
                "An initialized lever block must freeze during subsequent scrolling visits.");
        }
    }

    private GroundTreasurePickup AdvanceMiscellaneousTreasureToHeld(MiscellaneousTreasureRoomEntity producer)
    {
        void Visit() => _entities.AdvanceEntityFrames(FixedUpdateClock.UpdateDelta, _player);
        Visit();
        FailIf(producer.ReadByte(0x78) != 1 || producer.ReadByte(0x45) != 0 || _dialogue.IsOpen,
            "The native miscellaneous treasure contact probe must yield for one update.");
        Visit();
        FailIf(producer.ReadByte(0x45) != 1 || producer.Npc.Visible || _dialogue.IsOpen ||
            _entities.Entities<GroundTreasurePickup>().Any(),
            "Native writeobjectbyte hides the producer and yields before the item command.");
        Visit();
        FailIf(_dialogue.IsOpen || _entities.Entities<GroundTreasurePickup>().Any(),
            "Native jumptable_objectbyte must yield before allocating the treasure child.");
        Visit();
        var child = _entities.Entities<GroundTreasurePickup>().Single();
        FailIf(_dialogue.IsOpen || child.State != PickupState.Spawning,
            "Native giveitem allocates and initializes the child before its grant visit.");
        Visit();
        FailIf(!_dialogue.IsOpen || child.State != PickupState.Collected || child.Held,
            "The native treasure child's first collection visit opens text before the held pose.");
        Visit();
        FailIf(!child.Held || producer.Finished,
            "Native treasure presentation is owned by the independent child, not its producer.");
        return child;
    }

    [Godot.IgnoreMember]
    private void ValidateRoom5bfInteractions()
    {
        const int group = 5;
        const int roomId = 0xbf;
        const double frame = 1.0 / 60.0;
        var database = new Room5bfDatabase();
        FailIf(
            database.Records.Count != 5 ||
            !database.Records.Select(record => record.Kind).SequenceEqual(
                new[]
                {
                    Room5bfInteractionKind.Flippers,
                    Room5bfInteractionKind.SlidingBlock,
                    Room5bfInteractionKind.SlidingBlock,
                    Room5bfInteractionKind.Lever,
                    Room5bfInteractionKind.LeverConnection
                }) ||
            database.Constants.Group != group ||
            database.Constants.Room != roomId ||
            database.Constants.LeverLength != 0x40 ||
            database.Constants.PullSpeed != 0x0a ||
            database.Constants.PostGrantWait != 30 ||
            database.Constants.CollisionRadiusY != 0x02 ||
            database.Constants.CollisionRadiusX != 0x02 ||
            database.Constants.PickupDistance != 0x0e ||
            database.BlockPalette.Length != 4,
            "Room 5:bf lost its imported flippers/block/block/lever order, " +
            "lever constants, or PALH_a3 palette.");

        _dialogue.Close();
        _inventory.LoseTreasure(TreasureId.Flippers);
        _saveData.SetRoomFlag(
            group, roomId, OracleSaveData.RoomFlagItem, value: false);
        LoadValidationRoom(group, roomId);

        MiscellaneousTreasureRoomEntity pickup =
            _entities.EntityAdapters<MiscellaneousTreasureRoomEntity>().Single();
        LeverSlidingBlockRoomEntity[] blocks = _entities
            .Entities<LeverSlidingBlockRoomEntity>()
            .OrderBy(block => block.BaseRecord.X)
            .ToArray();
        LeverRoomEntity lever = _entities.Entities<LeverRoomEntity>().Single();
        FailIf(_entities.Entities<LeverConnectionRoomEntity>().Count != 0,
            "Room $5:$bf must allocate the $61:$80 connection on its parent's first visit.");
        _entities.AdvanceEntityFrames(frame, _player);
        LeverConnectionRoomEntity connection =
            _entities.Entities<LeverConnectionRoomEntity>().Single();
        // interactionCode61 calls interactionInitGraphics for both parent and child.
        byte leverHeader = InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot).Get(0x61, 0);
        FailIf(leverHeader != 0x72, "The ROM lever graphics header must be $72.");
        _ = _entities.ObjectGraphics.ResidentTileBase(leverHeader);
        FailIf(
            pickup.RewardRecord.TreasureObject != "TREASURE_OBJECT_FLIPPERS_00" ||
            pickup.RewardRecord.Source != "mainData.s:group5MapbfObjectData" ||
            pickup.Npc.Position != new Vector2(0xb8, 0x1c) ||
            blocks.Length != 2 ||
            blocks[0].Position != new Vector2(0xb0, 0x38) ||
            blocks[1].Position != new Vector2(0xc0, 0x38) ||
            lever.Position != new Vector2(0x78, 0x10) ||
            connection.Position != new Vector2(0x78, 0x10) ||
            !blocks[0].CurrentAnimationUsesColor(database.BlockPalette[1]),
            "Room 5:bf did not create the source-positioned flippers, two " +
            "PALH_a3 blocks, lever, and source-created connection " +
            $"(pickup={pickup.Npc.Position}, blocks={blocks.Length}/" +
            $"{string.Join(',', blocks.Select(block => block.Position))}, " +
            $"lever={lever.Position}, connection={connection.Position}, " +
            $"opaque={blocks[0].CurrentAnimationOpaquePixels}, " +
            $"hash={blocks[0].CurrentAnimationPixelHash:x16}, " +
            $"palette1={blocks[0].CurrentAnimationUsesColor(database.BlockPalette[1])}, " +
            $"palette2={blocks[0].CurrentAnimationUsesColor(database.BlockPalette[2])}, " +
            $"palette3={blocks[0].CurrentAnimationUsesColor(database.BlockPalette[3])}).");

        _saveData.SetRoomFlag(
            group, roomId, OracleSaveData.RoomFlagItem);
        LoadValidationRoom(group, roomId);
        pickup = _entities.EntityAdapters<MiscellaneousTreasureRoomEntity>().Single();
        FailIf(!pickup.NativeInitializationPending || pickup.Npc.Visible,
            "Collected flippers must still reserve their source interaction slot before the first visit.");
        _entities.AdvanceEntityFrames(frame, _player);
        FailIf(
            _entities.EntityAdapters<MiscellaneousTreasureRoomEntity>().Count() != 0 ||
            _entities.Entities<LeverSlidingBlockRoomEntity>().Count != 2 ||
            _entities.Entities<LeverRoomEntity>().Count != 1 ||
            _entities.Entities<LeverConnectionRoomEntity>().Count != 1,
            "ROOMFLAG_ITEM did not suppress only room 5:bf's $6b:$0c " +
            "flippers interaction on re-entry.");

        // the $6b script falls through from state 0 to its collection check,
        // disables input, grants the item, and retains that lease for 30
        // updates after the get-item textbox closes.
        _inventory.LoseTreasure(TreasureId.Flippers);
        _saveData.SetRoomFlag(
            group, roomId, OracleSaveData.RoomFlagItem, value: false);
        LoadValidationRoom(group, roomId);
        pickup = _entities.EntityAdapters<MiscellaneousTreasureRoomEntity>().Single();
        _player.WarpTo(new Vector2(0xbf, 0x23), recordSafe: false);
        _entities.AdvanceEntityFrames(frame, _player);
        _entities.AdvanceEntityFrames(frame, _player);
        FailIf(
            pickup.NativeInitializationPending || pickup.ReadByte(0x78) != 0 || pickup.ReadByte(0x45) != 0 ||
            _inventory.HasTreasure(TreasureId.Flippers),
            "Room 5:bf's $6b:$0c collected at objectCheckLinkWithinDistance's " +
            "excluded Manhattan-distance $0e boundary.");
        _player.WarpTo(new Vector2(0xbf, 0x22), recordSafe: false);
        GroundTreasurePickup child = AdvanceMiscellaneousTreasureToHeld(pickup);
        FailIf(
            child.State != PickupState.Collected ||
            !child.Held ||
            !_inventory.HasTreasure(TreasureId.Flippers) ||
            !_saveData.HasRoomFlag(
                group, roomId, OracleSaveData.RoomFlagItem) ||
            !_dialogue.IsOpen ||
            !_dialogue.CurrentMessage.Contains(
                "Flippers", StringComparison.Ordinal) ||
            !_player.World.MovementDisabled ||
            !_entities.PlayerItemUsageDisabled ||
            !_entities.PlayerMenusDisabled,
            "Touching room 5:bf's $6b:$0c did not grant and " +
            "display TREASURE_FLIPPERS $2e:$00 under the source input lease.");

        StepGameplayUpdates(3, Vector2.Zero);
        _dialogue.Close();
        StepGameplayUpdates(1, Vector2.Zero);
        FailIf(
            !child.Finished || pickup.Finished ||
            _entities.EntityAdapters<MiscellaneousTreasureRoomEntity>().Count() != 1,
            "Closing the room 5:bf Flippers textbox did not end the held " +
            "treasure while retaining its source 30-update script wait.");
        StepGameplayUpdates(1, Vector2.Zero); // producer installs wait30 after its child has retired.
        for (int update = 0; update < database.Constants.PostGrantWait - 1; update++)
            StepGameplayUpdates(1, Vector2.Zero);
        FailIf(
            _entities.EntityAdapters<MiscellaneousTreasureRoomEntity>().Count() != 1 ||
            !_player.World.MovementDisabled,
            "Room 5:bf's $6b:$0c released input before wait 30 completed.");
        StepGameplayUpdates(1, Vector2.Zero);
        FailIf(
            _entities.EntityAdapters<MiscellaneousTreasureRoomEntity>().Count() != 0 ||
            _player.World.MovementDisabled ||
            _entities.PlayerItemUsageDisabled ||
            _entities.PlayerMenusDisabled,
            "Room 5:bf's $6b:$0c did not delete and release input on the " +
            "30th post-dialogue update.");

        _inventory.LoseTreasure(TreasureId.Flippers);
        _saveData.SetRoomFlag(
            group, roomId, OracleSaveData.RoomFlagItem, value: false);
        LoadValidationRoom(group, roomId);
        blocks = _entities.Entities<LeverSlidingBlockRoomEntity>()
            .OrderBy(block => block.BaseRecord.X)
            .ToArray();
        lever = _entities.Entities<LeverRoomEntity>().Single();
        _entities.AdvanceEntityFrames(frame, _player);
        connection = _entities.Entities<LeverConnectionRoomEntity>().Single();
        _player.WarpTo(new Vector2(0x78, 0x1c), recordSafe: false);
        _player.Face(Vector2I.Up);
        _sound.ClearPlayRequestAudit();
        FailIf(
            !_playerWorld.TryUseBracelet(_player, primaryButton: false) ||
            _bracelet.State != BraceletState.PullingInteraction ||
            !lever.Grabbed ||
            _player.Position != new Vector2(0x78, 0x1c),
            "ITEM_BRACELET did not grab room 5:bf's downward $61:$30 lever " +
            "and snap Link to its source +$0c Y offset.");

        void PullLever(Vector2 input)
        {
            FailIf(
                !_playerWorld.UpdateBracelet(
                    _player,
                    input,
                    primaryHeld: false,
                    secondaryHeld: true,
                    itemButtonJustPressed: false),
                "ITEM_BRACELET released room 5:bf's lever while its assigned " +
                "button remained held.");
            _entities.AdvanceEntityFrames(frame, _player);
            _sound.Tick();
        }

        PullLever(Vector2.Zero);
        FailIf(
            lever.PullDistance != 0 || lever.Position.Y != 0x10,
            "Holding room 5:bf's lever without moving down changed its pull distance.");
        for (int update = 0; update < 3; update++)
            PullLever(Vector2.Down);
        FailIf(
            lever.PullDistance != 0 ||
            _sound.PlayRequestsFor(SoundId.SndMoveBlock) != 0,
            "Room 5:bf's SPEED_40 lever advanced its high byte or move sound " +
            "before four quarter-pixel updates.");
        PullLever(Vector2.Down);
        FailIf(
            lever.PullDistance != 1 || lever.Position.Y != 0x11 ||
            _sound.PlayRequestsFor(SoundId.SndMoveBlock) != 1,
            "Room 5:bf's SPEED_40 lever lost its first four-update pixel/sound boundary.");
        for (int update = 4; update < 376; update++)
            PullLever(Vector2.Down);
        FailIf(
            lever.PullDistance != 0xc0 ||
            lever.Position != new Vector2(0x78, 0x50) ||
            _player.Position != new Vector2(0x78, 0x5c) ||
            connection.Phase != 4 ||
            connection.Position != new Vector2(0x78, 0x30) ||
            blocks[0].PullOffset != 15 ||
            blocks[1].PullOffset != 15 ||
            _sound.PlayRequestsFor(SoundId.SndMoveBlock) != 7 ||
            _sound.PlayRequestsFor(SoundId.SndOpenChest) != 1,
            "Room 5:bf's lever did not reach flagged distance $c0 after 376 " +
            "parent updates (256 SPEED_40 updates, six 20-update rests), seven move sounds, one open sound, and the " +
            $"same-pass five-phase connection update. distance=${lever.PullDistance:x2}, lever={lever.Position}, Link={_player.Position}, " +
            $"connection={connection.Phase}/{connection.Position}, blocks={blocks[0].PullOffset}/{blocks[1].PullOffset}, " +
            $"sounds={_sound.PlayRequestsFor(SoundId.SndMoveBlock)}/{_sound.PlayRequestsFor(SoundId.SndOpenChest)}.");

        PullLever(Vector2.Zero);
        FailIf(
            blocks[0].Position.X != 0xa0 ||
            blocks[1].Position.X != 0xd0 ||
            blocks[0].PullOffset != 16 ||
            blocks[1].PullOffset != 16,
            "Room 5:bf's blocks did not consume flagged pull distance $c0 " +
            "one source-ordered update after the lever reached full extension.");

        FailIf(
            _playerWorld.UpdateBracelet(
                _player,
                Vector2.Zero,
                primaryHeld: false,
                secondaryHeld: false,
                itemButtonJustPressed: false) ||
            _bracelet.State != BraceletState.Idle,
            "Releasing ITEM_BRACELET did not detach room 5:bf's lever.");
        _entities.AdvanceEntityFrames(frame, _player);
        FailIf(
            lever.PullDistance != 0xc0 || lever.Position.Y != 0x50,
            "Room 5:bf's lever retracted during its source release substate update.");
        _entities.AdvanceEntityFrames(frame, _player);
        FailIf(
            lever.PullDistance != 0x3f || lever.Position.Y != 0x4f,
            "Room 5:bf's lever did not begin SPEED_40 self-retraction on the " +
            "update after release.");

        // state 3 falls through to state 1, so the lever is grabbable again
        // while retracting.
        FailIf(
            !_playerWorld.TryUseBracelet(_player, primaryButton: false) ||
            _bracelet.State != BraceletState.PullingInteraction ||
            !lever.Grabbed ||
            _player.Position != new Vector2(0x78, 0x5b),
            "Room 5:bf's lever was not re-grabbable during self-retraction.");
        PullLever(Vector2.Zero);
        _playerWorld.UpdateBracelet(
            _player,
            Vector2.Zero,
            primaryHeld: false,
            secondaryHeld: false,
            itemButtonJustPressed: false);
        _entities.AdvanceEntityFrames(frame, _player);

        int retractUpdates = 0;
        while (lever.PullDistance > 8 && retractUpdates++ < 260)
            _entities.AdvanceEntityFrames(frame, _player);
        FailIf(
            lever.PullDistance != 8,
            "Room 5:bf's lever did not retain byte-exact pull distance 8 " +
            "during SPEED_40 self-retraction.");
        _player.WarpTo(new Vector2(0xb8, 0x38), recordSafe: false);
        _entities.AdvanceEntityFrames(frame, _player);
        FailIf(
            !_player.SideScrollSquished ||
            blocks[0].PullOffset != 2 ||
            blocks[0].Position.X != 0xae,
            "Room 5:bf's left block did not apply the source $fe/$ff " +
            "horizontal squish window around $38,$b8.");
        while (lever.PullDistance != 0 && retractUpdates++ < 300)
            _entities.AdvanceEntityFrames(frame, _player);
        _entities.AdvanceEntityFrames(frame, _player);
        FailIf(
            lever.PullDistance != 0 || lever.Position.Y != 0x10 ||
            blocks[0].Position.X != 0xb0 ||
            blocks[1].Position.X != 0xc0 ||
            connection.Phase != 0 ||
            connection.Position.Y != 0x10 ||
            _sound.PlayRequestsFor(SoundId.SndOpenChest) != 1,
            "Room 5:bf's lever, blocks, and connection did not return to " +
            "their source base state without replaying SND_OPENCHEST.");

        GD.Print(
            "Validated room 5:bf: ordered $6b:$0c Flippers grant/flag/input " +
            "wait, PALH_a3 $6b:$0d blocks and squish window, retained " +
            "Bracelet $61:$30 pull/re-grab/retract, flagged $c0 distance, " +
            "source-order block lag, five connection phases, and $71/$6c sounds.");
    }
}

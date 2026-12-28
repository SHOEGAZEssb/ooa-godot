using System.Reflection;

namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateRaft()
    {
        var database = new RaftDatabase();
        RaftBehavior behavior = database.Behavior;
        FailIf(
            database.GetPlacements(1, 0xa7).Single() is not
                { SubId: 1, Y: 0x58, X: 0x78 } ||
            database.GetPlacements(1, 0xa9).Single() is not
                { SubId: 0, Y: 0x38, X: 0x78 } ||
            behavior.DismountCollision != 0x18 ||
            behavior.ValidTiles is not [0xfc, 0xe0, 0xe1, 0xe2, 0xe3, 0xfa, 0xe9],
            "INTERAC_RAFT placement or valid-water order changed.");

        OracleRoomData oceanRoom = _world.LoadRoom(1, 0xa8);
        Vector2 deepWater = default;
        bool foundDeepWater = false;
        for (int y = 0; y < oceanRoom.HeightInTiles && !foundDeepWater; y++)
        for (int x = 0; x < oceanRoom.WidthInTiles; x++)
        {
            Vector2 candidate = new(x * 16 + 8, y * 16 + 8);
            if (oceanRoom.GetTerrainInfo(candidate).Collision != 0x10 ||
                oceanRoom.IsSolid(candidate))
                continue;
            deepWater = candidate;
            foundDeepWater = true;
            break;
        }
        FailIf(!foundDeepWater,
            "Room 1:a8 no longer exposes a non-solid collision-$10 ocean tile.");
        var oceanRaft = new RaftRoomEntity(
            new RaftSpawn(deepWater, ObjectDirection.Up, 1, 0xa8),
            oceanRoom, behavior, _saveData, _entities.RuntimeState, _entities);
        FailIf(
            oceanRaft.CanDismountAt(deepWater),
            "SPECIALOBJECT_RAFT allowed a dismount onto collision-$10 ocean water.");
        oceanRaft.QueueFree();

        CompanionRuntimeState.Clear(
            _entities.RuntimeState, SpecialObjectId.Raft);
        CompanionRuntimeState.ForgetRemembered(_entities.RuntimeState);
        LoadValidationRoom(1, 0xa8);
        FailIf(
            _entities.Entities<RaftRoomEntity>().Count != 0,
            "Room 1:a8 unexpectedly contained a raft during forced-walk validation.");
        _player.WarpTo(deepWater, recordSafe: false);
        _player.RequestNativeForcedMovement(4,0,0);
        _player.AdvanceApplicationUpdate();
        _player.AdvanceApplicationUpdate();
        FailIf(
            _player.IsDrowning,
            "LINK_STATE_FORCE_MOVEMENT entered normal ocean drowning before " +
            "the raft could advance Link onto land.");
        _player.EndForcedRoomEntryMovement();

        _saveData.SetGlobalFlag(behavior.ChangedRoomsFlag, value: false);
        LoadValidationRoom(1, 0xa7);
        _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter);
        FailIf(
            _entities.Entities<RaftInteractionRoomEntity>().Count != 0,
            "Room 1:a7 spawned subid $01 before Rafton changed rooms.");

        _saveData.SetGlobalFlag(behavior.ChangedRoomsFlag);
        LoadValidationRoom(1, 0xa7);
        _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter);
        var waiting = _entities.Entities<RaftInteractionRoomEntity>().Single();
        FailIf(
            waiting.AnimationIndex != 0,
            "INTERAC_RAFT did not initialize direction&1 animation $00.");

        _player.WarpTo(new Vector2(0x78, 0x53), recordSafe: false);
        _inventory.GiveTreasure(TreasureId.Feather, 1);
        _player.AdvanceTopDownAirUpdateForValidation(startJump: true);
        for (int update = 0; update < 8; update++)
        {
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
            FailIf(
                !_player.TopDownAirborne || _entities.RaftSpecialObjectPresent ||
                waiting.ZIndex != ObjectDrawPriority.FixedLowPriorityZIndex ||
                waiting.ZIndex >= _player.ZIndex,
                "Room 1:a7 INTERAC_RAFT $e6 must remain at source priority " +
                "$03 beneath Link during the ascending Feather jump.");
            _player.AdvanceTopDownAirUpdateForValidation();
        }
        _player.WarpTo(new Vector2(0x78, 0x53), recordSafe: false);
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        RaftRoomEntity raft = _entities.Entities<RaftRoomEntity>().Single();
        FailIf(raft.LinkRiding || _player.RaftRideActive,
            "INTERAC_RAFT $e6 ran SPECIALOBJECT_RAFT $13 state $00 in the allocation update.");
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            !raft.LinkRiding || !_player.RaftRideActive ||
            raft.ZIndex >= _player.ZIndex ||
            !CompanionRuntimeState.IsActive(
                _entities.RuntimeState, SpecialObjectId.Raft),
            "INTERAC_RAFT did not promote to SPECIALOBJECT_RAFT $13.");
        RememberedCompanion remembered =
            CompanionRuntimeState.ReadRemembered(_entities.RuntimeState);
        FailIf(
            remembered is not { Id: SpecialObjectId.Raft, Group: 1, Room: 0xa7, Y: 0x58, X: 0x78 },
            "SPECIALOBJECT_RAFT did not save its initial local respawn and " +
            "remembered companion position.");

        Vector2 expected = raft.PrecisePosition;
        OracleObjectMovement.Shared.ApplySpeed(
            ref expected, behavior.Speed, ObjectAngle.Left);
        Input.ActionPress("move_left");
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        Input.ActionRelease("move_left");
        FailIf(
            !raft.PrecisePosition.IsEqualApprox(expected) ||
            raft.Direction != 3 || raft.AnimationIndex != 1,
            "SPECIALOBJECT_RAFT did not apply SPEED_e0 left movement and " +
            "select direction&1 animation $01.");

        Input.ActionPress("move_up");
        for (int update = 0; update < 60 && raft.LinkRiding; update++)
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        Input.ActionRelease("move_up");
        FailIf(raft.LinkRiding || raft.ZIndex >= _player.ZIndex,
            "Room 1:a7 SPECIALOBJECT_RAFT $13 must stay beneath Link " +
            "while dismounting onto the dock.");
        for (int update = 0; update < 12; update++)
        {
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        }
        waiting = _entities.Entities<RaftInteractionRoomEntity>().Single();
        FailIf(waiting.ZIndex != ObjectDrawPriority.FixedLowPriorityZIndex,
            "Dismounted INTERAC_RAFT $e6:$02 did not restore source priority $03.");
        _player.EndForcedRoomEntryMovement();
        _player.WarpTo(waiting.PrecisePosition + new Vector2(0, -5), recordSafe: false);
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        raft = _entities.Entities<RaftRoomEntity>().Single();
        FailIf(!raft.LinkRiding,
            "Room 1:a7 INTERAC_RAFT $e6:$02 could not be remounted.");

        // source setObjectsEnabledTo2 retains the outgoing enabled03 slot.
        // Exercise actual $1:a6 -> $a7 parsing/scrolling with that live owner.
        LoadValidationRoom(1, 0xa6);
        raft = _entities.Entities<RaftRoomEntity>().Single();
        raft.SetScreenTransitionPosition(new(152, 72), Vector2.Zero, _player);
        StepGameplayUpdates(1, Vector2.Zero);
        _transitions.BeginValidationScroll(_player, Vector2I.Right, 0xa7);
        FailIf(_entities.Entities<RaftRoomEntity>().Count != 0 ||
            !_entities.OutgoingEntities<RaftRoomEntity>().Contains(raft),
            "Room 1:a7 must retain the outgoing reserved raft instead of creating an incoming copy or a placed $e6 actor.");
        for (int update = 0; IsTransitioning && update < 180; update++)
            StepGameplayUpdates(1, Vector2.Zero);
        FailIf(IsTransitioning || _rooms.CurrentRoom.Id != 0xa7 ||
            _entities.Entities<RaftRoomEntity>().Count != 1 ||
            !ReferenceEquals(_entities.Entities<RaftRoomEntity>().Single(), raft),
            "Completed $1:a6 -> $a7 must transfer the same raft to the destination room.");
        _player.EndRaftRide(_player.PrecisePosition, ObjectDirection.Up);

        CompanionRuntimeState.Clear(
            _entities.RuntimeState, SpecialObjectId.Raft);
        LoadValidationRoom(1, 0xa7);
        _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter);
        FailIf(
            _entities.RaftSpecialObjectPresent ||
            _entities.Entities<RaftInteractionRoomEntity>().Single().ZIndex !=
                ObjectDrawPriority.FixedLowPriorityZIndex,
            "Remembered INTERAC_RAFT $e6 must reload waiting at source priority $03.");

        _saveData.WriteWramByte(behavior.DimitriStateAddress, 0);
        LoadValidationRoom(1, 0xa9);
        _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter);
        FailIf(
            _entities.Entities<RaftInteractionRoomEntity>().Count != 0,
            "Room 1:a9 spawned subid $00 without wDimitriState bit 6.");
        _saveData.WriteWramByte(
            behavior.DimitriStateAddress, (byte)behavior.DimitriMask);
        LoadValidationRoom(1, 0xa9);
        _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter);
        FailIf(
            _entities.Entities<RaftInteractionRoomEntity>().Count != 1,
            "Room 1:a9 did not spawn subid $00 with wDimitriState bit 6.");
    }

    private void StageRidingRaftForValidation(Vector2 position, int direction)
    {
        CompanionRuntimeState.Begin(_runtimeState, 0x13, position, direction);
        _runtimeState.SetWramByte(0xd104, 1);
        _runtimeState.SetWramByte(0xd106, 0x0c);
        _runtimeState.SetWramByte(0xd120, 0x0c);
        _runtimeState.SetField("wLinkObjectIndex", 0xd1);
    }

    [Godot.IgnoreMember]
    private void ValidateRaftwreckCutscene()
    {
        RaftwreckEvent raftwreck = _roomEvents.Get<RaftwreckEvent>();
        RaftwreckEventRecord record = raftwreck.Database.Record;
        FailIf(
            record is not
            {
                Group: 1, Room: 0xa8, InteractionId: AgesInteractionId.RaftwreckCutscene, SubId: 0,
                RoomFlag: 0x40, InitialY: 0x76, CenterX: 0x50,
                FirstFlashWait: 0x78, SecondFlashWait: 0x78,
                DestinationRoom: 0xaa, DestinationPosition: 0x42,
                WarpTransition2: 3, DestinationTransition: WarpDestinationTransition.Basic
            } || raftwreck.Database.Commands.Count != 44 ||
            raftwreck.Database.Helper(3).Count != 5 ||
            raftwreck.Database.Helper(4).Count != 16 ||
            raftwreck.Database.Helper(5).Count != 3,
            "Room 1:a8 raftwreck controller or ordered helper streams changed.");

        _saveData.SetRoomFlag(1, 0xa8, record.RoomFlag, value: false);
        CompanionRuntimeState.Clear(
            _entities.RuntimeState, SpecialObjectId.Raft);
        CompanionRuntimeState.ForgetRemembered(_entities.RuntimeState);
        StageRidingRaftForValidation(new(0x60, record.InitialY), ObjectDirection.Left);
        LoadValidationRoom(1, 0xa8);
        RaftRoomEntity raft = _entities.Entities<RaftRoomEntity>().Single();
        int mountedAnimation = raft.AnimationIndex;
        FailIf(raftwreck.HasState || !_entities.EntityAdapters<NativeEventScriptNpcRoomEntity>()
            .Any(actor => actor.Npc.Record.Id == record.InteractionId && actor.NativeInitializationPending),
            "Raftwreck must reserve its physical interaction before state-zero dispatch.");
        VisitRaftwreckControllerForValidation();
        FailIf(
            !raft.LinkRiding || !raftwreck.HasState ||
            !_player.CutsceneControlled ||
            raft.PrecisePosition != new Vector2(0x60, record.InitialY),
            "Room 1:a8 state 0 did not disable input and bind the current " +
            "wLinkObjectIndex without moving it.");

        StepRoomEventFrames(1);
        FailIf(
            raftwreck.CenterCounter != 0x20 || raftwreck.Direction != 3 ||
            _player.FacingVector != Vector2I.Left ||
            raftwreck.PrecisePosition != new Vector2(0x60, record.InitialY) ||
            raft.AnimationIndex != mountedAnimation,
            "Raftwreck substate 0 did not choose DIR_LEFT at x=$60, install " +
            "abs(x-$50)*2=$20, and preserve the mounted raft animation.");
        StepRoomEventFrames(31);
        FailIf(
            raftwreck.CenterCounter != 1 ||
            !raftwreck.PrecisePosition.IsEqualApprox(
                new Vector2(0x50 + 0.5f, record.InitialY)),
            "Raftwreck native centering ended before its 32 SPEED_80 updates.");
        StepRoomEventFrames(1);
        FailIf(
            raftwreck.CenterCounter != 0 ||
            raftwreck.PrecisePosition != new Vector2(0x50, record.InitialY) ||
            raft.AnimationIndex != mountedAnimation,
            "Raftwreck native centering omitted its zero-counter movement or " +
            "changed the disabled raft animation.");

        int lightningBefore = _sound.PlayRequestsFor(SoundId.SndLightning);
        int debrisSoundsBefore = _sound.PlayRequestsFor(SoundId.SndKillEnemy);
        int randomCallsBefore = _random.Calls;
        var flashSamples = new Dictionary<int, List<float>>();
        var flashStarts = new List<int>();
        var lightningSounds = new List<int>();
        var lightningPositions = new List<Vector2>();
        int lightningShakes = 0;
        int previousShake = _entities.ScreenShakeCounter;
        int frames = 33;
        while (raftwreck.HasState && frames < 3000)
        {
            int priorLightning =
                _sound.PlayRequestsFor(SoundId.SndLightning);
            StepRoomEventFrames(1);
            frames++;
            if (_sound.PlayRequestsFor(SoundId.SndLightning) >
                priorLightning)
            {
                lightningSounds.Add(frames);
                lightningPositions.Add(raftwreck.PrecisePosition);
            }
            if (raftwreck.FlashPhase is 1 or 3 &&
                raftwreck.FlashFrame == 0)
            {
                flashStarts.Add(frames);
            }
            if (_entities.ScreenShakeCounter == record.LightningShake - 1 &&
                previousShake != record.LightningShake - 1)
            {
                lightningShakes++;
            }
            previousShake = _entities.ScreenShakeCounter;
            if (raftwreck.FlashPhase is 1 or 3 &&
                raftwreck.FlashFrame is >= 1 and <= 12)
            {
                if (!flashSamples.TryGetValue(
                    raftwreck.FlashFrame, out List<float>? samples))
                {
                    samples = [];
                    flashSamples.Add(raftwreck.FlashFrame, samples);
                }
                samples.Add(_scene.WarpFade.Color.A);
            }
        }
        int[] whiteFlashUpdates = [1, 2, 5, 6, 9, 10];
        bool flashMismatch = Enumerable.Range(1, 12).Any(update =>
            !flashSamples.TryGetValue(update, out List<float>? samples) ||
            samples.Count != 2 || samples.Any(alpha =>
                !Mathf.IsEqualApprox(alpha,
                    whiteFlashUpdates.Contains(update) ? 1.0f : 0.0f)));
        // native counter1 is shared by script waits and the later handler.
        // The independent ROM comparison checks these boundaries, including
        // the last strike's single debris before its ten-update warp handoff.
        FailIf(
            frames != 1078 ||
            !_saveData.HasRoomFlag(1, 0xa8, record.RoomFlag) ||
            _runtimeState.ReadWramByte(0xd100) != 1 || raft.Finished || raft.LinkRiding || !raft.Visible ||
            CompanionRuntimeState.ControlsLink(_runtimeState) ||
            _rooms.ActiveGroup != 1 || _rooms.CurrentRoom.Id != 0xa8 ||
            !_transitions.IsTransitioning || flashMismatch ||
            _random.Calls != randomCallsBefore + 31 ||
            _sound.PlayRequestsFor(SoundId.SndLightning) !=
                lightningBefore + 5 ||
            _sound.PlayRequestsFor(SoundId.SndKillEnemy) !=
                debrisSoundsBefore + 5 ||
            !flashStarts.SequenceEqual([323, 396]) ||
            !lightningSounds.SequenceEqual([323, 397, 937, 978, 1069]) ||
            frames - lightningSounds[^1] != 9 ||
            !lightningPositions[^1].IsEqualApprox(new Vector2(85.5f, 66.5f)) ||
            !raftwreck.PrecisePosition.IsEqualApprox(new Vector2(85.5f, 66.5f)) ||
            lightningShakes != 3,
            "Room 1:a8 raftwreck did not complete its two screen flashes, " +
            "three helper lightning parts and five debris before the warp, room " +
            "bit $40, raft retirement, and cutscene-$03 white fade start " +
            $"(frames={frames}, flag=" +
            $"{_saveData.HasRoomFlag(1, 0xa8, record.RoomFlag)}, companion=" +
            $"{CompanionRuntimeState.IsActive(_entities.RuntimeState, SpecialObjectId.Raft)}, " +
            $"room={_rooms.ActiveGroup:x1}:{_rooms.CurrentRoom.Id:x2}, transition=" +
            $"{_transitions.IsTransitioning}, rng=" +
            $"{_random.Calls - randomCallsBefore}, lightning=" +
            $"{_sound.PlayRequestsFor(SoundId.SndLightning) - lightningBefore}, debris=" +
            $"{_sound.PlayRequestsFor(SoundId.SndKillEnemy) - debrisSoundsBefore}, " +
            $"flash-starts={string.Join(',', flashStarts)}, " +
            $"lightning-frames={string.Join(',', lightningSounds)}, " +
            $"lightning-positions={string.Join(';', lightningPositions)}, " +
            $"shakes={lightningShakes}, position={raftwreck.PrecisePosition}).");

        byte[] retainedRaft = Enumerable.Range(0, 0x40).Select(i => _runtimeState.ReadWramByte(0xd100 + i)).ToArray();
        for (int update = 0; update < RoomTransitionController.WarpFadeFrames - 1; update++)
        {
            UpdateRoomWarpTransition(1.0 / 60.0);
            FailIf(_rooms.CurrentRoom.Id != 0xa8,
                "Cutscene $03 loaded room 1:aa before 32 white-fade updates.");
            FailIf(Enumerable.Range(0, 0x40).Any(i => _runtimeState.ReadWramByte(0xd100 + i) != retainedRaft[i]) ||
                !raft.Visible || raft.LinkRiding,
                "Released raft must retain its frozen visible slot throughout the warp fade.");
            float expectedAlpha = Math.Min(
                update + 1,
                RoomTransitionController.WarpFadeMaximumOffset) /
                RoomTransitionController.WarpFadeMaximumOffset;
            FailIf(!Mathf.IsEqualApprox(_scene.WarpFade.Color.A, expectedAlpha),
                "Cutscene $03 did not follow fadeoutToWhite's $01-$1f " +
                $"visible palette offsets on update {update + 1}.");
        }
        UpdateRoomWarpTransition(1.0 / 60.0);
        TokayTheftEvent tokayTheft = _roomEvents.Get<TokayTheftEvent>();
        FailIf(_rooms.ActiveGroup != 1 || _rooms.CurrentRoom.Id != 0xaa ||
            CompanionRuntimeState.IsActive(_runtimeState, SpecialObjectId.Raft) ||
            tokayTheft.HasState || _entities.EntityAdapters<NativeEventScriptNpcRoomEntity>()
                .Count(actor => actor.NativeInitializationPending && actor.Npc.Record is { Id: 0x48, SubId: < 5 }) != 5 ||
            tokayTheft.ScriptCounter != 0,
            "Cutscene $03 did not reserve the five unstarted native Tokay slots on white-fade update32.");
        StepGameplayUpdates(5, Vector2.Zero);
        FailIf(tokayTheft.StolenCount != 0,
            "Room 1:aa Tokay theft must not remove items during the first five destination updates.");
        int transitionFrames = 32;
        while (_transitions.IsTransitioning && transitionFrames++ < 120)
            StepGameplayUpdates(1, Vector2.Zero);
        FailIf(_transitions.IsTransitioning,
            "Room 1:aa destination transition did not complete.");

        LoadValidationRoom(1, 0xa8);
        FailIf(raftwreck.HasState,
            "Room bit $40 did not suppress INTERAC_RAFTWRECK_CUTSCENE on re-entry.");

        GD.Print("Validated room 1:a8 INTERAC_RAFTWRECK_CUTSCENE $9b:$00: " +
            "44 imported commands, centered mounted raft, palette darkening, " +
            "two flash sequences, ordered $64 wind/lightning helpers, shared " +
            "RNG consumption, source sound requests, final-strike preemption, " +
            "exact final wait, room bit $40, " +
            "raft retirement, and hardcoded warp to room 1:aa position $42.");
    }

    [Godot.IgnoreMember]
    private void ValidateTokayTheftCutscene()
    {
        TokayTheftEvent tokay = _roomEvents.Get<TokayTheftEvent>();
        TokayTheftEventRecord record = tokay.Database.Record;
        FailIf(record is not { Group:1, Room:0xaa, InteractionId:0x48, RoomFlag:0x40,
            MainSubId:2, LinkWait:0xf0, StealFirstWait:0x46, StealRepeatWait:0x0a,
            ItemWait:0x5a, FinalWait:0x3c, JumpSpeed:0x64, JumpAngle:6,
            JumpZFixed:-0x1c0, JumpGravityFixed:0x20 },
            "Room$1:$aa Tokay source constants changed.");
        foreach (int treasure in record.StolenItems)
            _inventory.GiveTreasure(treasure, treasure==3?0x10:1);
        _inventory.GiveTreasure(TreasureId.EmberSeeds+4,0x20);
        int theftSounds=_sound.PlayRequestsFor(SoundId.SndUnknown5);
        int jumpSounds=_sound.PlayRequestsFor(SoundId.SndJump);
        int itemSounds=_sound.PlayRequestsFor(SoundId.SndGetItem);
        LoadValidationRoom(1,0xaa);
        _inventory.SetScriptedEquippedItems(0,0); _player.WarpTo(new(40,88));
        _runtimeState.SetWramByte(AgesWramAddress.wWarpsDisabled,1); _runtimeState.SetWramByte(0xcd00,0);
        NpcCharacter[] firstEntryThieves=_npcNodes.Where(npc=>
            npc.Record is {Id:0x48,SubId:<5}).ToArray();
        FailIf(tokay.HasState||firstEntryThieves.Length!=5||
            tokay.ScriptCounter!=0||_player.CutsceneControlled,
            "Tokay entry must reserve five native slots before state-zero dispatch.");
        StepGameplayUpdates(1,Vector2.Zero); // INTERACTION state0, no theft/script decrement.
        FailIf(!tokay.HasState||tokay.ActiveThiefCount!=5||!_player.CutsceneControlled||tokay.StolenCount!=0||tokay.ScriptCounter!=0,
            "Tokay state0 must not execute its installed scripts.");
        StepGameplayUpdates(69,Vector2.Zero);
        FailIf(tokay.StolenCount!=0,"Tokay stole the sword before var38 update70.");
        StepGameplayUpdates(1,Vector2.Zero);
        FailIf(tokay.StolenCount!=1||_inventory.HasTreasure(TreasureId.Sword),
            "Tokay must steal the sword on var38 update70.");
        StepGameplayUpdates(80,Vector2.Zero);
        FailIf(tokay.StolenCount!=9||record.StolenItems.Any(_inventory.HasTreasure)||
            _inventory.HasTreasure(TreasureId.EmberSeeds)||_inventory.HasTreasure(TreasureId.EmberSeeds+4)||
            _sound.PlayRequestsFor(SoundId.SndUnknown5)!=theftSounds+9||
            tokay.LinkFrame!=0||tokay.LinkFrameCounter!=31,
            "Tokay must steal nine ordered treasures at70/10 boundaries; Link's separate SPECIALOBJECT clock begins one update later.");
        StepGameplayUpdates(30,Vector2.Zero);
        FailIf(tokay.LinkFrame!=0||tokay.LinkFrameCounter!=1,
            "Link's washed-up frame must retain its final update.");
        StepGameplayUpdates(1,Vector2.Zero);
        FailIf(tokay.LinkFrame!=1||tokay.LinkFrameCounter!=127,
            "Link must enter the original looping washed-up frame.");
        int updates=182;
        while(tokay.AccessoryCount<5&&updates++<600) StepGameplayUpdates(1,Vector2.Zero);
        FailIf(tokay.AccessoryCount!=5||tokay.ActiveThiefCount!=5||
            tokay.AccessoryTextureSizes is not [{X:8,Y:16},{X:8,Y:16},{X:16,Y:16},{X:16,Y:16},{X:8,Y:16}]||
            _sound.PlayRequestsFor(SoundId.SndGetItem)!=itemSounds+1,
            "Independent Tokay scripts must raise five source accessories, retaining full-width harp/flippers.");
        while(tokay.HasState&&updates++<1000) StepGameplayUpdates(1,Vector2.Zero);
        FailIf(tokay.HasState||updates>=1000||!_saveData.HasRoomFlag(1,0xaa,0x40)||
            tokay.ActiveThiefCount!=0||tokay.AccessoryCount!=0||_player.CutsceneControlled||
            _sound.PlayRequestsFor(SoundId.SndJump)!=jumpSounds+12,
            "Tokay must retain subid$03's final wait, restore control and perform ten thief jumps plus both source Link jump sounds.");
        LoadValidationRoom(0,0x11);
        foreach(NpcCharacter thief in firstEntryThieves)
            if(GodotObject.IsInstanceValid(thief)) thief.Free();
        LoadValidationRoom(1,0xaa);
        NpcCharacter[] reentryThieves=_npcNodes.Where(npc=>npc.Record is {Id:0x48,SubId:<5}).ToArray();
        _entities.UpdateNativeInteractionPass(_player,_entities.FrameCounter,lcdDisabled:true);
        FailIf(tokay.HasState||tokay.ActiveThiefCount!=0||reentryThieves.Length!=5||
            reentryThieves.Any(thief=>thief.Active||thief.Visible),
            "Room flag$40 must suppress fresh Tokay thieves after prior actors are disposed.");
        GD.Print("Validated Tokay theft inventory boundaries, SPECIALOBJECT animation clock, accessories, native exits, control restoration and disposed-actor re-entry.");
    }

    [Godot.IgnoreMember]
    private void ValidateRooms21eAnd21fRafton()
    {
        const int group = 2;
        const int leftRoom = 0x1e;
        const int rightRoom = 0x1f;
        const int essencesAddress = 0xc6bf;
        const int tradeItemAddress = 0xc6c0;
        const int obtainedTreasureBase = 0xc69a;

        RaftonEvent raftonEvent = _roomEvents.Get<RaftonEvent>();
        RaftonEventDatabase database = raftonEvent.Database;
        RaftonEventRecord record = database.Record;
        const string firstRightRoomDialogue =
            "Shove off from\nover there.\nThe raft awaits!\n" +
            "Climb on top and\npress \\col(0x84)\\item(0x00)\\col(0) to\nmove!";
        FailIf(
            database.DialogueText(0x2708) != firstRightRoomDialogue,
            "Rafton TX_2708 did not preserve its source fallthrough into TX_2709.");
        byte originalLeftFlags = _saveData.GetRoomFlags(group, leftRoom);
        byte originalRightFlags = _saveData.GetRoomFlags(group, rightRoom);
        bool originalGaveRope = _saveData.HasGlobalFlag(record.GaveRopeFlag);
        bool originalChangedRooms =
            _saveData.HasGlobalFlag(record.ChangedRoomsFlag);
        var inventorySnapshot = new byte[0x39];
        _saveData.ReadWramBytes(AgesWramAddress.wInventoryB, inventorySnapshot);


        void SetTreasureFlag(int treasure, bool obtained)
        {
            int address = obtainedTreasureBase + (treasure >> 3);
            int mask = 1 << (treasure & 7);
            byte flags = _saveData.ReadWramByte(address);
            _saveData.WriteWramByte(address, obtained
                ? (byte)(flags | mask)
                : (byte)(flags & ~mask));
        }

        void Configure(
            bool d2 = false,
            bool d3 = false,
            bool chevalRope = false,
            bool islandChart = false,
            bool gaveRope = false,
            bool changedRooms = false,
            bool magicOar = false,
            bool traded = false,
            bool suppressLeft = false,
            bool suppressRight = false)
        {
            _saveData.WriteWramBytes(AgesWramAddress.wInventoryB, inventorySnapshot);
            int essences = _saveData.ReadWramByte(essencesAddress) &
                ~(record.D2EssenceMask | record.D3EssenceMask);
            if (d2)
                essences |= record.D2EssenceMask;
            if (d3)
                essences |= record.D3EssenceMask;
            _saveData.WriteWramByte(essencesAddress, (byte)essences);
            SetTreasureFlag(record.ChevalRopeTreasure, chevalRope);
            SetTreasureFlag(record.IslandChartTreasure, islandChart);
            SetTreasureFlag(TreasureId.TradeItem, magicOar);
            _saveData.WriteWramByte(
                tradeItemAddress,
                magicOar ? (byte)record.RequiredTradeItem : (byte)0);
            _saveData.CommitInventoryChange();


            _saveData.SetGlobalFlag(record.GaveRopeFlag, gaveRope);
            _saveData.SetGlobalFlag(record.ChangedRoomsFlag, changedRooms);
            _saveData.SetRoomFlag(
                group, leftRoom, OracleSaveData.RoomFlagItem, value: false);
            _saveData.SetRoomFlag(
                group, rightRoom, OracleSaveData.RoomFlagItem, traded);
            _saveData.SetRoomFlag(
                group, leftRoom, OracleSaveData.RoomFlag80, suppressLeft);
            _saveData.SetRoomFlag(
                group, rightRoom, OracleSaveData.RoomFlag80, suppressRight);
        }

        void ExpectDialogue(int textId, string phase)
        {
            FailIf(
                !_dialogue.IsOpen ||
                _dialogue.CurrentMessage !=
                    DialogueBox.PlainText(database.DialogueText(textId)),
                $"Rafton {phase} did not show TX_{textId:x4}.");
        }

        RaftonCharacter Rafton() =>
            _entities.Entities<RaftonCharacter>().Single();

        void PositionForTalk(int x)
        {
            _player.WarpTo(new Vector2(x, 0x54));
            _player.Face(Vector2I.Up);
        }

        void Talk(int x, int frames, int textId, string phase)
        {
            PositionForTalk(x);
            FailIf(
                !_interactions.TryInteract(_player),
                $"Rafton {phase} was not reachable through the normal A-button path.");
            StepRoomEventFrames(frames);
            ExpectDialogue(textId, phase);
        }

        var trace = new ValidationCutsceneTrace();
        _roomEvents.CommandTraceSink = trace;

        OracleRoomData rightRoomData = _world.LoadRoom(group, rightRoom);
        Configure();
        LoadValidationRoom(group, leftRoom);
        _entities.BeginScreenTransition(
            group, rightRoomData, new Vector2(rightRoomData.Width, 0), _player);
        _entities.DispatchScrollingObjects(_player);
        FailIf(
            _entities.Entities<RaftonCharacter>().Count != 0,
            "Rafton's rejected incoming slot was not deleted on its native scroll state-zero visit.");
        _entities.FinishScreenTransition();

        Configure(changedRooms: true);
        LoadValidationRoom(group, leftRoom);
        _entities.BeginScreenTransition(
            group, rightRoomData, new Vector2(rightRoomData.Width, 0), _player);
        _entities.DispatchScrollingObjects(_player);
        RaftonCharacter visibleIncoming = Rafton();
        FailIf(
            !visibleIncoming.Active || !visibleIncoming.Visible,
            "Rafton did not explicitly retain his flag-enabled visible " +
            "presentation while scrolling into room 2:1f.");
        _entities.FinishScreenTransition();

        Configure();
        LoadValidationRoom(group, leftRoom);
        RaftonCharacter left = Rafton();
        FailIf(
            left.Record is not { Id: AgesInteractionId.Rafton, SubId: 0x00 } ||
            left.Position != new Vector2(0x68, 0x48) ||
            left.Record.SpriteName != "spr_masksalesman_rafton" ||
            left.Record.TileBase != 0x10 || left.Record.Palette != 1 ||
            left.Visible || left.CurrentAnimationTextureSize != Vector2I.Zero ||
            left.AnimationRate != 0.0f || raftonEvent.HasState ||
            raftonEvent.CurrentCommandIndex != -1 ||
            raftonEvent.ButtonSensitive,
            "Room 2:1e did not preserve INTERAC_RAFTON's placement, visual, " +
            "zero-update initialization, or pre-D2 behaviour " +
            $"(record={left.Record.Id:x2}:{left.Record.SubId:x2}, " +
            $"position={left.Position}, tile={left.Record.TileBase}, " +
            $"palette={left.Record.Palette}, size={left.CurrentAnimationTextureSize}, " +
            $"rate={left.AnimationRate}, state={raftonEvent.HasState}, " +
            $"behaviour={raftonEvent.Behaviour}, command={raftonEvent.CurrentCommandIndex}, " +
            $"button={raftonEvent.ButtonSensitive}).");
        PositionForTalk(0x68);
        FailIf(
            _entities.FindTalkTarget(_player) is not null,
            "Rafton became A-sensitive before initcollisions ran.");
        StepRoomEventFrames(1);
        FailIf(!left.Visible || left.CurrentAnimationTextureSize != new Vector2I(32, 32) ||
            !raftonEvent.HasState || raftonEvent.CurrentCommandIndex != 0 || raftonEvent.ButtonSensitive,
            "Rafton must initialize source graphics and its script pointer without executing state one.");
        StepRoomEventFrames(1);
        FailIf(raftonEvent.LoadedTextId != 0 || !raftonEvent.ButtonSensitive,
            "Rafton state zero and native jump-table yield must precede the loaded-text loop.");
        StepRoomEventFrames(1);
        FailIf(
            !raftonEvent.ButtonSensitive ||
            raftonEvent.CurrentCommandIndex != 3 ||
            raftonEvent.LoadedTextId != 0x2700 ||
            _entities.FindTalkTarget(_player) != left,
            "Pre-D2 Rafton did not dispatch var38=0 to his loaded-text loop.");
        Talk(0x68, 1, 0x2700, "pre-D2 greeting");
        _dialogue.Close();
        StepRoomEventFrames(2);
        FailIf(
            raftonEvent.CurrentCommandIndex != 3 ||
            raftonEvent.BlocksGameplay || _player.CutsceneControlled,
            "Pre-D2 Rafton did not restore input and return to checkabutton " +
            $"(command={raftonEvent.CurrentCommandIndex}, blocks=" +
            $"{raftonEvent.BlocksGameplay}, controlled={_player.CutsceneControlled}).");

        LoadValidationRoom(group, rightRoom);
        FailIf(
            _entities.Entities<RaftonCharacter>().Count != 1 ||
            _entities.Entities<RaftonCharacter>().Any(actor => actor.Active) ||
            raftonEvent.HasState,
            "Unset changed-rooms flag $26 did not suppress Rafton in room 2:1f.");

        Configure(d2: true);
        LoadValidationRoom(group, leftRoom);
        StepRoomEventFrames(3);
        FailIf(
            raftonEvent.Behaviour != 1 || raftonEvent.CurrentCommandIndex != 9,
            "D2 essence bit 1 did not select Rafton behaviour 1.");
        Talk(0x68, 4, 0x2700, "post-D2 introduction");
        _dialogue.Close();
        StepRoomEventFrames(20);
        FailIf(
            _dialogue.IsOpen || raftonEvent.Counter != 1,
            "Rafton's wait 20 ended before its exact counter boundary.");
        StepRoomEventFrames(1);
        ExpectDialogue(0x2701, "post-D2 repeat setup");
        _dialogue.Close();
        StepRoomEventFrames(1);
        Talk(0x68, 1, 0x2701, "post-D2 repeat");
        _dialogue.Close();
        StepRoomEventFrames(1);

        Configure(chevalRope: true);
        LoadValidationRoom(group, leftRoom);
        StepRoomEventFrames(3);
        FailIf(
            raftonEvent.Behaviour != 2 || raftonEvent.CurrentCommandIndex != 15,
            "Cheval Rope did not select Rafton behaviour 2.");
        PositionForTalk(0x68);
        FailIf(!_interactions.TryInteract(_player),
            "Cheval Rope Rafton was not talkable.");
        StepRoomEventFrames(4);
        FailIf(
            raftonEvent.CurrentCommandIndex != 17 || raftonEvent.Counter != 20,
            "Rafton's face-and-freeze subscript did not install wait 20.");
        int clinks = _sound.PlayRequestsFor(SoundId.SndClink);
        StepRoomEventFrames(19);
        FailIf(
            raftonEvent.Counter != 1 ||
            _entities.Entities<NpcCharacter>().Any(npc =>
                npc.Record.Id == record.EffectId && npc.Active),
            "Rafton's exclamation appeared before wait 20 completed.");
        StepRoomEventFrames(1);
        NpcCharacter exclamation = _entities.Entities<NpcCharacter>().Single(npc =>
            npc.Record.Id == record.EffectId && npc.Active);
        FailIf(
            exclamation.Position != new Vector2(0x68, 0x3b) ||
            exclamation.Record.SpriteName !=
                "spr_zz_bubble_exclamation_heart_kid" ||
            _sound.PlayRequestsFor(SoundId.SndClink) != clinks + 1 ||
            raftonEvent.CurrentCommandIndex != 19 || raftonEvent.Counter != 30,
            "Rafton did not create INTERAC_EXCLAMATION_MARK at -13/0, play " +
            "SND_CLINK, and install wait 30 on the source boundary.");
        StepRoomEventFrames(29);
        FailIf(!exclamation.Active || raftonEvent.Counter != 1,
            "Rafton's exclamation or enclosing wait expired early.");
        StepRoomEventFrames(1);
        ExpectDialogue(0x2702, "rope recognition");
        FailIf(!exclamation.Active,
            "Rafton's 60-update exclamation expired after only the first wait 30.");
        _dialogue.Close();
        StepRoomEventFrames(31);
        ExpectDialogue(0x2703, "rope request");
        FailIf(!_dialogue.ChoiceActive || _entities.Entities<NpcCharacter>().Any(npc => npc.Record.Id == record.EffectId && npc.Active),
            "TX_2703 did not expose Rafton's OK/Sorry options.");
        _dialogue.SubmitChoiceForValidation(1);
        StepRoomEventFrames(20);
        FailIf(_dialogue.IsOpen || raftonEvent.Counter != 1,
            "Declined rope wait 20 ended early.");
        StepRoomEventFrames(1);
        ExpectDialogue(0x2704, "declined rope response");
        FailIf(
            !_inventory.HasTreasure(record.ChevalRopeTreasure) ||
            _saveData.HasGlobalFlag(record.GaveRopeFlag),
            "Declining Rafton's request changed rope or global flag $15.");
        _dialogue.Close();
        StepRoomEventFrames(1);
        Talk(0x68, 4, 0x2703, "repeated rope request");
        _dialogue.SubmitChoiceForValidation(0);
        StepRoomEventFrames(1);
        FailIf(
            _inventory.HasTreasure(record.ChevalRopeTreasure) ||
            _saveData.HasGlobalFlag(record.GaveRopeFlag) ||
            raftonEvent.Counter != 20,
            "loseTreasure did not clear Cheval Rope before the following wait 20.");
        StepRoomEventFrames(20);
        ExpectDialogue(0x2705, "accepted rope response");
        FailIf(
            _dialogue.CurrentMessage.Contains("\\n", StringComparison.Ordinal) ||
            !_dialogue.CurrentMessage.Contains(
                "invitation to\ndisaster.\nI'll have the",
                StringComparison.Ordinal),
            "Rafton TX_2705 did not fall through into TX_2706 in the same " +
            "accepted-rope textbox.");
        _dialogue.Close();
        StepRoomEventFrames(20);
        FailIf(_saveData.HasGlobalFlag(record.GaveRopeFlag),
            "Rafton set global flag $15 before the final wait 20 boundary.");
        StepRoomEventFrames(1);
        FailIf(
            !_saveData.HasGlobalFlag(record.GaveRopeFlag) ||
            raftonEvent.BlocksGameplay || _player.CutsceneControlled ||
            raftonEvent.LoadedTextId != 0x2706 ||
            raftonEvent.CurrentCommandIndex != 3,
            "Accepted rope path did not set flag $15, restore input, and enter " +
            "behaviour-3 TX_2706 loop.");
        Talk(0x68, 1, 0x2706, "post-rope repeat greeting");
        _dialogue.Close();
        StepRoomEventFrames(1);

        Configure(islandChart: true);
        LoadValidationRoom(group, leftRoom);
        StepRoomEventFrames(3);
        left = Rafton();
        FailIf(
            raftonEvent.Behaviour != 4 ||
            raftonEvent.CurrentCommandIndex != 40 ||
            raftonEvent.Counter != 100 ||
            !raftonEvent.BlocksGameplay || _runtimeState.ReadField("wDisabledObjects") != 0x81 ||
            _runtimeState.ReadField("wMenuDisabled") != 0x80,
            "Island Chart did not select Rafton's forced behaviour-4 wait 100.");
        StepRoomEventFrames(99);
        FailIf(
            raftonEvent.Counter != 1 || _dialogue.IsOpen ||
            _saveData.HasGlobalFlag(record.ChangedRoomsFlag),
            "Rafton's forced wait 100 ended before its exact boundary.");
        StepRoomEventFrames(1);
        FailIf(
            raftonEvent.CurrentCommandIndex != 42 ||
            left.CurrentAnimationCounter != record.FreezeCounter - 1,
            "Rafton's wait 100 did not write Interaction.animCounter=$7f.");
        StepRoomEventFrames(1);
        ExpectDialogue(0x2707, "completed raft announcement");
        _dialogue.Close();
        StepRoomEventFrames(31);
        FailIf(
            raftonEvent.CurrentCommandIndex != 45 || raftonEvent.Counter != 0,
            "Rafton's wait 30 did not yield after setspeed SPEED_100.");
        StepRoomEventFrames(1);
        FailIf(
            raftonEvent.CurrentCommandIndex != 45 ||
            raftonEvent.Counter != record.MoveCounter ||
            left.Position != new Vector2(0x68, 0x48),
            "Rafton did not install SPEED_100 moveright $40 without moving on setup.");
        StepRoomEventFrames(1);
        FailIf(
            left.Position != new Vector2(0x69, 0x48) ||
            raftonEvent.Counter != 0x3f ||
            left.FacingVector != Vector2I.Right ||
            left.Record.RightAnimation != record.Animation1 ||
            left.Record.RightAnimation == left.Record.DownAnimation,
            "Rafton's first SPEED_100 update did not move one pixel and select " +
            "the imported right-facing animation $01.");
        StepRoomEventFrames(62);
        FailIf(
            left.Position != new Vector2(0xa7, 0x48) ||
            raftonEvent.Counter != 1 ||
            _saveData.HasGlobalFlag(record.ChangedRoomsFlag),
            "moveright $40 did not preserve 63 nonzero movement updates.");
        StepRoomEventFrames(1);
        FailIf(
            left.Position != new Vector2(0xa7, 0x48) ||
            raftonEvent.CurrentCommandIndex != 46 ||
            _saveData.HasGlobalFlag(record.ChangedRoomsFlag),
            "moveright $40 moved on its zero update or set flag $26 early.");
        StepRoomEventFrames(1);
        FailIf(
            !_saveData.HasGlobalFlag(record.ChangedRoomsFlag) ||
            raftonEvent.HasState || _entities.Entities<RaftonCharacter>().Any(actor => actor.Active) ||
            raftonEvent.BlocksGameplay || _player.CutsceneControlled,
            "Rafton's departure did not set flag $26, restore input, end script, " +
            "and delete $69:$00 on the following update.");

        LoadValidationRoom(group, leftRoom);
        FailIf(
            _entities.Entities<RaftonCharacter>().Count != 1 ||
            _entities.Entities<RaftonCharacter>().Any(actor => actor.Active) ||
            raftonEvent.HasState,
            "Changed-rooms flag $26 did not suppress Rafton in room 2:1e " +
            $"(actors={_entities.Entities<RaftonCharacter>().Count}, " +
            $"state={raftonEvent.HasState}).");
        LoadValidationRoom(group, rightRoom);
        RaftonCharacter right = Rafton();
        FailIf(
            right.Record is not { Id: AgesInteractionId.Rafton, SubId: 0x01 } ||
            right.Position != new Vector2(0x28, 0x48),
            "Changed-rooms flag $26 did not reveal Rafton at 2:1f $48/$28.");

        Configure(changedRooms: true);
        LoadValidationRoom(group, rightRoom);
        StepRoomEventFrames(2);
        FailIf(
            raftonEvent.CurrentCommandIndex != 3 ||
            raftonEvent.LoadedTextId != 0,
            "Missing D3 did not take jumpifmemoryset's yield-on-miss boundary.");
        StepRoomEventFrames(1);
        FailIf(
            raftonEvent.CurrentCommandIndex != 4 ||
            raftonEvent.LoadedTextId != 0x2708,
            "Pre-D3 Rafton did not load TX_2708 before checkabutton.");
        Talk(0x28, 1, 0x2708, "pre-D3 greeting");
        _dialogue.Close();
        StepRoomEventFrames(10);
        FailIf(_dialogue.IsOpen || raftonEvent.Counter != 1,
            "Pre-D3 Rafton wait 10 ended early.");
        StepRoomEventFrames(1);
        FailIf(raftonEvent.CurrentCommandIndex != 9,
            "Pre-D3 Rafton wait 10 did not yield after setanimation DIR_DOWN.");
        StepRoomEventFrames(1);
        FailIf(
            raftonEvent.CurrentCommandIndex != 4 ||
            raftonEvent.LoadedTextId != 0x270a,
            "Pre-D3 Rafton did not switch repeats to TX_270a.");
        Talk(0x28, 1, 0x270a, "pre-D3 repeat");
        _dialogue.Close();
        StepRoomEventFrames(11);

        Configure(d3: true, changedRooms: true);
        LoadValidationRoom(group, rightRoom);
        StepRoomEventFrames(2);
        FailIf(
            raftonEvent.CurrentCommandIndex != 11,
            "D3 essence bit 2 did not select Rafton's trade loop.");
        Talk(0x28, 1, 0x2710, "missing-oar dialogue");
        _dialogue.Close();
        StepRoomEventFrames(30);
        FailIf(raftonEvent.Counter != 1 || raftonEvent.BlocksGameplay == false,
            "Missing-oar wait 30 ended early or released input prematurely.");
        StepRoomEventFrames(2); // $c8 yields before enableinput.
        FailIf(
            raftonEvent.CurrentCommandIndex != 11 ||
            raftonEvent.BlocksGameplay || _player.CutsceneControlled,
            "Missing Magic Oar did not restore input after wait 30.");

        Configure(d3: true, changedRooms: true, magicOar: true);
        LoadValidationRoom(group, rightRoom);
        StepRoomEventFrames(2);
        Talk(0x28, 1, 0x2710, "Magic Oar introduction");
        _dialogue.Close();
        StepRoomEventFrames(32);
        ExpectDialogue(0x2711, "Magic Oar prompt");
        FailIf(!_dialogue.ChoiceActive,
            "TX_2711 did not expose Rafton's Yes/No trade options.");
        _dialogue.SubmitChoiceForValidation(1);
        StepRoomEventFrames(31);
        ExpectDialogue(0x2713, "declined Magic Oar trade");
        FailIf(
            _inventory.TradeItem != record.RequiredTradeItem ||
            _saveData.HasRoomFlag(group, rightRoom, (byte)record.RoomFlag),
            "Declining the Magic Oar trade changed inventory or room bit $20.");
        _dialogue.Close();
        StepRoomEventFrames(1);

        Talk(0x28, 1, 0x2710, "repeated Magic Oar introduction");
        _dialogue.Close();
        StepRoomEventFrames(32);
        ExpectDialogue(0x2711, "repeated Magic Oar prompt");
        _dialogue.SubmitChoiceForValidation(0);
        StepRoomEventFrames(31);
        ExpectDialogue(0x2712, "accepted Magic Oar trade");
        _dialogue.Close();
        StepRoomEventFrames(31);
        GroundTreasurePickup reward =
            _entities.Entities<GroundTreasurePickup>().Single();
        TreasureObjectRecord rewardObject =
            _treasures.GetObject(record.RewardObject);
        AdvanceRewardToHeldForValidation(reward, _entities);
        InitializeGetItemStateForValidation();
        FailIf(
            reward.Record.TreasureObject != record.RewardObject ||
            reward.Record.GrabMode != 2 || !reward.Held ||
            !_player.IsHoldingItemTwoHands ||
            _inventory.TradeItem != record.RewardParameter ||
            !_saveData.HasRoomFlag(group, rightRoom, (byte)record.RoomFlag) ||
            !_dialogue.IsOpen ||
            _dialogue.CurrentMessage != DialogueBox.PlainText(rewardObject.Message),
            "Rafton's giveitem did not exchange Magic Oar for a two-hand Sea " +
            "Ukulele and set room bit $20.");
        _dialogue.Close();
        _player.AdvanceApplicationUpdate();
        _interactions.Update(1.0 / 60.0, _player);
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        StepRoomEventFrames(3);
        FailIf(
            _player.IsHoldingItemTwoHands ||
            _entities.Entities<GroundTreasurePickup>().Count != 0 ||
            raftonEvent.CurrentCommandIndex != 11 ||
            raftonEvent.BlocksGameplay || _player.CutsceneControlled,
            "Sea Ukulele cleanup did not restore Rafton's trade loop and input.");

        LoadValidationRoom(group, rightRoom);
        StepRoomEventFrames(2);
        Talk(0x28, 1, 0x2714, "completed-trade greeting");
        _dialogue.Close();
        StepRoomEventFrames(1);
        ValidateInteractiveInfiniteScriptCancellation(
            raftonEvent,
            Rafton(),
            "Rafton");

        Configure(changedRooms: true, suppressRight: true);
        LoadValidationRoom(group, rightRoom);
        FailIf(
            _entities.Entities<RaftonCharacter>().Count != 1 ||
            _entities.Entities<RaftonCharacter>().Any(actor => actor.Active) ||
            raftonEvent.HasState,
            "Room flag $80 did not suppress INTERAC_RAFTON $69:$01.");

        CutsceneCommandTraceEntry[] commandStarts = trace.Entries.Where(entry =>
            entry.Phase == CutsceneCommandTracePhase.Started &&
            entry.Source.Script is
                "rafton_subid00Script" or "rafton_subid01Script").ToArray();
        string[] requiredOpcodes =
        [
            "jumptablememoryyield", "writememory", "showloadedtext", "callscript",
            "writeobjectbyte", "move", "setglobalflag",
            "jumpifmemoryeqyieldonmiss", "jumpiftradeitemeq",
            "jumpiftextoptioneq", "giveitem"
        ];
        FailIf(
            commandStarts.Any(entry => entry.Source.SourceLine <= 0) ||
            requiredOpcodes.Any(opcode =>
                !commandStarts.Any(entry => entry.Source.Opcode == opcode)),
            "Rafton's typed trace lost source lines or a required opcode.");

        _saveData.WriteWramBytes(AgesWramAddress.wInventoryB, inventorySnapshot);
        _saveData.CommitInventoryChange();

        _saveData.SetGlobalFlag(record.GaveRopeFlag, originalGaveRope);
        _saveData.SetGlobalFlag(record.ChangedRoomsFlag, originalChangedRooms);
        foreach (byte flag in new byte[] { 1, 2, 4, 8, 0x10, 0x20, 0x40, 0x80 })
        {
            _saveData.SetRoomFlag(
                group, leftRoom, flag, (originalLeftFlags & flag) != 0);
            _saveData.SetRoomFlag(
                group, rightRoom, flag, (originalRightFlags & flag) != 0);
        }
        _roomEvents.CommandTraceSink = null;

        GD.Print("Validated rooms 2:1e/2:1f Rafton $69:$00/$01: five imported " +
            "left-room behaviours, TX_2700-$2714 loaded/choice dialogue, exact " +
            "10/20/30/100 waits, 60-update exclamation/SND_CLINK, Cheval Rope " +
            "loss and flags $15/$26, SPEED_100 moveright $40, D3 Magic Oar " +
            "No/Yes trade, two-hand Sea Ukulele, room bits $20/$80, visibility, " +
            "typed traces, and cancellation.");
    }
}

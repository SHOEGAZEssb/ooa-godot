
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidatePostD3RemoteMakuCutscene()
    {
        const int group = 0;
        const int room = 0xba;
        PostD3RemoteMakuEvent postD3 = _roomEvents.Get<PostD3RemoteMakuEvent>();
        RemoteMakuThirdEssenceEvent remote =
            _roomEvents.Get<RemoteMakuThirdEssenceEvent>();
        PostD3RemoteMakuRecord record = postD3.Database.Record;
        RemoteMakuEventRecord remoteRecord = remote.Database.Record;
        var remoteText = (CutsceneShowTextVariantsCommand)
            remote.Database.Commands[10];
        byte originalEssences = _saveData.ReadWramByte(AgesWramAddress.wEssencesObtained);
        bool originalRoomFlag = _saveData.HasRoomFlag(
            group, room, (byte)record.RoomFlag);
        bool originalPastFlag = _saveData.HasRoomFlag(
            record.PastFlagGroup,
            record.PastFlagRoom,
            (byte)record.PastRoomFlag);
        bool originalFluteFlag = _saveData.HasGlobalFlag(
            record.StandardGlobalFlag);
        bool originalLinked = _saveData.IsLinkedGame;
        int originalMakuState = _saveData.MakuTreeState;
        int originalMapText = _saveData.MakuMapTextPresent;

        void StepRoomEventFrames(int frames)
        {
            for (int frame = 0; frame < frames; frame++)
            {
                // Drive the normal foreground dispatcher, including graphics
                // continuations, cutscene requests, and the shared Link pass.
                StepGameplayUpdates(1, Vector2.Zero);
                FailIf(_transitions.IsTransitioning,
                    "Post-D3 cutscene started an unintended room transition " +
                    $"in room {_rooms.ActiveGroup:x}:{_rooms.CurrentRoom.Id:x2}.");
            }
        }

        void VisitPlacedController()
        {
            var actor = _entities.EntityAdapters<NativeEventScriptNpcRoomEntity>()
                .Single(candidate => candidate.Npc.Record is { Id: 0x6b, SubId: 6 });
            FailIf(postD3.HasState || !actor.NativeInitializationPending,
                "$6b:$06 must reserve a physical slot before state-zero admission.");
            _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
        }

        void SetEssences(int value)
        {
            if (_saveData.WriteWramByte(AgesWramAddress.wEssencesObtained, (byte)value))
                _saveData.CommitInventoryChange();
        }

        void SetCompletionFlag(bool value) => _saveData.SetRoomFlag(
            group, room, (byte)record.RoomFlag, value);

        void StepToRemoteDialogue()
        {
            for (int frame = 0; frame < 900 && !_dialogue.IsOpen; frame++)
                StepRoomEventFrames(1);
            FailIf(
                !_dialogue.IsOpen,
                "Room 0:ba third-Essence remote Maku dialogue did not open " +
                "after its imported present-confetti waits.");
        }

        void FinishRemote(int initialMakuState, int mapText)
        {
            _dialogue.Close();
            for (int frame = 0; frame < 100 && remote.HasState; frame++)
                StepRoomEventFrames(1);
            _player.AdvanceApplicationUpdate(); // Link consumes the remote script's native release.
            FailIf(
                postD3.HasState || remote.HasState || _roomEvents.Active ||
                _player.CutsceneControlled ||
                !_saveData.HasRoomFlag(
                    group, room, (byte)record.RoomFlag) ||
                _saveData.MakuTreeState != initialMakuState + 1 ||
                _saveData.MakuMapTextPresent != mapText ||
                _sound.ActiveMusic != _sound.Data.RoomMusic(group, room),
                "Room 0:ba remote Maku completion did not set room flag $40, " +
                "increment Maku state, update the present map byte, and " +
                "restore room music/input.");
        }

        void RunPreludeToRemote()
        {
            for (int frame = 0; frame < 700 + BlackTowerExplanationScroll.CountForStage(1) * BlackTowerExplanationScroll.DelayUpdates + BlackTowerExplanationScroll.HoldUpdates && (postD3.HasState || !remote.HasState); frame++)
            {
                if (_dialogue.IsOpen)
                    _dialogue.Close();
                StepRoomEventFrames(1);
            }
            FailIf(
                postD3.HasState || remote.Stage != RemoteMakuEventStage.Running,
                "Room 0:ba post-D3 route did not hand off to dynamic " +
                "$8a:$00/v$04.");
        }

        try
        {
            if (_dialogue.IsOpen)
                _dialogue.Close();
            SetCompletionFlag(false);
            SetEssences(originalEssences & ~record.EssenceMask);
            LoadValidationRoom(group, room);
            VisitPlacedController();
            FailIf(
                postD3.HasState || remote.HasState || _roomEvents.Active,
                "Room 0:ba interaction $6b:$06 ignored Essence bit $04.");

            SetEssences(originalEssences | record.EssenceMask);
            SetCompletionFlag(true);
            LoadValidationRoom(group, room);
            VisitPlacedController();
            FailIf(
                postD3.HasState || remote.HasState || _roomEvents.Active,
                "Room 0:ba post-D3 route replayed with room flag $40 set.");

            SetCompletionFlag(false);
            _saveData.SetLinkedGame(false);
            _saveData.SetGlobalFlag(record.StandardGlobalFlag, value: false);
            _saveData.SetRoomFlag(
                record.PastFlagGroup,
                record.PastFlagRoom,
                (byte)record.PastRoomFlag,
                value: false);
            _saveData.SetMakuTreeState(5);
            _saveData.SetMakuMapTextPresent(0);
            _sound.ClearPlayRequestAudit();
            LoadValidationRoom(group, room);
            VisitPlacedController();
            FailIf(
                postD3.Stage != PostD3RemoteMakuStage.InitialWait ||
                postD3.Counter != record.InitialWait ||
                _runtimeState.ReadField("wDisabledObjects") != 1 ||
                _runtimeState.ReadField("wMenuDisabled") != 1 || remote.HasState,
                "Room 0:ba did not initialize its exact 90-update locked wait.");

            StepRoomEventFrames(record.InitialWait - 1);
            FailIf(
                postD3.Stage != PostD3RemoteMakuStage.InitialWait ||
                postD3.Counter != 1 ||
                _sound.PlayRequestsFor(SoundId.SndLightning) != 0,
                "Room 0:ba lightning began before the 90th update.");
            StepRoomEventFrames(1);
            FailIf(
                postD3.Stage != PostD3RemoteMakuStage.InitialFlash ||
                postD3.InitialFlashCounter != 1 ||
                _sound.PlayRequestsFor(SoundId.SndLightning) != 1,
                "Room 0:ba did not arm flashScreen b=$01 and play lightning " +
                "on the 90th update.");
            StepRoomEventFrames(record.FlashFrames);
            FailIf(
                postD3.Stage != PostD3RemoteMakuStage.PreludeFadeOut ||
                !_transitions.NativePaletteFadeActive,
                "Room 0:ba initial lightning flash did not arm fadeoutToWhite.");
            // The first palette visit occurs on the update that arms the
            // fade, and the original source loads on the next ready visit.
            StepRoomEventFrames(record.FadeFrames - 1);
            FailIf(
                postD3.Stage != PostD3RemoteMakuStage.PreludeFadeOut ||
                _transitions.NativePaletteFadeActive || _warpFade.Color.A != 1.0f,
                "Room 0:ba did not complete the native 32-update palette fade.");
            StepRoomEventFrames(1);
            FailIf(
                postD3.Stage != PostD3RemoteMakuStage.PalaceFadeIn ||
                _rooms.ActiveGroup != record.PalaceGroup ||
                _rooms.CurrentRoom.Id != record.PalaceRoom ||
                postD3.Ambi is not { Record.Id: 0x4d, Record.SubId: 0x08 } ||
                postD3.Ambi.Position != new Vector2(0x48, 0x28) ||
                postD3.Nayru is not { Record.Id: 0x36, Record.SubId: 0x0e } ||
                postD3.Nayru.Position != new Vector2(0x58, 0x28) ||
                _player.NativeObjectSlotAllocated || _player.Position != new Vector2(6, 6) ||
                _player.Visible ||
                _sound.ActiveMusic != SoundId.MusDisaster,
                "The cutscene-only room 1:16 load did not create Ambi " +
                "$4d:$08 and possessed Nayru $36:$0e in source order.");
            FailIf(_entities.InteractionSlot(postD3.Ambi!) != 2 || _entities.InteractionSlot(postD3.Nayru!) != 3 ||
                _runtimeState.ReadWramByte(0xd244) != 0 || _runtimeState.ReadWramByte(0xd344) != 1 ||
                _runtimeState.ReadWramByte(0xd340) != 1 || _runtimeState.ReadWramByte(0xd000) != 0 ||
                postD3.Nayru!.CurrentAnimationCounter != 16,
                "Native load leaves Ambi state zero in the just-visited slot, initializes Nayru in the later slot, and clears Link.");
            StepRoomEventFrames(1);
            FailIf(_runtimeState.ReadWramByte(0xd244) != 1 || postD3.Nayru!.CurrentAnimationCounter != 15,
                $"The next native pass initializes Ambi and advances Nayru once: Ambi state {_runtimeState.ReadWramByte(0xd244)}, Nayru animation {postD3.Nayru!.CurrentAnimationCounter}.");
            // The component pass has no LCD waits; the palette thread is
            // nevertheless the same mode/offset gate as the live replay.
            for (int visit = 0; visit < 34 && _transitions.NativePaletteFadeActive; visit++)
                StepRoomEventFrames(1);
            FailIf(_transitions.NativePaletteFadeActive || _runtimeState.ReadWramByte(0xd246) != 0,
                "Ambi must not arm his wait while the native palette thread is active.");
            StepRoomEventFrames(1); // checkpalettefadedone yields on success.
            FailIf(_runtimeState.ReadWramByte(0xd246) != 0, "Palette gate must yield before WAIT.");
            StepRoomEventFrames(1);
            FailIf(_runtimeState.ReadWramByte(0xd246) != record.PalaceWait,
                "The imported WAIT must own Ambi's physical counter1.");
            StepRoomEventFrames(record.PalaceWait - 1);
            FailIf(_runtimeState.ReadWramByte(0xd246) != 1 || _dialogue.IsOpen,
                "Ambi must wait all native updates before showing TX_1316.");
            StepRoomEventFrames(1);
            FailIf(
                postD3.Stage != PostD3RemoteMakuStage.PalaceDialogue ||
                _dialogue.Position.Y != 96 ||
                !_dialogue.IsOpen ||
                _dialogue.CurrentMessage != DialogueBox.PlainText(
                    record.PalaceText),
                "Post-D3 Ambi did not show TX_1316 after fade completion and " +
                "the imported 60-update wait.");
            _dialogue.Close();
            StepRoomEventFrames(1);
            FailIf(_runtimeState.ReadWramByte(0xd246) != record.PalacePostWait,
                "After TX_1316 the native actor must arm its second WAIT.");
            StepRoomEventFrames(record.PalacePostWait);
            FailIf(!_transitions.NativePaletteFadeActive || postD3.Stage != PostD3RemoteMakuStage.PalaceFadeOut,
                "Ambi's imported asm15 must start the native fadeoutToWhite thread.");
            for (int visit = 0; visit < 33 && _transitions.NativePaletteFadeActive; visit++)
                StepRoomEventFrames(1);
            FailIf(_transitions.NativePaletteFadeActive, "Ambi's second palette gate never opened.");
            StepRoomEventFrames(2); // palette gate, then scriptend.
            FailIf(
                postD3.Stage != PostD3RemoteMakuStage.LoadTower || _runtimeState.ReadWramByte(0xd240) != 0,
                "Ambi's post-TX_1316 wait/fade did not reach the tower scene.");
            StepRoomEventFrames(1);
            using Image? towerMap = postD3.TowerScreen?.Background.GetImage();
            using Image? towerBackground = towerMap?.GetRegion(new Rect2I(0, record.ScreenOffsetY, 256, 144));
            FailIf(
                postD3.Stage != PostD3RemoteMakuStage.TowerFadeIn ||
                towerBackground is null ||
                OracleGraphicsCache.PixelHash(towerBackground) !=
                    0xd73336f411bc2213UL ||
                _hud.Visible ||
                _warpFade.ZIndex <= _hud.ZIndex,
                "Black Tower stage 1 did not use its distinct stage-2/middle " +
                "layout, two OAM lists, hidden HUD, and full-screen white fade.");
            // The global handler checks the completed palette thread before
            // decrementing its native counter on that same visit.
            for (int visit = 0; visit < 34 && _transitions.NativePaletteFadeActive; visit++)
                StepRoomEventFrames(1);
            FailIf(_transitions.NativePaletteFadeActive || postD3.Counter != record.ExplanationWait,
                $"Tower fade must finish before the native wait: state={postD3.Stage}, counter={postD3.Counter}.");
            StepRoomEventFrames(record.ExplanationWait - 1);
            FailIf(postD3.Counter != 1 || _dialogue.IsOpen,
                $"Tower intro wait drifted before dialogue: state={postD3.Stage}, counter={postD3.Counter}.");
            StepRoomEventFrames(1);
            FailIf(
                postD3.Stage != PostD3RemoteMakuStage.TowerDialogue ||
                _player.NativeObjectSlotAllocated || _player.Visible ||
                _dialogue.Position.Y != 80 ||
                !_dialogue.IsOpen ||
                _dialogue.CurrentMessage != DialogueBox.PlainText(
                    record.ExplanationText) ||
                _dialogue.TextboxFlagsForValidation !=
                    record.ExplanationTextboxFlags,
                 $"Black Tower stage 1 did not show no-colors TX_1317: state={postD3.Stage}, counter={postD3.Counter}, textOpen={_dialogue.IsOpen}, position={_dialogue.Position}, flags={_dialogue.TextboxFlagsForValidation}, allocated={_player.NativeObjectSlotAllocated}.");
            _dialogue.Close();
            StepRoomEventFrames(1);
            StepRoomEventFrames(record.ExplanationPostWait);
            FailIf(postD3.Stage != PostD3RemoteMakuStage.TowerScrolling || postD3.Counter != 0x61 || postD3.TowerScrollY != 0x70,
                "Native tower state3 must arm the stage-one scroll table.");
            StepRoomEventFrames((BlackTowerExplanationScroll.CountForStage(1) - 1) * BlackTowerExplanationScroll.DelayUpdates);
            FailIf(postD3.Stage != PostD3RemoteMakuStage.TowerScrolling || postD3.Counter != 1 || postD3.TowerScrollY != 0x10,
                "The 96 real SCY steps must reach $10 before the last countdown.");
            StepRoomEventFrames(BlackTowerExplanationScroll.DelayUpdates);
            FailIf(postD3.Stage != PostD3RemoteMakuStage.TowerHold || postD3.Counter != BlackTowerExplanationScroll.HoldUpdates - 1,
                "Native scroll terminal visit falls through into the 120-update hold.");
            StepRoomEventFrames(BlackTowerExplanationScroll.HoldUpdates - 1);
            FailIf(postD3.Stage != PostD3RemoteMakuStage.TowerFadeOut || !_transitions.NativePaletteFadeActive,
                "Tower hold must arm the real fadeoutToWhite thread.");
            StepRoomEventFrames(record.FadeFrames - 1);
            StepRoomEventFrames(1);
            FailIf(
                postD3.Stage != PostD3RemoteMakuStage.ReturnFadeIn ||
                _rooms.ActiveGroup != group || _rooms.CurrentRoom.Id != room ||
                _player.Position != new Vector2(record.ReturnX, record.ReturnY) ||
                _player.FacingVector != Vector2I.Down || !_player.Visible ||
                !_hud.Visible || !remote.HasState ||
                remote.CommandInstruction != 3 || remote.CommandCounter != 0 ||
                _runtimeState.ReadWramByte(0xd241) != AgesInteractionId.RemoteMakuCutscene ||
                !_saveData.HasRoomFlag(
                    record.PastFlagGroup,
                    record.PastFlagRoom,
                    (byte)record.PastRoomFlag) ||
                !_saveData.HasGlobalFlag(record.StandardGlobalFlag) ||
                _sound.ActiveMusic != SoundId.MusMakuTree,
                "The stage-1 return did not restore room 0:ba, Link at " +
                "$65,$58 facing down, status bar, physical remote script, past room 1:76 " +
                "bit $01, and the unlinked flute-purchase flag.");
            // The source global cutscene state6 clears and reallocates
            // D0 via disableLcdAndLoadRoom, then the actual shared Link
            // handler initializes state zero. Verify the retained motion
            // before the long successor's script allows ordinary movement.
            if (!_skipRomValidation)
            {
                var sourceReturn = new FrontendRom { VramDmaTransfersEnabled = true };
                for (int address = 0xc5b0; address < 0xcb00; address++)
                    sourceReturn[address] = _saveData.ReadWramByte(address);
                sourceReturn[0xd009] = 0xa5;
                sourceReturn[0xd010] = 0x5a;
                sourceReturn.Call(0x6689,3); // blackTowerExplanationCutsceneHandler@cbb8_01@state6
                sourceReturn.Call(0x4000,5); // updateSpecialObjects
                var returnFields = TasObjectSlots.Capture(_gameplaySession!,_player,true).Slots["special"][0].fields;
                foreach (var (name,offset) in new (string,int)[] { ("state",4),("substate",5),("angle",9),("speed",0x10),("var33",0x33),("visible_flags",0x1a),("collision_type",0x24),("collision_radius_y",0x26),("collision_radius_x",0x27) })
                    FailIf(!returnFields.TryGetValue(name,out var observed) || Convert.ToInt32(observed) != sourceReturn[0xd000+offset],
                        $"Post-D3 source return Link {name}: {observed}/{sourceReturn[0xd000+offset]:x2}.");
            }
            StepRoomEventFrames(record.FadeFrames + 1);
            FailIf(
                postD3.HasState || remote.Stage != RemoteMakuEventStage.Running ||
                remote.Record is not
                {
                    Group: group, Room: room, InteractionId: AgesInteractionId.RemoteMakuCutscene,
                    SubId: 0, Var03: 4, EssenceMask: 0x04,
                    ConfettiKind: RemoteMakuConfettiKind.Present
                } || _runtimeState.ReadField("wDisabledObjects") != 1 ||
                _runtimeState.ReadField("wMenuDisabled") != 1 ||
                remote.CommandInstruction != 3 || remote.CommandCounter != 8 ||
                _sound.ActiveMusic != SoundId.MusMakuTree,
                "Room 0:ba did not transfer ownership to imported " +
                $"$8a:$00/v$04 after the return fade: stage={postD3.Stage}, " +
                $"remote={remote.Stage}, masks={_runtimeState.ReadField("wDisabledObjects"):x2}/{_runtimeState.ReadField("wMenuDisabled"):x2}, " +
                $"command={remote.CommandInstruction}, counter={remote.CommandCounter}, music={_sound.ActiveMusic:x2}.");
            StepToRemoteDialogue();
            FailIf(
                _dialogue.Position.Y != 24 || postD3.DialogueScreen is not null ||
                _dialogue.CurrentMessage !=
                    DialogueBox.PlainText(remoteText.StandardMessage) ||
                _saveData.MakuMapTextPresent != remoteRecord.StandardMapText,
                "Standard room 0:ba remote Maku guidance did not show " +
                "TX_05b4 and write present-map byte $b4.");
            FinishRemote(5, remoteRecord.StandardMapText);

            LoadValidationRoom(group, room);
            VisitPlacedController();
            FailIf(
                postD3.HasState || remote.HasState || _roomEvents.Active,
                "Completed room 0:ba post-D3 route replayed on re-entry.");

            SetCompletionFlag(false);
            _saveData.SetLinkedGame(true);
            _saveData.SetGlobalFlag(record.StandardGlobalFlag, value: false);
            _saveData.SetRoomFlag(
                record.PastFlagGroup,
                record.PastFlagRoom,
                (byte)record.PastRoomFlag,
                value: false);
            _saveData.SetMakuTreeState(9);
            _saveData.SetMakuMapTextPresent(0);
            LoadValidationRoom(group, room);
            VisitPlacedController();
            RunPreludeToRemote();
            FailIf(
                _saveData.HasGlobalFlag(record.StandardGlobalFlag) ||
                !_saveData.HasRoomFlag(
                    record.PastFlagGroup,
                    record.PastFlagRoom,
                    (byte)record.PastRoomFlag),
                "Linked $8a:$00/v$04 incorrectly enabled flute purchases or " +
                "failed to set past room 1:76 bit $01.");
            StepToRemoteDialogue();
            FailIf(
                _dialogue.CurrentMessage !=
                    DialogueBox.PlainText(remoteText.LinkedMessage) ||
                _saveData.MakuMapTextPresent != remoteRecord.LinkedMapText,
                "Linked room 0:ba remote Maku guidance did not show TX_05c4 " +
                "and write present-map byte $c4.");
            FinishRemote(9, remoteRecord.LinkedMapText);

            SetCompletionFlag(false);
            LoadValidationRoom(group, room);
            VisitPlacedController();
            Vector2 beforeCancelledCutscene = _player.Position;
            postD3.Cancel();
            FailIf(!_player.Visible || !_player.NativeObjectSlotAllocated || _player.Position != beforeCancelledCutscene || _player.CutsceneControlled,
                "Cancellation before the room replacement must preserve live Link.");
            LoadValidationRoom(group, room);
            VisitPlacedController();
            StepRoomEventFrames(record.InitialWait + record.FlashFrames + record.FadeFrames + 1);
            FailIf(postD3.DialogueScreen is null,
                "Post-D3 palace did not expose its native textbox screen context.");
            Vector2 retiredLinkPosition = _player.Position;
            postD3.Cancel();
            FailIf(postD3.DialogueScreen is not null || _player.Visible || _player.NativeObjectSlotAllocated ||
                _player.Position != retiredLinkPosition || _player.CutsceneControlled,
                "Cancelling the palace must retire its textbox context without resurrecting cleared Link.");
        }
        finally
        {
            if (_dialogue.IsOpen)
                _dialogue.Close();
            SetEssences(originalEssences);
            SetCompletionFlag(originalRoomFlag);
            _saveData.SetRoomFlag(
                record.PastFlagGroup,
                record.PastFlagRoom,
                (byte)record.PastRoomFlag,
                originalPastFlag);
            _saveData.SetGlobalFlag(
                record.StandardGlobalFlag, originalFluteFlag);
            _saveData.SetLinkedGame(originalLinked);
            _saveData.SetMakuTreeState(originalMakuState);
            _saveData.SetMakuMapTextPresent(originalMapText);
            LoadValidationRoom(0, 0x11);
        }

        GD.Print(
            "Validated room 0:ba interaction $6b:$06 Essence/room predicates, " +
            "90-update lightning prelude, cutscene-only room 1:16 Ambi/Nayru " +
            "scene with TX_1316, Black Tower stage-1 TX_1317 presentation, " +
            "exact return position, dynamic $8a:$00/v$04 handoff, standard/" +
            "linked flute and past-room side effects, TX_05b4/TX_05c4 map " +
            "offsets, and re-entry suppression.");
    }
}

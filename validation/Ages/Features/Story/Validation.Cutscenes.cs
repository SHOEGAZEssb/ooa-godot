using System.IO;

namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateNewGameIntro()
    {
        var screen = new NewGameIntroScreen { AssetRoot = AgesGameContent.AssetRoot, Name = "NewGameIntroValidation" };
        AddChild(screen);
        int completionRequests = 0;
        var intro = new NewGameIntroController(
            screen, () => completionRequests++, _sound);
        NewGameIntroRecord record = intro.Record;
        var introDatabase = new NewGameIntroDatabase(AgesGameContent.AssetRoot);
        ObjectSpriteFrame[] linkSpin =
            introDatabase.SpriteFrames("link-spin");
        ObjectSpriteFrame[] linkVanish =
            introDatabase.SpriteFrames("link-vanish");
        ObjectSpriteFrame[] linkArrival =
            LinkItemDatabase.For(AgesGameContent.AssetRoot).FallFrames;
        ObjectSpriteFrame[] orbDescend =
            introDatabase.SpriteFrames("orb-descend");
        ObjectSpriteFrame[] orbVanish =
            introDatabase.SpriteFrames("orb-vanish");
        int descendFrames = record.InitialWaitFrames + record.VoiceWaitFrames;
        int fairySoundRequests =
            _sound.PlayRequestsFor(SoundId.SndFairyCutscene);
        ChannelStart fairySoundChannel =
            _sound.Data.ChannelsFor(SoundId.SndFairyCutscene).Single();

        FailIf(
            _sound.ActiveMusic != SoundId.MusEssenceRoom,
            "Pregame state $0a did not start MUS_ESSENCE_ROOM for the blue-orb descent.");

        FailIf(
            record.InitialWaitFrames != 300 || record.VoiceWaitFrames != 60 ||
            record.PostVanishWaitFrames != 60 || record.SummonFrames != 128 ||
            record.LinkX != 0x50 || record.LinkY != 0xd0 ||
            record.LinkSummonedFlag != AgesGlobalFlag.LinkSummoned ||
            record.PregameIntroDoneFlag != AgesGlobalFlag.PregameIntroDone ||
            record.TextId != 0x1213 || record.TextPosition != 2 ||
            record.SpinFrameDuration != 4 || record.SpinGraphics.Length != 8 ||
            record.VanishDurations.Length != 4 || record.VanishGraphics.Length != 4 ||
            record.DescendOscillation.Length != 8 ||
            record.DescendOscillation[6] != -1 ||
            record.HoverOscillation.Length != 8 ||
            !record.HoverOscillation.SequenceEqual(new[] { -1, -1, -1, 0, 1, 1, 1, 0 }) ||
            NewGameIntroScreen.FirstVisibleLinkFrameForValidation(
                record.LinkY,
                descendFrames,
                record.DescendOscillation,
                record.HoverOscillation) != 96 ||
            NewGameIntroScreen.LinkZForValidation(
                descendFrames,
                descendFrames,
                record.DescendOscillation,
                record.HoverOscillation) != 77 ||
            NewGameIntroScreen.LinkZForValidation(
                descendFrames + 64,
                descendFrames,
                record.DescendOscillation,
                record.HoverOscillation) != 77 ||
            CutsceneSpriteRenderer.SourcePixelForValidation(0x0900, 0x00, 0, 0) !=
                new Vector2I(64, 64) ||
            CutsceneSpriteRenderer.SourcePixelForValidation(0x1c00, 0x12, 7, 15) !=
                new Vector2I(79, 239) ||
            intro.TotalVanishFrames != 62 ||
            NewGameIntroController.ArrivalFadeWaitFrames != 65 ||
            Player.NewGameSlowFallInitialZ(0x48) != -0x50 ||
            Player.NewGameSlowFallInitialZ(0x90) != -0x80 ||
            Player.NewGameSlowFallZForValidation(0x48, 58) != -3 ||
            Player.NewGameSlowFallZForValidation(0x48, 59) != 0 ||
            RoomView.WaveOffsetForValidation(0xff, 0x1f) != 0xfe ||
            RoomView.WaveOffsetForValidation(0xff, 0x5f) != -0xfe,
            "Imported CUTSCENE_PREGAME_INTRO data diverged from the disassembly.");

        FailIf(
            linkSpin.Length != 8 || linkVanish.Length != 4 || linkArrival.Length != 3 ||
            orbDescend.Length != 2 || orbVanish.Length != 4 ||
            linkSpin.Any(frame => frame.Duration != 4 || frame.BasePalette != 0) ||
            linkSpin[0].Parts.Length != 2 || linkVanish[1].Parts.Length != 1 ||
            !linkArrival.Select(frame => frame.Duration).SequenceEqual(new[] { 4, 4, 4 }) ||
            !linkArrival.Select(frame => frame.SourceOffset + frame.Parts[0].Tile * 16)
                .SequenceEqual(new[] { 0x0c40, 0x0c00, 0x0c20 }) ||
            !linkArrival.Select(frame => frame.Parts.Length)
                .SequenceEqual(new[] { 2, 2, 2 }) ||
            linkArrival.Any(frame => frame.BasePalette != 0) ||
            linkArrival
                .Any(frame => frame.Parts.Any(part => (part.Flags & 0x07) != 0)) ||
            orbDescend[0].SourceOffset != 0x1c00 ||
            orbDescend[0].Parts.Length != 18 || orbDescend[1].Parts.Length != 14 ||
            orbDescend.Any(frame => frame.BasePalette != 0 ||
                frame.Parts.Any(part => (part.Flags & 0x07) != 4)) ||
            !orbVanish.Select(frame => frame.Duration)
                .SequenceEqual(new[] { 30, 18, 1, 1 }) ||
            !orbVanish.Select(frame => frame.Parts.Length)
                .SequenceEqual(new[] { 6, 2, 2, 2 }) ||
            orbVanish.Any(frame => frame.SourceOffset != 0x1d40 ||
                frame.BasePalette != 4),
            "Imported pregame Link/orb/slow-fall graphics, OAM, palettes, or animation frames diverged.");

        for (int frame = 0; frame < intro.TotalVoiceWaitFrames - 1; frame++)
            intro.Update(1.0 / 60.0);
        FailIf(
            intro.CurrentStage != Stage.WaitingForVoice ||
            intro.StageFrame != intro.TotalVoiceWaitFrames - 1 ||
            screen.Dialogue.IsOpen,
            "TX_1213 opened before the original 300+60 update wait.");
        intro.Update(1.0 / 60.0);
        FailIf(
            intro.CurrentStage != Stage.Dialogue ||
            intro.StageFrame != 0 ||
            !screen.Dialogue.IsOpen ||
            screen.Dialogue.CurrentMessage != "Accept our\nquest, hero!" ||
            screen.Dialogue.Position.Y != 80 ||
            _sound.PlayRequestsFor(SoundId.SndFairyCutscene) != fairySoundRequests,
            "CUTSCENE_PREGAME_INTRO did not open TX_1213 at position 2 " +
            "without starting SND_FAIRYCUTSCENE early.");

        screen.Dialogue.Close();
        intro.Update(1.0 / 60.0);
        FailIf(
            intro.CurrentStage != Stage.Vanishing ||
            intro.StageFrame != 0 ||
            !screen.OrbVisible ||
            _sound.LastPlayRequestForValidation() !=
                SoundId.SndFairyCutscene ||
            _sound.PlayRequestsFor(SoundId.SndFairyCutscene) !=
                fairySoundRequests + 1,
            "Closing TX_1213 did not queue SND_FAIRYCUTSCENE with the vanish timeline at frame zero.");
        // bank0.s:timerInterrupt drains the request queue, then executes the
        // first note. Direct intro stepping above does not run that boundary.
        _sound.Tick();
        FailIf(
            !_sound.Channel(fairySoundChannel.Channel).Active ||
            _sound.Channel(fairySoundChannel.Channel).Priority != fairySoundChannel.Priority ||
            _sound.Channel(fairySoundChannel.Channel).Bank != fairySoundChannel.Bank ||
            _sound.Channel(fairySoundChannel.Channel).Offset <= fairySoundChannel.Offset,
            "Closing TX_1213 did not start SND_FAIRYCUTSCENE and its original " +
            "channel program with the vanish timeline at frame zero.");
        for (int frame = 0; frame < intro.TotalVanishFrames - 1; frame++)
            intro.Update(1.0 / 60.0);
        FailIf(
            intro.CurrentStage != Stage.Vanishing ||
            intro.StageFrame != intro.TotalVanishFrames - 1 || screen.OrbVisible,
            "Link's original vanish animation ended early.");
        intro.Update(1.0 / 60.0);
        FailIf(
            intro.CurrentStage != Stage.PostVanish ||
            intro.StageFrame != 0,
            "Link's vanish did not enter the post-vanish timeline at frame zero.");
        for (int frame = 0; frame < record.PostVanishWaitFrames; frame++)
            intro.Update(1.0 / 60.0);
        FailIf(completionRequests != 0 || intro.CurrentStage != Stage.RestartGame,
            "Pregame state $0c loaded arrival graphics before initializeGame.");
        intro.Update(1.0 / 60.0);
        FailIf(completionRequests != 0 || intro.CurrentStage != Stage.LoadingArrival,
            "initializeGame did not preserve the next game-state dispatch boundary.");
        intro.Update(1.0 / 60.0);
        FailIf(
            completionRequests != 1 ||
            intro.CurrentStage != Stage.Complete ||
            intro.StageFrame != record.PostVanishWaitFrames ||
            _sound.ActiveMusic != 0 ||
            _sound.PlayRequestsFor(SoundId.SndFairyCutscene) !=
                fairySoundRequests + 1,
            "The new-game intro did not stop music and hand off to the summon transition exactly once.");

        _player.WarpTo(new Vector2(0x50, 0x48));
        StartAgesSummon();
        for (int frame = 1; frame <= NewGameIntroController.ArrivalFadeWaitFrames; frame++)
        {
            FailIf(
                !_arrival!.Advance() || _player.Visible ||
                _player.IsNewGameSlowFalling,
                "The new-game room fade exposed Link before transition $0b.");
        }
        for (int frame = 1; frame < record.SummonFrames / 2; frame++)
        {
            FailIf(
                !_arrival!.Advance() || _player.Visible,
                "Link appeared before summon-wave frame 64.");
        }
        FailIf(
            !_arrival!.Advance() || !_player.Visible ||
            !_player.IsNewGameSlowFalling || _player.NewGameSlowFallFrame != 0 ||
            _player.NewGameSlowFallZ != -0x50,
            "Transition $0b did not begin at wave frame 64 and Z -$50.");
        for (int frame = 65; frame <= 67; frame++)
            _arrival!.Advance();
        FailIf(_player.NewGameSlowFallFrame != 0, "LINK_ANIM_MODE_FALL frame $e6 ended early.");
        _arrival!.Advance();
        FailIf(_player.NewGameSlowFallFrame != 1, "LINK_ANIM_MODE_FALL did not advance after four updates.");
        for (int frame = 69; frame <= 122; frame++)
            _arrival!.Advance();
        FailIf(
            !_player.IsNewGameSlowFalling || _player.NewGameSlowFallFrame != 2 ||
            _player.NewGameSlowFallZ != -3,
            "Transition $0b diverged before its 59th gravity update.");
        FailIf(
            !_arrival!.Advance() || _player.IsNewGameSlowFalling,
            "Transition $0b did not land on wave frame 123.");
        for (int frame = 124; frame < record.SummonFrames; frame++)
            _arrival!.Advance();
        FailIf(
            !_arrival!.Advance() || !_player.Visible ||
            !_player.IsProcessing() || !_player.IsPhysicsProcessing(),
            "The summon wave did not restore Link control on frame 128.");
        FailIf(!_arrival!.InitializingRoom, "The completed summon wave omitted room initialization.");
        _arrival = null;

        int previousGroup = _rooms.ActiveGroup;
        int previousRoom = _rooms.CurrentRoom.Id;
        Vector2 previousPosition = _player.Position;
        Vector2I previousFacing = _player.FacingVector;
        LoadDebugRoom(0, 0x47);
        _saveData.SetGlobalFlag(
            AgesGlobalFlag.SuppressEraInfoOnce,
            value: false);
        _entities.RuntimeState.SetWramByte(
            AgesWramAddress.wSentBackByStrangeForce,
            0);
        FailIf(
            TryDisplayEraInfoAfterInitialRoomLoad(
                InitialRoomLoadKind.LinkSummonedCutscene) ||
            _entities.Entities<EraOrSeasonInfoDisplay>().Count != 0,
            "The specialized linkSummonedCutscene room load displayed present-era info.");
        FailIf(
            !TryDisplayEraInfoAfterInitialRoomLoad(InitialRoomLoadKind.Ordinary) ||
            _entities.Entities<EraOrSeasonInfoDisplay>().Count != 1,
            "The new-game exception suppressed an ordinary outdoor initial room load.");
        LoadDebugRoom(previousGroup, previousRoom);
        _player.WarpTo(previousPosition);
        _player.Face(previousFacing);

        screen.QueueFree();
        var batchedScreen = new NewGameIntroScreen { AssetRoot = AgesGameContent.AssetRoot, Name = "BatchedNewGameIntroValidation" };
        AddChild(batchedScreen);
        var batched = new NewGameIntroController(batchedScreen, () => { }, _sound);
        // crossing the dialogue boundary must still perform one object update
        // per original tick, including the tick which creates the new orb.
        batched.Update(6.1);
        FailIf(batched.CurrentStage != Stage.Dialogue || !batchedScreen.Dialogue.IsOpen,
            "A batched new-game update failed to stop at TX_1213.");
        batchedScreen.Dialogue.Close();
        batched.Update(3.0 / 60.0);
        FailIf(batched.CurrentStage != Stage.Vanishing || batched.StageFrame != 2,
            "A batched TX_1213 closure advanced the vanish timeline only once.");
        batchedScreen.QueueFree();
        GD.Print("Validated CUTSCENE_PREGAME_INTRO frame-96 top entrance, interleaved 8x16 OBJ cells, " +
            "hardware OAM priority, cumulative descend/hover Z tables, $0d/$06 blue-orb OAM and palette 4, " +
            "300/60 waits, TX_1213, 62-update vanish handoff, 60-update black hold, 65-update white-fade wait, " +
            "SND_FAIRYCUTSCENE, MUS_ESSENCE_ROOM/STOPMUSIC handoff, specialized arrival-room era-info suppression, " +
            "128-update wave, and transition $0b's three-pose 4-update/59-gravity-update slow fall.");
    }

    [Godot.IgnoreMember]
    private void ValidateTimePortals()
    {
        var database = new TimePortalDatabase();
        var effectDatabase = new TimeWarpEffectDatabase();
        _saveData.SetGlobalFlag(
            AgesGlobalFlag.EnterPastCutsceneDone,
            value: false);
        _enterPastCommandTrace = new ValidationCutsceneTrace();
        _roomEvents.CommandTraceSink = _enterPastCommandTrace;
        (int Even, int Odd)[] expectedMasks =
        {
            (0xdd, 0xff), (0xdd, 0xbb), (0x55, 0xbb), (0x55, 0xaa),
            (0x11, 0xaa), (0x11, 0x88), (0x00, 0x88), (0x00, 0x00)
        };
        FailIf(
            effectDatabase.TimeWarpSprite != "spr_timeportal" ||
            effectDatabase.CommonSprite != "spr_common_sprites" ||
            effectDatabase.SparkleSprite !=
                "spr_triforce_sparkle_vineseed_bookofseals" ||
            effectDatabase.PrimaryTileBase != 0 || effectDatabase.PrimaryPalette != 0 ||
            effectDatabase.BeamPalette != 7 ||
            effectDatabase.TrailTileBase != 0x10 || effectDatabase.TrailPalette != 3 ||
            effectDatabase.ParticleTileBase != 0x1e || effectDatabase.ParticlePalette != 4 ||
            effectDatabase.SparkleTileBase != 0x0a || effectDatabase.SparklePalette != 2 ||
            effectDatabase.PrimaryPriority != 3 || effectDatabase.BeamPriority != 2 ||
            effectDatabase.TrailPriority != 1 || effectDatabase.ParticlePriority != 3 ||
            effectDatabase.SparklePriority != 1 ||
            effectDatabase.DissolveFrames != 48 ||
            effectDatabase.SourceEffectFrames != 120 ||
            effectDatabase.SourceTrailFrames != 60 ||
            effectDatabase.ArrivalWaitFrames != 30 ||
            effectDatabase.ArrivalEffectFrames != 16 ||
            effectDatabase.ArrivalFlickerFrames != 30 ||
            effectDatabase.Particles.Count != 8 ||
            effectDatabase.Particles[0] != new ParticleRecord(0x280, -4, 0) ||
            effectDatabase.Particles[7] != new ParticleRecord(0x240, 9, 3) ||
            effectDatabase.OutdoorBeamPalette.SequenceEqual(effectDatabase.IndoorBeamPalette) ||
            expectedMasks.Where((mask, index) =>
                AgesRoomTransitionController.TimeWarpDissolveMaskForValidation(index) != mask).Any(),
            "Imported $dd/$2b/$84 time-warp graphics, priorities, timing, particles, palettes, or " +
            "$dd/$ff..$00/$00 dissolve masks changed.");
        IReadOnlyList<PortalRecord> ordinaryRecords =
            database.GetRoomPortals(0, 0x3a);
        FailIf(
            ordinaryRecords.Count != 1 || ordinaryRecords[0].SubId != 0x00 ||
            ordinaryRecords[0].X != 0x18 || ordinaryRecords[0].Y != 0x28,
            "Room 0:3a did not preserve its ordinary `$e1:$00 portal at `$21.");

        LoadValidationRoom(0, 0x3a);
        List<TimePortal> ordinaryPortals = _entities.Entities<TimePortal>();
        FailIf(
            ordinaryPortals.Count != 1 ||
            ordinaryPortals[0].Active ||
            ordinaryPortals[0].Visible ||
            _currentRoom.GetMetatile(new Vector2(0x18, 0x28)) != 0xd7,
            "Room 0:3a's ordinary `$e1:$00 did not remain invisibly " +
            "dormant on its exposed `$d7 marker before Tune of Echoes.");

        IReadOnlyList<PortalRecord> records = database.GetRoomPortals(0, 0x39);
        FailIf(
            records.Count != 1 || records[0].SubId != 0x01 ||
            records[0].X != 0x28 || records[0].Y != 0x28 || records[0].LoopStart != 3,
            "Room 0:39 did not preserve its `$e1:$01 portal at `$22 with animation loop index 3.");

        LoadValidationRoom(0, 0x39);
        bool sourceUsesIndoorBeamPalette =
            (_currentRoom.TilesetFlags & 0x80) != 0;
        bool destinationUsesIndoorBeamPalette =
            (_rooms.GetRoom(1, 0x39).TilesetFlags & 0x80) != 0;
        FailIf(
            sourceUsesIndoorBeamPalette || !destinationUsesIndoorBeamPalette,
            "Canonical room 0:39 -> 1:39 no longer crosses from the outdoor " +
            "PALH_c1 source classification to the indoor PALH_c2 destination classification.");
        List<TimePortal> portals = _entities.Entities<TimePortal>();
        FailIf(
            portals.Count != 1 || portals[0].Active ||
            _currentRoom.GetMetatile(portals[0].Position) != 0x3a,
            $"Room 0:39 portal initial state was count={portals.Count}, " +
            $"active={(portals.Count == 1 && portals[0].Active)}, tile=" +
            $"`${(portals.Count == 1 ? _currentRoom.GetMetatile(portals[0].Position) : 0):x2}.");

        TimePortal portal = portals[0];
        FailIf(
            !_currentRoom.ReplaceMetatile(portal.Position, 0x3a, 0xd7, (long)_animationTicks),
            "Could not reveal portal-spot metatile `$d7 for validation.");
        _roomView.QueueRedraw();
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(!portal.Active, "The `$e1 portal did not initialize after its `$d7 spot was revealed.");
        for (int frame = 0; frame < 6; frame++)
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(portal.CurrentFrame != 3, "The portal did not finish its three 2-update intro frames.");
        for (int frame = 0; frame < 6; frame++)
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(portal.CurrentFrame != 3, "The portal's three-frame animation loop restarted incorrectly.");

        Vector2 retainedFractions = new(0.125f, 0.75f);
        _player.WarpTo(portal.Position + retainedFractions, recordSafe: false);
        _player.Face(Vector2I.Left);
        // enter from a composite non-neutral pose. The sword previously hid a
        // stale pushing flag which became visible as soon as portal entry
        // cancelled the sword.
        _player.SetNativePushAnimationOverride(1);
        _player.StartSwordAttackForValidation(Vector2.Left);
        // Native objectCopyPosition copies only coordinate high bytes, and
        // does not restart the currently selected special-object animation.
        var linkAnimations = LinkNativeAnimationDatabase.For(_player.AssetRoot);
        linkAnimations.Set(_runtimeState, 0x10);
        linkAnimations.Animate(_runtimeState);
        linkAnimations.Animate(_runtimeState);
        linkAnimations.Animate(_runtimeState);
        byte retainedGraphic = _runtimeState.ReadWramByte(0xd031);
        byte retainedCounter = _runtimeState.ReadWramByte(0xd020);
        _sound.ClearPlayRequestAudit();
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            !IsTransitioning || portal.Visible || _player.Position != portal.Position ||
            _player.PrecisePosition != portal.Position + retainedFractions ||
            _runtimeState.ReadWramByte(0xd031) != retainedGraphic ||
            _runtimeState.ReadWramByte(0xd020) != retainedCounter ||
            _player.FacingVector != Vector2I.Down || _player.Walking || _player.IsPushing ||
            _player.IsAttacking || _player.IsHoldingItemOneHand || _sound.ActiveMusic != 0 ||
            _transitions.TimeWarpPhaseName != "TimeWarpInitialize",
            "interactionBeginTimewarp did not delete the portal, copy Link’s coordinate high bytes and retain the animation cursor in a " +
            "down-facing pose, restart sound, and trigger CUTSCENE_TIMEWARP.");

        // a long rendered frame must still service only state 0. In
        // particular, first-use shader compilation cannot collapse the 48
        // graphics-buffer updates into one visible frame.
        _transitions.UpdateWarp(5.0 / 60.0);
        FailIf(
            _transitions.TimeWarpPhaseName != "TimeWarpDissolve" ||
            _transitions.TimeWarpDissolveStep != 0 ||
            _transitions.TimeWarpDissolveBufferStep != -1 ||
            _transitions.TimeWarpAppliedDissolveStep != -1 || !_hud.Visible || !_hud.StatusBarHidden ||
            _runtimeState.ReadField("wDontUpdateStatusBar") != 0xff ||
            _runtimeState.ReadField("wScrollMode") != 0 ||
            !_player.Visible ||
            !Mathf.IsEqualApprox(
                _roomView.BackgroundFadeAlpha,
                1.0f / RoomTransitionController.FastPaletteFadeFrames),
            "CUTSCENE_TIMEWARP state 0 did not hide the HUD, start the BG-only fast black " +
            "fade, preserve a long rendered frame, and prepare the still-unmasked " +
            "six-buffer dissolve pass.");
        UpdateRoomWarpTransition(5.0 / 60.0);
        FailIf(
            _transitions.TimeWarpDissolveStep != 0 ||
            _transitions.TimeWarpDissolveBufferStep != 4 ||
            _transitions.TimeWarpAppliedDissolveStep != -1 || !_player.Visible,
            "Link was hidden by the first five non-Link object/common graphics buffer updates.");
        UpdateRoomWarpTransition(1.0 / 60.0);
        FailIf(
            _transitions.TimeWarpDissolveBufferStep != 5 ||
            _transitions.TimeWarpAppliedDissolveStep != 0 || !_player.Visible,
            "The final bank-6 object/companion pass did not commit mask $dd/$ff " +
            "without masking Link.");
        UpdateRoomWarpTransition(1.0 / 60.0);
        FailIf(
            _transitions.TimeWarpDissolveStep != 1 ||
            _transitions.TimeWarpDissolveBufferStep != 0 ||
            _transitions.TimeWarpAppliedDissolveStep != 0 || !_player.Visible,
            "The second $dd/$bb non-Link buffer cycle did not begin on update 7.");
        UpdateRoomWarpTransition(41.0 / 60.0);
        FailIf(
            _transitions.TimeWarpPhaseName != "TimeWarpSetup" ||
            _transitions.TimeWarpDissolveStep != 7 ||
            _transitions.TimeWarpDissolveBufferStep != 5 ||
            _transitions.TimeWarpAppliedDissolveStep != 7 || !_player.Visible ||
            _entities.Entities<TimePortal>().Count != 0 ||
            _runtimeState.ReadField("wScrollMode") != 0 ||
            !Mathf.IsEqualApprox(_roomView.BackgroundFadeAlpha, 1.0f),
            "The eight six-buffer object-graphics masks did not make non-Link objects " +
            "transparent over black, retain Link, and clear the source objects.");

        UpdateRoomWarpTransition(1.0 / 60.0);
        FailIf(
            _transitions.ActiveTimeWarpEffect is not null ||
            _sound.PlayRequestsFor(SoundId.SndTimewarpInitiated) != 0 ||
            _runtimeState.ReadField("wScrollMode") != 1 ||
            !_player.Visible,
            "The tilemap reload substep must restore ordinary scroll mode without creating the source effect.");
        UpdateRoomWarpTransition(1.0 / 60.0);
        TimeWarpEffect sourceEffect = _transitions.ActiveTimeWarpEffect ??
            throw new InvalidOperationException("INTERAC_TIMEWARP $dd:$00 was not created.");
        FailIf(
            _transitions.TimeWarpPhaseName != "TimeWarpSourceEffect" ||
            !sourceEffect.PrimaryVisible || !_player.Visible ||
            _entities.InteractionSlots.At(2) is not TimeWarpInteractionRoomEntity { Subid: 0, State: 1, Counter1: 120 } ||
            sourceEffect.PrimaryZIndex != ObjectDrawPriority.FixedLowPriorityZIndex ||
            sourceEffect.BeamZIndex != ObjectDrawPriority.BehindLinkZIndex ||
            sourceEffect.TrailZIndex != ObjectDrawPriority.InFrontOfLinkZIndex ||
            sourceEffect.UsesIndoorBeamPalette != sourceUsesIndoorBeamPalette ||
            _sound.PlayRequestsFor(SoundId.SndTimewarpInitiated) != 1,
            "The source effect did not begin with priority-3 ground below Link, its " +
            "priority-2 beam layer behind Link, and SND_TIMEWARP_INITIATED $d1.");
        UpdateRoomWarpTransition(32.0 / 60.0);
        FailIf(_entities.PartSlots.At(0) is not TimeWarpParticleRoomEntity
            { Subid: 2, State: 0, Visible: false },
            "The $dd:$00 counter $70 must allocate the first physical part after its phase.");
        UpdateRoomWarpTransition(1.0 / 60.0);
        FailIf(_entities.PartSlots.At(0) is not TimeWarpParticleRoomEntity
            { Subid: 2, State: 1, VisibleFlags: 0x83 },
            "PART $2b must use the previous beam animation parameter, not global frame parity.");
        UpdateRoomWarpTransition(86.0 / 60.0);
        FailIf(
            _transitions.TimeWarpPhaseName != "TimeWarpSourceEffect" ||
            !sourceEffect.PrimaryVisible || !sourceEffect.BeamVisible || !_player.Visible ||
            sourceEffect.ParticleSpawnCount != 10,
            "The source $dd:$00 effect or intact Link ended before the 120-count handoff.");
        UpdateRoomWarpTransition(1.0 / 60.0);
        FailIf(
            _transitions.TimeWarpPhaseName != "TimeWarpSourceTrail" ||
            !sourceEffect.PrimaryVisible || !sourceEffect.BeamVisible ||
            sourceEffect.BeamContracting || !sourceEffect.TrailVisible ||
            sourceEffect.SourceCounter != 24 ||
            sourceEffect.ParticleSpawnCount != 10 || _player.Visible || _player.NativeObjectSlotAllocated ||
            _entities.InteractionSlots.At(4) is not TimeWarpInteractionRoomEntity { Subid: 2, State: 1, Counter1: 6 },
            "The cutscene's 120-count handoff did not delete w1Link, retain the " +
            "$dd:$00 interaction's final 24 counts and purple child, emit ten $2b " +
            "particles, and create $dd:$02.");
        UpdateRoomWarpTransition(12.0 / 60.0);
        FailIf(
            sourceEffect.SparkleSpawnCount != 1 || sourceEffect.ActiveSparkleCount != 1 ||
            sourceEffect.SourceCounter != 12 || sourceEffect.BeamContracting,
            "The rising -$0400 trail did not create INTERAC_SPARKLE $84:$01 after six moves.");
        UpdateRoomWarpTransition(11.0 / 60.0);
        FailIf(
            sourceEffect.SourceCounter != 1 || sourceEffect.BeamContracting ||
            !sourceEffect.PrimaryVisible || !sourceEffect.BeamVisible,
            "The source ground or purple child began contracting before $dd:$00 counter1 reached zero.");
        UpdateRoomWarpTransition(1.0 / 60.0);
        FailIf(
            sourceEffect.SourceCounter != 0 || !sourceEffect.BeamContracting ||
            sourceEffect.BeamFrameIndex != 0 || !sourceEffect.PrimaryVisible ||
            !sourceEffect.BeamVisible,
            "$dd:$00 counter1 zero did not select ground animation $01 and the purple " +
            "child's horizontal-fold animation $04 on source-trail update 24.");
        UpdateRoomWarpTransition(10.0 / 60.0);
        FailIf(
            !sourceEffect.BeamVisible || sourceEffect.BeamFrameIndex != 10,
            "The source purple child did not retain all 11 visible animation-$04 fold frames.");
        UpdateRoomWarpTransition(1.0 / 60.0);
        FailIf(
            sourceEffect.BeamVisible || !sourceEffect.PrimaryVisible,
            "The source purple child did not delete immediately after its 11-update horizontal fold.");
        UpdateRoomWarpTransition(13.0 / 60.0);
        FailIf(
            sourceEffect.PrimaryVisible,
            "The source ground did not finish its independent 24-update contraction.");
        UpdateRoomWarpTransition(12.0 / 60.0);
        FailIf(
            _transitions.TimeWarpPhaseName != "TimeWarpBlackFadeIn" ||
            sourceEffect.BeamVisible || sourceEffect.PrimaryVisible || _player.Visible,
            "The source trail did not hold for exactly 60 updates after both portal " +
            "components had collapsed and vanished.");
        UpdateRoomWarpTransition(RoomTransitionController.FastPaletteFadeFrames / 60.0);
        FailIf(
            _transitions.TimeWarpPhaseName != "TimeWarpWhiteFadeOut" ||
            _transitions.TimeWarpPhaseFrame != 1 ||
            !Mathf.IsEqualApprox(_roomView.BackgroundFadeAlpha, 1.0f) ||
            !Mathf.IsEqualApprox(_warpFade.Color.A, 1.0f / RoomTransitionController.WarpFadeFrames) ||
            _player.Visible,
            "The source tilemap was not kept black-covered while the palette handoff " +
            "started the first fadeoutToWhite step.");
        UpdateRoomWarpTransition((RoomTransitionController.WarpFadeFrames - 2.0f) / 60.0);
        FailIf(
            _transitions.TimeWarpPhaseName != "TimeWarpWhiteFadeOut" ||
            _transitions.TimeWarpPhaseFrame != RoomTransitionController.WarpFadeFrames - 1 ||
            !Mathf.IsEqualApprox(_roomView.BackgroundFadeAlpha, 1.0f) ||
            !Mathf.IsEqualApprox(
                _warpFade.Color.A, (RoomTransitionController.WarpFadeFrames - 1.0f) / RoomTransitionController.WarpFadeFrames) ||
            _activeGroup != 0,
            "The source tilemap became visible before the white overlay reached opacity.");
        UpdateRoomWarpTransition(1.0 / 60.0);
        FailIf(_activeGroup != 0 || _transitions.TimeWarpPhaseName != "TimeWarpDestinationLoad" ||
            _player.NativeObjectSlotAllocated,
            "The white endpoint must queue cutscene03 without loading the destination in the same visit.");
        UpdateRoomWarpTransition(1.0 / 60.0);
        FailIf(
            _activeGroup != 1 || _currentRoom.Id != 0x39 ||
            _currentRoom.GetPackedPosition(_player.Position) != 0x22 ||
            _player.Visible || !_hud.Visible || _hud.StatusBarHidden || _player.FacingVector != Vector2I.Up ||
            _runtimeState.ReadWramByte(0xd030) != 0 ||
            _transitions.TimeWarpPhaseName != "TimeWarpArrivalFadeIn" ||
            _transitions.TimeWarpDissolveStep != -1,
            $"Time portal 0:39/`$22 landed at {_activeGroup:x1}:{_currentRoom.Id:x2}/" +
            $"`${_currentRoom.GetPackedPosition(_player.Position):x2} instead of 1:39/`$22.");

        UpdateRoomWarpTransition(1.0 / 60.0);
        FailIf(_player.Visible || _player.FacingVector != Vector2I.Down || _runtimeState.ReadWramByte(0xd030) != 0x10,
            "Link's first destination object visit must select direction Down and the native walking cursor.");
        // The original first destination visit transfers the villager
        // and era-banner graphics in two VBlanks (native fade $1f -> $1c).
        UpdateRoomWarpTransition((RoomTransitionController.WarpFadeFrames - 3) / 60.0);
        FailIf(
            _transitions.TimeWarpPhaseName != "TimeWarpArrivalWait" || _transitions.TimeWarpPhaseFrame != 0,
            "The destination palette must complete after 30 logical visits plus two graphics VBlanks.");
        UpdateRoomWarpTransition(30.0 / 60.0);
        TimeWarpEffect arrivalEffect = _transitions.ActiveTimeWarpEffect ??
            throw new InvalidOperationException("Destination INTERAC_TIMEWARP $dd:$01 was not created.");
        FailIf(
            _transitions.TimeWarpPhaseName != "TimeWarpArrivalEffect" || _player.Visible ||
            !arrivalEffect.PrimaryVisible ||
            arrivalEffect.PrimaryZIndex != ObjectDrawPriority.FixedLowPriorityZIndex ||
            arrivalEffect.BeamZIndex != ObjectDrawPriority.BehindLinkZIndex ||
            arrivalEffect.TrailZIndex != ObjectDrawPriority.InFrontOfLinkZIndex ||
            arrivalEffect.UsesIndoorBeamPalette != sourceUsesIndoorBeamPalette ||
            ((_currentRoom.TilesetFlags & 0x80) != 0) !=
                destinationUsesIndoorBeamPalette,
            "The hidden 30-update arrival wait did not create the destination effect " +
            "with the source-carried wcc50 beam palette variant.");
        UpdateRoomWarpTransition(15.0 / 60.0);
        FailIf(
            _player.Visible ||
            _sound.PlayRequestsFor(SoundId.SndTimewarpCompleted) != 0,
            "Link or SND_TIMEWARP_COMPLETED appeared before update 16.");
        UpdateRoomWarpTransition(1.0 / 60.0);
        FailIf(
            !_player.Visible ||
            _sound.PlayRequestsFor(SoundId.SndTimewarpCompleted) != 1 ||
            _transitions.TimeWarpPhaseName != "TimeWarpArrivalFlicker" ||
            !arrivalEffect.BeamVisible || arrivalEffect.BeamContracting,
            "Destination update 16 did not reveal Link and play SND_TIMEWARP_COMPLETED $d4.");

        int invisibleFlickerFrames = 0;
        for (int frame = 0; frame < 4; frame++)
        {
            UpdateRoomWarpTransition(1.0 / 60.0);
            if (!_player.Visible)
                invisibleFlickerFrames++;
        }
        FailIf(
            invisibleFlickerFrames != 1,
            "Destination objectFlickerVisibility b=$03 was not visible on three of four updates.");
        UpdateRoomWarpTransition(4.0 / 60.0);
        FailIf(
            !arrivalEffect.BeamContracting || !arrivalEffect.BeamVisible ||
            arrivalEffect.BeamFrameIndex != 0 || !arrivalEffect.PrimaryVisible,
            "The completed $dd:$01 expansion did not start ground animation $01 and " +
            "purple-child animation $04 with their first contraction frames intact.");
        UpdateRoomWarpTransition(11.0 / 60.0);
        FailIf(
            arrivalEffect.BeamVisible || !arrivalEffect.PrimaryVisible,
            "The purple $dd:$04 child did not collapse for 11 updates and delete itself " +
            "before the slower ground contraction.");
        UpdateRoomWarpTransition(11.0 / 60.0);
        FailIf(
            IsTransitioning || !_player.Visible ||
            _sound.PlayRequestsFor(SoundId.SndTimewarpCompleted) != 1 ||
            _player.NativeCutsceneControlled || _runtimeState.ReadField("wDisabledObjects") != 0x81 ||
            _runtimeState.ReadField("wMenuDisabled") != 0x80 || !_roomEvents.Get<EnterPastEvent>().HasState ||
            ValidationEnterPastState.Stage(_roomEvents.Get<EnterPastEvent>()) != EnterPastEventStage.PreJumpWait ||
            _roomEvents.Get<EnterPastEvent>().Counter !=
                36,
            "The 30-update arrival flicker did not hand off to the partially elapsed " +
            "room 1:39 first-arrival script.");

        GD.Print("Validated all 21 `$e1 portal records and the complete 0:39 -> 1:39 " +
            "CUTSCENE_TIMEWARP: centered Link, sound restart, 8x6 non-Link sprite dissolve, " +
            "intact-until-120 source Link, priority-3 ground below Link, priority-2 beam " +
            "behind Link and priority-1 trail above Link, source update-24 horizontal beam fold, 11-update " +
            "source/arrival beam contraction, neutral down-facing Link on contact, " +
            "source-carried PALH_c1/c2 palette, hidden HUD, " +
            "$dd/$2b/$84 source effects, map-masked black-to-white fade, $d1/$d4 sounds, " +
            "and 30/16/30 arrival.");
    }

    [Godot.IgnoreMember]
    private void ValidateGraveyardGhostKidsCutscene()
    {
        var scene = _roomEvents.Get<GraveyardGhostKidsEvent>();
        var record = scene.Record;
        bool previousFlag = scene.Completed;
        _saveData.SetRoomFlag(record.Group, record.Room, (byte)record.RoomFlag, false);
        _dialogue.Close();
        _sound.ClearPlayRequestAudit();
        LoadValidationRoom(record.Group, record.Room);
        var placed = _entities.EntityAdapters<NativeEventScriptNpcRoomEntity>()
            .Where(actor => actor.Npc.Record is { Id: 0x3c, SubId: 3 or 4 } or { Id: 0x3f, SubId: 2 }).ToArray();
        FailIf(placed.Length != 3 || placed.Any(actor => !actor.NativeInitializationPending || actor.Npc.Visible) ||
            placed.Select(actor => _entities.InteractionSlot(actor.Npc)).Distinct().Count() != 3,
            "The three children must allocate separate invisible state-zero slots.");
        _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
        var red = scene.Child(ChildRole.Red).Entity.Npc;
        var green = scene.Child(ChildRole.Green).Entity.Npc;
        var blue = scene.Child(ChildRole.Blue).Entity.Npc;
        var children = new[] { red, green, blue };
        FailIf(!scene.HasState || !_player.CutsceneControlled || scene.Signal != 0 ||
            red.Position != new Vector2(0x48, 0x48) || green.Position != new Vector2(0x68, 0x48) ||
            blue.Position != new Vector2(0x58, 0x38) || red.Record.Palette != record.RedPalette ||
            children.Any(actor => !actor.Visible || actor.NativeDrawFlags != 0xc2 || actor.AnimationRate != 0) ||
            scene.Child(ChildRole.Green).Entity.ReadByte(0x46) != record.GreenInitialWait,
            "The original state-zero handlers did not publish child placements, graphics, counter and input mask.");
        // Room flags are evaluated on each native state-zero visit, not by
        // a generic live visibility refresh after the script has started.
        _saveData.SetRoomFlag(record.Group, record.Room, (byte)record.RoomFlag, true);
        FailIf(children.Any(actor => !actor.Active || !actor.Visible),
            "An initialized ghost child was hidden by a live room flag refresh.");
        _saveData.SetRoomFlag(record.Group, record.Room, (byte)record.RoomFlag, false);
        var texts = new List<int>();
        var exits = new List<int>();
        int rngBefore = _entities.RandomCalls;
        for (int visit = 0; scene.HasState && visit < 900; visit++)
        {
            bool[] before = children.Select(actor => actor.Active).ToArray();
            StepRoomEventFrames(1);
            if (_dialogue.IsOpen)
            {
                int index = texts.Count;
                FailIf(index >= scene.Database.Texts.Count ||
                    _dialogue.SourceTextId != scene.Database.Texts[index].TextId ||
                    _dialogue.CurrentMessage != DialogueBox.PlainText(scene.Database.Texts[index].Message),
                    $"Ghost dialogue {index} did not match its imported source.");
                texts.Add(_dialogue.SourceTextId!.Value);
                // Keep the text gate open for three object visits, then close it.
                StepRoomEventFrames(3);
                _dialogue.Close();
            }
            for (int i = 0; i < children.Length; i++)
                if (before[i] && !children[i].Active) exits.Add(i);
        }
        FailIf(scene.HasState || !scene.Completed || _player.CutsceneControlled ||
            _runtimeState.ReadWramByte(AgesWramAddress.wDisabledObjects) != 0 ||
            _runtimeState.ReadWramByte(AgesWramAddress.wMenuDisabled) != 0 ||
            children.Any(actor => actor.Active) ||
            !texts.SequenceEqual(scene.Database.Texts.Select(text => text.TextId)) ||
            !exits.SequenceEqual(new[] { 1, 2, 0 }) ||
            _sound.PlayRequestsFor(record.JumpSound) != 2 || _sound.PlayRequestsFor(record.FleeSound) != 3 ||
            _entities.RandomCalls != rngBefore + 3 * record.ShakeFrames,
            "The child scripts did not complete their source dialogues, jumps, RNG shake, independent escape and control release.");
        LoadValidationRoom(record.Group, record.Room);
        _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
        FailIf(scene.HasState || _player.CutsceneControlled ||
            _entities.Entities<NpcCharacter>().Any(actor => actor.Record is { Id: 0x3c, SubId: 3 or 4 } or { Id: 0x3f, SubId: 2 }),
            "The completed room's native state-zero predicates did not delete all three placements.");
        _saveData.SetRoomFlag(record.Group, record.Room, (byte)record.RoomFlag, previousFlag);
        LoadValidationRoom(0, 0x11);
        GD.Print("Validated the shared child scripts, native physical allocation, dialogue order, RNG shake, escape and re-entry.");
    }

    [Godot.IgnoreMember]
    private void ValidateEnterPastEvent() => ValidateEnterPastEventCore(false);
    [Godot.IgnoreMember]
    private void ValidateEnterPastMovementPublicationRom()
    {
        foreach(bool batched in new[]{false,true})
        { ReinitializeGameplayForValidation();ValidateEnterPastEventCore(true,batched); }
    }
    [Godot.IgnoreMember]
    private void ValidateEnterPastEventCore(bool nativeMovement, bool batched=false)
    {
        void StepRoomEventFrames(int frames)
        {
            StepGameplayUpdates(frames,Vector2.Zero,batched:batched);
        }
        ValidateTimeTravelCommandImports();
        _saveData.SetGlobalFlag(
            AgesGlobalFlag.EnterPastCutsceneDone,
            value: false);
        ScriptMovementPublicationTrace? motion=nativeMovement?new(_runtimeState,source=>
        {
            if(source.SourceLine is not (2755 or 2756 or 2757 or 2759 or 2761))return null;
            var owner=_roomEvents.Get<EnterPastEvent>();
            return (source.SourceLine==2759?0x14:0x28,source.SourceLine==2756?8:0x10,
                SomariaPrivate<NpcCharacter>(owner,"_villager").Position);
        }):null;
        _enterPastCommandTrace = new ValidationCutsceneTrace{Forward=motion};
        _roomEvents.CommandTraceSink = _enterPastCommandTrace;
        LoadValidationRoom(0, 0x39);
        TimePortal portal = _entities.Entities<TimePortal>().Single();
        FailIf(
            !_currentRoom.ReplaceMetatile(
                portal.Position, 0x3a, 0xd7, (long)_animationTicks),
            "Could not reveal the first-past validation portal at 0:39/$22.");
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(!portal.Active, "The first-past validation portal did not activate.");
        _player.WarpTo(portal.Position, recordSafe: false);
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        int transitionFrames = 0;
        while (IsTransitioning && transitionFrames++ < 600)
            UpdateRoomWarpTransition(1.0 / 60.0);
        FailIf(
            IsTransitioning || transitionFrames >= 600 ||
            _rooms.ActiveGroup != 1 || _rooms.CurrentRoom.Id != 0x39,
            "The standalone first-past fixture did not complete the " +
            $"0:39 -> 1:39 time warp in {transitionFrames} updates.");

        EnterPastEvent enterPast = _roomEvents.Get<EnterPastEvent>();
        EnterPastEventRecord record = enterPast.Record;
        var commands = new EnterPastEventDatabase().Commands;
        var textCommand = (CutsceneShowTextCommand)commands[6];
        var downCommand = (CutsceneMoveCommand)commands[9];
        var rightCommand = (CutsceneMoveCommand)commands[10];
        NpcCharacter villager = _npcNodes.Find(npc =>
            npc.Record.Id == record.InteractionId && npc.Record.SubId == record.SubId) ??
            throw new InvalidOperationException(
                "Room 1:39 did not create INTERAC_MALE_VILLAGER $3a:$0d.");

        FailIf(
            _activeGroup != record.Group || _currentRoom.Id != record.Room ||
            record.GlobalFlag != AgesGlobalFlag.EnterPastCutsceneDone ||
            !enterPast.HasState || enterPast.Completed ||
            ValidationEnterPastState.Stage(enterPast) != EnterPastEventStage.PreJumpWait ||
            enterPast.Counter != 36 ||
            villager.Position != new Vector2(0x18, 0x28) || !villager.Active ||
            _player.NativeCutsceneControlled || _runtimeState.ReadField("wDisabledObjects") != 0x81 ||
            _runtimeState.ReadField("wMenuDisabled") != 0x80,
            "The portal handoff did not preserve the imported first-arrival actor, " +
            $"script values, initial position, or wait overlap (counter={enterPast.Counter}, XY={villager.Position}, objects=${_runtimeState.ReadField("wDisabledObjects"):x2}, menu=${_runtimeState.ReadField("wMenuDisabled"):x2}, control={_player.NativeCutsceneControlled}).");

        _sound.ClearPlayRequestAudit();
        StepRoomEventFrames(36 - 1);
        FailIf(
            enterPast.Counter != 1 || ValidationEnterPastState.Stage(enterPast) != EnterPastEventStage.PreJumpWait ||
            enterPast.ZFixed != 0 || _sound.PlayRequestsFor(SoundId.SndJump) != 0,
            "The remaining pre-jump wait ended early after the time-warp arrival.");
        StepRoomEventFrames(1);
        FailIf(
            ValidationEnterPastState.Stage(enterPast) != EnterPastEventStage.BeginJump ||
            _sound.PlayRequestsFor(SoundId.SndJump) != 0,
            "wait 40 did not return to jumpAndWaitUntilLanded on its zero update.");
        StepRoomEventFrames(1);
        FailIf(
            ValidationEnterPastState.Stage(enterPast) != EnterPastEventStage.Jump ||
            enterPast.ZFixed != -0x200 || villager.ScriptDrawOffset.Y != -2 ||
            _sound.PlayRequestsFor(SoundId.SndJump) != 1,
            "beginJump did not apply speedZ -$0200 and SND_JUMP $53 on its own update.");
        StepRoomEventFrames(21);
        FailIf(
            enterPast.ZFixed != -0xb0 || villager.ScriptDrawOffset.Y != -1,
            "The villager jump diverged before its 23rd $30-gravity update.");
        StepRoomEventFrames(1);
        FailIf(
            ValidationEnterPastState.Stage(enterPast) != EnterPastEventStage.InstallPostJumpWait ||
            enterPast.ZFixed != 0 || villager.ScriptDrawOffset != Vector2.Zero,
            "The villager did not land on the 23rd gravity update.");

        StepRoomEventFrames(1);
        StepRoomEventFrames(30 - 1);
        FailIf(enterPast.Counter != 1 || _dialogue.IsOpen, "The post-jump wait ended early.");
        StepRoomEventFrames(1);
        const string expectedText =
            "Another one?!?\nFirst, that guy\nwith the weird\nhat appears,\nthen you...\n" +
            "Ever since that\ngirl Nayru came,\nthere's been all\nsorts o' weird\ngoings on!";
        FailIf(
            !_dialogue.IsOpen || _dialogue.CurrentMessage != expectedText ||
            !textCommand.Message.Contains("\\stop", StringComparison.Ordinal) ||
            !textCommand.Message.Contains("\\col(3)Nayru\\col(0)", StringComparison.Ordinal),
            "TX_1622 did not retain its stop command, blue Nayru span, and exact text.");

        _dialogue.Close();
        StepRoomEventFrames(1);
        FailIf(
            ValidationEnterPastState.Stage(enterPast) != EnterPastEventStage.PostTextWait ||
            enterPast.Counter != 30,
            "The script did not install its post-text wait on the first update after closing TX_1622.");
        StepRoomEventFrames(30 - 1);
        FailIf(
            enterPast.Counter != 1 || villager.Position != new Vector2(0x18, 0x28),
            "The post-text wait or stationary position ended early.");
        StepRoomEventFrames(1);
        FailIf(
            ValidationEnterPastState.Stage(enterPast) != EnterPastEventStage.StartFirstDown,
            "setspeed SPEED_100 lost its script-command update.");

        StepRoomEventFrames(1);
        FailIf(
            ValidationEnterPastState.Stage(enterPast) != EnterPastEventStage.FirstDown ||
            enterPast.Counter != 0x11 ||
            villager.CurrentScriptAnimationSource != downCommand.EncodedAnimation,
            "movedown $11 did not install its counter and down animation.");
        StepRoomEventFrames(6);
        FailIf(
            villager.Position != new Vector2(0x18, 0x2e) ||
            enterPast.Counter != 0x0b || villager.CurrentAnimationFrame != 0,
            "The first SPEED_100 leg or doubled animation cadence diverged before update 7.");
        StepRoomEventFrames(1);
        FailIf(
            villager.Position != new Vector2(0x18, 0x2f) ||
            enterPast.Counter != 0x0a || villager.CurrentAnimationFrame != 1,
            "interactionAnimateBasedOnSpeed did not advance twice at SPEED_100.");
        StepRoomEventFrames(9);
        FailIf(
            villager.Position != new Vector2(0x18, 0x38) || enterPast.Counter != 1,
            "movedown $11 did not move exactly 16 pixels.");
        StepRoomEventFrames(1);
        FailIf(
            ValidationEnterPastState.Stage(enterPast) != EnterPastEventStage.FirstDown ||
            enterPast.CurrentCommandIndex != 10 || enterPast.CurrentCommandUpdates != 0 ||
            enterPast.Counter != 0 ||
            villager.CurrentScriptAnimationSource != downCommand.EncodedAnimation,
            "movedown $11's counter2-zero update incorrectly dispatched moveright.");
        StepRoomEventFrames(1);
        FailIf(
            ValidationEnterPastState.Stage(enterPast) != EnterPastEventStage.Right ||
            enterPast.Counter != 0x11 ||
            villager.CurrentScriptAnimationSource != rightCommand.EncodedAnimation,
            "moveright $11 did not start on the update after counter2 reached zero.");
        StepRoomEventFrames(0x11 - 1);
        FailIf(
            villager.Position != new Vector2(0x28, 0x38) || enterPast.Counter != 1,
            "moveright $11 did not move exactly 16 pixels.");
        StepRoomEventFrames(1);
        FailIf(
            ValidationEnterPastState.Stage(enterPast) != EnterPastEventStage.Right ||
            enterPast.CurrentCommandIndex != 11 || enterPast.CurrentCommandUpdates != 0 ||
            enterPast.Counter != 0 ||
            villager.CurrentScriptAnimationSource != rightCommand.EncodedAnimation,
            "moveright $11's counter2-zero update incorrectly dispatched movedown.");
        StepRoomEventFrames(1);
        FailIf(
            ValidationEnterPastState.Stage(enterPast) != EnterPastEventStage.SecondDown ||
            enterPast.Counter != 0x09 ||
            villager.CurrentScriptAnimationSource != downCommand.EncodedAnimation,
            "movedown $09 did not start on the update after counter2 reached zero.");
        StepRoomEventFrames(0x09 - 1);
        FailIf(
            villager.Position != new Vector2(0x28, 0x40) || enterPast.Counter != 1,
            "movedown $09 did not move exactly eight pixels.");
        StepRoomEventFrames(1);
        FailIf(
            ValidationEnterPastState.Stage(enterPast) != EnterPastEventStage.StartSlowDown ||
            enterPast.CurrentCommandIndex != 12 || enterPast.CurrentCommandUpdates != 0 ||
            enterPast.Counter != 0,
            "movedown $09's counter2-zero update incorrectly dispatched SPEED_080.");
        StepRoomEventFrames(1);
        FailIf(
            ValidationEnterPastState.Stage(enterPast) != EnterPastEventStage.StartSlowDown ||
            enterPast.CurrentCommandIndex != 13 || enterPast.CurrentCommandUpdates != 0,
            "setspeed SPEED_080 lost its script-command update.");
        StepRoomEventFrames(1);
        FailIf(
            ValidationEnterPastState.Stage(enterPast) != EnterPastEventStage.SlowDown ||
            enterPast.Counter != 0x21,
            "applyspeed $21 lost its script-command update.");
        StepRoomEventFrames(0x21 - 1);
        FailIf(
            villager.Position != new Vector2(0x28, 0x50) || enterPast.Counter != 1,
            "SPEED_080 applyspeed $21 did not move exactly 16 pixels.");
        StepRoomEventFrames(1);
        FailIf(
            ValidationEnterPastState.Stage(enterPast) != EnterPastEventStage.StartFinalDown ||
            enterPast.CurrentCommandIndex != 14 || enterPast.CurrentCommandUpdates != 0 ||
            enterPast.Counter != 0,
            "applyspeed $21's counter2-zero update incorrectly dispatched SPEED_100.");
        StepRoomEventFrames(1);
        FailIf(
            ValidationEnterPastState.Stage(enterPast) != EnterPastEventStage.StartFinalDown ||
            enterPast.CurrentCommandIndex != 15 || enterPast.CurrentCommandUpdates != 0,
            "The final SPEED_100 command lost its own update.");
        StepRoomEventFrames(1);
        FailIf(
            ValidationEnterPastState.Stage(enterPast) != EnterPastEventStage.FinalDown ||
            enterPast.Counter != 0x39,
            "The final applyspeed $39 lost its command update.");
        StepRoomEventFrames(0x39 - 1);
        FailIf(
            villager.Position != new Vector2(0x28, 0x88) || enterPast.Counter != 1 ||
            enterPast.Completed || !villager.Active,
            "The final SPEED_100 applyspeed $39 path did not cover 56 pixels.");
        StepRoomEventFrames(1);
        FailIf(
            !enterPast.HasState || enterPast.Completed || !villager.Active ||
            enterPast.CurrentCommandIndex != 16 || enterPast.CurrentCommandUpdates != 0 ||
            enterPast.Counter != 0 || _player.NativeCutsceneControlled ||
            _runtimeState.ReadField("wDisabledObjects") != 0x81 || _runtimeState.ReadField("wMenuDisabled") != 0x80,
            "applyspeed $39's counter2-zero update incorrectly completed the script.");
        StepRoomEventFrames(1);
        FailIf(
            enterPast.HasState || !enterPast.Completed || villager.Active ||
            _player.CutsceneControlled ||
            !_saveData.HasGlobalFlag(AgesGlobalFlag.EnterPastCutsceneDone) ||
            _sound.PlayRequestsFor(SoundId.SndJump) != 1,
            "The first-past-arrival script did not set flag $41, delete the villager, and restore input.");

        LoadValidationRoom(record.Group, record.Room);
        var completedVillager = _entities.EntityAdapters<NativeEventScriptNpcRoomEntity>()
            .SingleOrDefault(entity => entity.Npc.Record.Id == record.InteractionId &&
                entity.Npc.Record.SubId == record.SubId);
        FailIf(completedVillager is not { NativeInitializationPending: true },
            "Completed villager must still allocate before its state-zero script predicate.");
        StepRoomEventFrames(1);
        FailIf(_entities.EntityAdapters<NativeEventScriptNpcRoomEntity>().Any(entity =>
            entity.Npc.Record.Id == record.InteractionId && entity.Npc.Record.SubId == record.SubId) ||
            enterPast.HasState || _player.CutsceneControlled,
            "villagerSubid0dScript did not redirect to stubScript and delete on re-entry.");

        ValidationCutsceneTrace commandTrace = _enterPastCommandTrace ??
            throw new InvalidOperationException(
                "The first-past-arrival command trace was not installed before time-warp arrival.");
        // The shared trace also receives independently running NPC scripts.
        var villagerEntries = commandTrace.Entries
            .Where(entry => entry.Source.Script == "villagerSubid0dScript").ToArray();
        CutsceneCommandTraceEntry[] starts = villagerEntries
            .Where(entry => entry.Phase == CutsceneCommandTracePhase.Started)
            .ToArray();
        string[] expectedOpcodes =
        {
            "setdisabledobjects", "wait", "disableinput", "wait", "jump",
            "wait", "showtext", "wait", "setspeed", "move", "move", "move",
            "setspeed", "applyspeed", "setspeed", "applyspeed",
            "setglobalflag", "enableinput", "scriptend"
        };
        FailIf(
            starts.Length != expectedOpcodes.Length ||
            starts.Where((entry, index) =>
                entry.Source.Label != "villagerSubid0dScript" ||
                entry.Source.CommandIndex != index ||
                entry.Source.Opcode != expectedOpcodes[index] ||
                entry.Source.SourceLine <= 0 ||
                (index > 0 && entry.Source.SourceLine <= starts[index - 1].Source.SourceLine))
            .Any(),
            "The imported first-past-arrival trace lost source lines, command order, " +
            "or typed opcodes.");

        int CompletedUpdate(int commandIndex) => villagerEntries.Single(entry =>
            entry.Source.CommandIndex == commandIndex &&
            entry.Phase == CutsceneCommandTracePhase.Completed).ScriptUpdate;
        FailIf(
            starts[3].ScriptUpdate != starts[2].ScriptUpdate ||
            starts[6].ScriptUpdate != CompletedUpdate(5) ||
            starts[10].ScriptUpdate != CompletedUpdate(9) + 1 ||
            starts[11].ScriptUpdate != CompletedUpdate(10) + 1 ||
            starts[12].ScriptUpdate != CompletedUpdate(11) + 1 ||
            starts[13].ScriptUpdate != starts[12].ScriptUpdate + 1 ||
            starts[14].ScriptUpdate != CompletedUpdate(13) + 1 ||
            starts[15].ScriptUpdate != starts[14].ScriptUpdate + 1 ||
            starts[16].ScriptUpdate != CompletedUpdate(15) + 1 ||
            starts[17].ScriptUpdate != starts[16].ScriptUpdate ||
            starts[18].ScriptUpdate != starts[16].ScriptUpdate,
            "villagerSubid0dScript did not preserve carry-through commands, " +
            "counter2 zero-update yields, or the final same-update completion chain.");
        _roomEvents.CommandTraceSink = null;
        _enterPastCommandTrace = null;
        FailIf(motion is not null&&(motion.MotionVisits!=128||motion.Visited.Count!=5),
            "First-past villager must publish all16+16+8+32+56 source moves across five commands.");

        GD.Print("Validated room 1:39's first time-portal arrival: transition-overlapped " +
            "100/40 waits, -$0200/$30 jump and SND_JUMP, TX_1622 controls, 30/30 waits, " +
            "$11/$11/$09/$21/$39 movement counters, SPEED_100/SPEED_080 animation cadence, " +
            "counter2 zero-update command boundaries, exact $18,$28 -> $28,$88 path, " +
            "imported source trace, input gating, deletion, and persistent flag $41.");
    }

    [Godot.IgnoreMember]
    private void ValidateImpaIntroEncounter()
    {
        ImpaIntroEvent impaEvent = _roomEvents.Get<ImpaIntroEvent>();
        NayruIntroEvent nayruIntro = _roomEvents.Get<NayruIntroEvent>();
        ValidationCutsceneTrace encounterTrace = new ValidationCutsceneTrace();
        _roomEvents.CommandTraceSink = encounterTrace;
        _saveData.SetGlobalFlag(AgesGlobalFlag.PregameIntroDone);
        _saveData.SetGlobalFlag(GlobalFlag.IntroDone, value: false);
        _sound.PlaySound(SoundId.SndCtrlStopMusic);
        _sound.ClearPlayRequestAudit();
        _saveData.SetRoomFlag(0, 0x7a, OracleSaveData.RoomFlag40, value: false);
        _saveData.SetRoomFlag(0, 0x6a, OracleSaveData.RoomFlag40, value: false);
        LoadValidationRoom(0, 0x7a);
        FailIf(
            _sound.ActiveMusic != 0,
            "The playable intro did not suppress ordinary room music before meeting Impa.");
        _player.WarpTo(new Vector2(0x38, 0x07));
        _player.Face(Vector2I.Up);
        FailIf(
            !impaEvent.HelpWaitingAtEdge || _roomEvents.Active,
            "Room 0:7a did not arm INTERAC_MISCELLANEOUS_1 $6b:$00.");
        Godot.Input.ActionPress("move_up");
        _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
        Godot.Input.ActionRelease("move_up");
        FailIf(_dialogue.IsOpen, "Impa's help text triggered before Link's Y coordinate was below $07.");

        _player.WarpTo(new Vector2(0x38, 0x06));
        int observedHelpMask = -1;
        bool observedHelpText = false;
        var probe = new NativeCategoryProbe(NativeObjectPool.Interaction, () =>
        {
            observedHelpMask = _runtimeState.ReadField("wDisabledObjects");
            observedHelpText = _dialogue.IsOpen;
        });
        var help = _entities.EntityAdapters<NativeLogicOnlyRoomEntity>().Single(actor => actor.Npc.Record.Id == 0x6b);
        int helpSlot = _entities.InteractionSlots.RequireIndex(help);
        int later = Enumerable.Range(helpSlot + 1, 15 - helpSlot).First(i => _entities.InteractionSlots.At(i) is null);
        _entities.InteractionSlots.Bind(probe, later);
        _entities.AddEntity(probe);
        Godot.Input.ActionPress("move_up");
        _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
        Godot.Input.ActionRelease("move_up");
        FailIf(observedHelpMask != 1 || !observedHelpText,
            "A later physical interaction must observe the help controller's mask and text on the trigger visit.");
        _entities.RetireEntity(probe);
        FailIf(
            !_dialogue.IsOpen || _dialogue.CurrentMessage != "HELLLLP!!!" ||
            _dialogue.Position.Y != 96 || _player.CutsceneControlled || !impaEvent.DisablesLink ||
            impaEvent.Counter != 30 ||
            _saveData.HasRoomFlag(0, 0x7a, OracleSaveData.RoomFlag40),
            "Room 0:7a did not show fixed-bottom TX_0100 and install its 30-update counter.");
        _dialogue.Close();
        StepRoomEventFrames(29);
        FailIf(
            impaEvent.Counter != 1 ||
            _saveData.HasRoomFlag(0, 0x7a, OracleSaveData.RoomFlag40),
            "INTERAC_MISCELLANEOUS_1 $6b:$00 ended its post-text counter early.");
        StepRoomEventFrames(1);
        FailIf(
            impaEvent.Counter != 8 ||
            impaEvent.DisablesLink || _player.NativeCutsceneControlled ||
            !_saveData.HasRoomFlag(0, 0x7a, OracleSaveData.RoomFlag40),
            "Room 0:7a did not set room flag $40 and install eight BTN_UP updates.");
        StepRoomEventFrames(1);
        FailIf(
            !_transitions.ScrollActive || _activeGroup != 0 || _currentRoom.Id != 0x6a,
            "The simulated Up input did not begin the 0:7a -> 0:6a scroll.");
        int impaScrollFrames = FinishActiveScrollingTransitionWithRoomEventsForValidation();
        FailIf(
            impaScrollFrames != 41,
            $"The 0:7a -> 0:6a vertical scroll took {impaScrollFrames} updates, expected 39 scroll updates plus two object graphics continuations.");
        StepRoomEventFrames(1);

        NpcCharacter impa = impaEvent.Actor!;
        System.Collections.Generic.IReadOnlyList<NpcCharacter> octoroks =
            impaEvent.FakeOctoroks;
        Color possessedHighlight = new(0x12 / 31.0f, 0x1a / 31.0f, 0x1f / 31.0f);
        FailIf(
            impa is null || !_roomEvents.Active || impa.Position != new Vector2(0x48, 0x38) ||
            octoroks.Count != 3 ||
            octoroks[0].Position != new Vector2(0x48, 0x18) ||
            octoroks[1].Position != new Vector2(0x38, 0x38) ||
            octoroks[2].Position != new Vector2(0x58, 0x38) ||
            octoroks.Any(actor => actor.NativeDrawFlags != 0x82) ||
            !impa.CurrentAnimationUsesColor(possessedHighlight),
            "Room 0:6a did not create possessed Impa and objectData.impaOctoroks " +
            $"with their original positions and PALH_97 palette 7 (impa={impa?.Position}, " +
            $"active={_roomEvents.Active}, octoroks={octoroks.Count}, " +
            $"positions={string.Join(',', octoroks.Select(actor => actor.Position))}, " +
            $"visible={string.Join(',', octoroks.Select(actor => actor.NativeDrawFlags?.ToString("x2")))}, " +
            $"highlight={impa?.CurrentAnimationUsesColor(possessedHighlight)}).");

        Vector2 linkStart = _player.Position;
        FailIf(
            linkStart != new Vector2(0x38, 0x76),
            $"0:7a -> 0:6a placed Link at {linkStart}, expected $76/$38.");
        FailIf(
            !_player.CutsceneControlled || impaEvent.Counter != 81 ||
            _sound.ActiveMusic != SoundId.MusFairyFountain ||
            _sound.MusicVolume != 3 ||
            _player.Position != linkStart || _player.FacingVector != Vector2I.Up,
            "linkCutscene1 did not advance its $78 counter through 38 scroll updates and " +
            "the first ordinary update with MUS_FAIRY_FOUNTAIN at volume 3.");
        StepRoomEventFrames(80);
        FailIf(
            impaEvent.Counter != 1 || _player.Position != linkStart,
            "Link's initial 120-update wait ended early in room 0:6a.");
        StepRoomEventFrames(1);
        StepRoomEventFrames(15);
        FailIf(
            _player.Position != new Vector2(0x47, 0x76) ||
            _player.FacingVector != Vector2I.Up || _runtimeState.ReadWramByte(0xd030) != 1,
            "Link must approach center X=$48 at SPEED_100 with native direction $00 and animation mode $01.");
        StepRoomEventFrames(1);
        StepRoomEventFrames(1);
        FailIf(
            impaEvent.Counter != 4 || _player.Position != new Vector2(0x48, 0x76),
            "Link did not install the four-update center wait at X=$48.");
        StepRoomEventFrames(3);
        FailIf(
            impaEvent.Counter != 1 || _player.Position.Y != 0x76,
            "Link's four-update center wait ended early.");
        StepRoomEventFrames(1);
        StepRoomEventFrames(45);
        FailIf(
            impaEvent.Counter != 1 || _player.Position != new Vector2(0x48, 0x49),
            "Link's $2e-update upward approach ended early.");
        StepRoomEventFrames(1);
        FailIf(
            _player.Position != new Vector2(0x48, 0x48) ||
            _sound.LastPlayRequestForValidation() != SoundId.SndClink ||
            _sound.PlayRequestsFor(SoundId.SndClink) != 1,
            "Link did not finish exactly 46 pixels above his entry point and play SND_CLINK.");

        FailIf(
            impaEvent.Counter != 0 || impaEvent.EncounterCommandIndex != 1,
            "impaScript0 did not preserve checkmemoryeq's successful one-update yield.");
        StepRoomEventFrames(1);
        FailIf(
            impaEvent.Counter != 210 || impaEvent.EncounterCommandIndex != 1,
            "impaScript0 did not install its 210-update wait after the cfd0 gate.");
        Vector2[] fakeStarts =
        {
            new(0x48, 0x18), new(0x38, 0x38), new(0x58, 0x38)
        };
        StepRoomEventFrames(18);
        FailIf(
            octoroks[0].Position != fakeStarts[0] ||
            octoroks[1].Position != fakeStarts[1] ||
            octoroks[2].Position != fakeStarts[2],
            "A fake Octorok left before its original $14 signal wait.");
        StepRoomEventFrames(1);
        StepRoomEventFrames(59);
        FailIf(
            octoroks[1].Position != fakeStarts[1],
            "Fake Octorok var03=$01 moved during its $3c flee delay.");
        StepRoomEventFrames(1);
        FailIf(
            octoroks[1].Position != fakeStarts[1] ||
            _sound.LastPlayRequestForValidation() != SoundId.SndThrow ||
            _sound.PlayRequestsFor(SoundId.SndThrow) != 1,
            "Fake Octorok var03=$01 did not play SND_THROW on its stationary substate update.");
        StepRoomEventFrames(1);
        FailIf(
            octoroks[1].Position != fakeStarts[1] + Vector2.Left * 3,
            "Fake Octorok var03=$01 did not flee left at SPEED_300 after $14+$3c updates.");

        StepRoomEventFrames(129);
        FailIf(_dialogue.IsOpen || impaEvent.Counter != 1, "Impa's 210-update post-signal wait ended early.");
        StepRoomEventFrames(1);
        FailIf(
            !_dialogue.IsOpen || _dialogue.Position.Y != 24 ||
            _dialogue.SourceTextId != 0x0102 ||
            !_dialogue.CurrentMessage.StartsWith("That was\nfrightening!") ||
            !_dialogue.CurrentMessage.EndsWith("with you nearby.") ||
            octoroks[0].Active || octoroks[1].Active || octoroks[2].Active ||
            _sound.PlayRequestsFor(SoundId.SndThrow) != 3,
            "TX_0102, automatic TX_0101 call, textbox placement, fake-Octorok cleanup, " +
            "or the three staggered SND_THROW calls diverged.");

        _dialogue.Close();
        StepRoomEventFrames(1);
        StepRoomEventFrames(29);
        FailIf(
            impaEvent.Counter != 1 || impa!.Position != new Vector2(0x48, 0x38),
            "Impa's 30-update post-text wait ended early.");
        StepRoomEventFrames(1);
        FailIf(
            impaEvent.Counter != 0 || impaEvent.EncounterCommandIndex != 5,
            "Impa's post-text wait did not carry through setspeed on its completion update.");
        StepRoomEventFrames(1);
        FailIf(
            impa.Position != new Vector2(0x48, 0x38) || impaEvent.Counter != 32,
            "Impa moved during the setspeed/movedown script-command updates.");
        StepRoomEventFrames(30);
        FailIf(
            impaEvent.Counter != 2 || impa.Position != new Vector2(0x48, 0x47),
            "Impa did not apply SPEED_080 through the high-coordinate byte for 30 updates.");
        StepRoomEventFrames(1);
        FailIf(
            impaEvent.Counter != 1 || impa.Position != new Vector2(0x48, 0x47),
            "movedown $20 did not retain its final half-pixel fraction.");
        StepRoomEventFrames(1);
        FailIf(
            _saveData.HasRoomFlag(0, 0x6a, OracleSaveData.RoomFlag40),
            "Impa set room flag $40 before counter2 reached zero.");
        StepRoomEventFrames(1);
        FailIf(
            !_roomEvents.Active || impaEvent.Following ||
            !_player.CutsceneControlled || impa.Position == _player.Position ||
            !_saveData.HasRoomFlag(0, 0x6a, OracleSaveData.RoomFlag40),
            "scriptCmd_orRoomFlags did not set room flag $40 and yield before scriptend.");
        StepRoomEventFrames(1);
        Vector2 followStart = _player.Position;
        FailIf(
            _roomEvents.Active || !impaEvent.Following || _player.CutsceneControlled ||
            impa.Position != followStart || impa.FacingVector != Vector2I.Up ||
            !_saveData.HasRoomFlag(0, 0x6a, OracleSaveData.RoomFlag40),
            "Impa did not set room flag $40, restore Link, and initialize the follower at Link's position.");

        Vector2I[] impaDirections =
        {
            Vector2I.Up, Vector2I.Right, Vector2I.Down, Vector2I.Left
        };
        var impaAnimationHashes = new HashSet<ulong>();
        foreach (Vector2I direction in impaDirections)
        {
            impa.SetFacingDirection(direction);
            FailIf(
                impa.CurrentAnimationOpaquePixels == 0 ||
                !impaAnimationHashes.Add(impa.CurrentAnimationPixelHash),
                $"Impa animation ${Array.IndexOf(impaDirections, direction):x2} " +
                "was empty or reused another directional sprite.");
        }
        impa.SetFacingDirection(Vector2I.Up);

        for (int update = 1; update <= 16; update++)
        {
            _player.WarpTo(followStart + Vector2.Right * update);
            _player.Face(Vector2I.Right);
            StepRoomEventFrames(1);
        }
        FailIf(impa.Position != followStart, "Impa advanced before the 16-entry Link path delay elapsed.");
        _player.WarpTo(followStart + Vector2.Right * 17);
        StepRoomEventFrames(1);
        FailIf(
            impa.Position != followStart + Vector2.Right || impa.FacingVector != Vector2I.Up,
            "The post-interaction follower pass did not move Impa while retaining " +
            "the animation selected by the preceding interaction update.");

        for (int update = 18; update <= 82; update++)
        {
            _player.WarpTo(followStart + Vector2.Right * update);
            StepRoomEventFrames(1);
            FailIf(impa.FacingVector != Vector2I.Right,
                "Impa's next interaction update did not select the delayed right-facing animation.");
        }
        FailIf(
            _player.Position.X != 0x9a ||
            impa.Position != _player.Position + Vector2.Left * 16,
            "Impa's path was not primed at the right screen edge before scrolling.");

        int followerSlot = _entities.InteractionSlot(impa);
        Vector2 priorPosition = impa.Position;
        int priorAnimationCounter = impa.CurrentAnimationCounter;
        ulong priorAnimationPixels = impa.CurrentAnimationPixelHash;
        _transitions.BeginValidationScroll(_player, Vector2I.Right, 0x6b);
        NpcCharacter? incomingImpa = impaEvent.Actor;
        FailIf(
            incomingImpa is null || incomingImpa != impa ||
            _entities.InteractionSlot(incomingImpa) != followerSlot ||
            incomingImpa.Position != priorPosition + Vector2.Left * 160 ||
            !incomingImpa.Visible || incomingImpa.CurrentAnimationCounter != priorAnimationCounter ||
            incomingImpa.CurrentAnimationPixelHash != priorAnimationPixels ||
            incomingImpa.Position + incomingImpa.TransitionDrawOffset != priorPosition ||
            !impaEvent.Following,
            "Following Impa must retain the exact sprite, animation and physical slot into room 0:6b.");
        for (int frame = 0; frame < 48; frame++)
        {
            StepHostGameplayUpdates(1, Vector2.Zero);
            // The native path is verified per update by ValidateImpaFollowerScroll.
            // Here the retained presentation must project its logical bytes
            // into the incoming room, not trail Link at a fabricated distance.
            Vector2 expectedImpa = OracleObjectMath.ToPixelPosition(impaEvent.PreciseActorPosition)
                + Vector2.Left * 160;
            bool outgoingImpaVisible = _entities.OutgoingEntities<NpcCharacter>().Any(npc =>
                npc.Record.Id == 0x31 && npc.Record.SubId == 0x00 && npc.Active);
            FailIf(
                _transitions.ScrollActive &&
                (incomingImpa.Position != expectedImpa || outgoingImpaVisible),
                $"Always-update Impa fell behind on right-scroll update {frame + 1}: " +
                $"expected {expectedImpa}, got {incomingImpa.Position}, " +
                $"outgoing visible={outgoingImpaVisible}.");
        }
        FailIf(IsTransitioning, "The Impa right scroll did not finish in 48 updates.");
        FailIf(
            incomingImpa.Position != _player.Position + Vector2.Left * 16,
            "resetFollowingLinkObjectPosition did not place Impa 16 pixels behind " +
            $"Link after the right scroll (Link={_player.Position}, Impa={incomingImpa.Position}).");
        StepRoomEventFrames(1);
        FailIf(
            incomingImpa.Position != _player.Position + Vector2.Left * 16 ||
            incomingImpa.FacingVector != Vector2I.Right,
            "The rebuilt path did not retain Impa at the left edge facing right on its first update.");

        _player.Face(Vector2I.Left);
        for (int x = 0x16; x >= 0x06; x--)
        {
            _player.WarpTo(new Vector2(x, _player.Position.Y));
            StepRoomEventFrames(1);
        }
        FailIf(
            incomingImpa.Position != _player.Position + Vector2.Right * 16 ||
            incomingImpa.FacingVector != Vector2I.Right,
            "Impa's post-interaction path did not reach the left edge before its animation changes.");
        StepRoomEventFrames(1);
        FailIf(incomingImpa.FacingVector != Vector2I.Left,
            "Impa did not turn left on the next interaction pass.");

        priorPosition = incomingImpa.Position;
        priorAnimationCounter = incomingImpa.CurrentAnimationCounter;
        priorAnimationPixels = incomingImpa.CurrentAnimationPixelHash;
        _transitions.BeginValidationScroll(_player, Vector2I.Left, 0x6a);
        _entities.AdvanceEntityFrames(FixedUpdateClock.UpdateDelta, _player);
        List<NpcCharacter> returningImpas = _npcNodes.Where(npc =>
            npc.Record.Id == 0x31 && npc.Record.SubId == 0x00).ToList();
        NpcCharacter? returningFollower = impaEvent.Actor;
        FailIf(
            returningImpas.Count != 1 || returningFollower is null || returningFollower != incomingImpa ||
            _entities.InteractionSlot(returningFollower) != followerSlot ||
            !returningFollower.Visible || returningFollower.CurrentAnimationCounter != priorAnimationCounter ||
            returningFollower.CurrentAnimationPixelHash != priorAnimationPixels ||
            returningFollower.Position + returningFollower.TransitionDrawOffset != priorPosition ||
            !returningFollower.Active || returningImpas.Count(npc => npc.Active) != 1 ||
            !impaEvent.Following,
            "Returning to room 0:6a must delete completed placed Impa in state0 and retain the follower slot.");
        for (int frame = 0; frame < 49; frame++)
        {
            StepHostGameplayUpdates(1, Vector2.Zero);
            Vector2 expectedImpa = OracleObjectMath.ToPixelPosition(impaEvent.PreciseActorPosition)
                + Vector2.Right * 160;
            bool outgoingImpaVisible = _entities.OutgoingEntities<NpcCharacter>().Any(npc =>
                npc.Record.Id == 0x31 && npc.Record.SubId == 0x00 && npc.Active);
            FailIf(
                _transitions.ScrollActive &&
                (returningFollower.Position != expectedImpa || outgoingImpaVisible),
                $"Always-update Impa fell behind on left-scroll update {frame + 1}: " +
                $"expected {expectedImpa}, got {returningFollower.Position}, " +
                $"outgoing visible={outgoingImpaVisible}.");
        }
        FailIf(IsTransitioning, "The Impa left scroll did not finish in 49 updates.");
        FailIf(
            returningFollower.Position != _player.Position + Vector2.Right * 16,
            "resetFollowingLinkObjectPosition did not place Impa 16 pixels behind " +
            $"Link after the left scroll (Link={_player.Position}, Impa={returningFollower.Position}).");
        StepRoomEventFrames(1);
        FailIf(
            returningFollower.Position != _player.Position + Vector2.Right * 16 ||
            returningFollower.FacingVector != Vector2I.Left,
            "The rebuilt path did not retain Impa at the right edge facing left on its first update.");

        _saveData.SetGlobalFlag(GlobalFlag.IntroDone, value: false);
        _saveData.SetRoomFlag(0, 0x39, OracleSaveData.RoomFlag40, value: false);
        _saveData.SetRoomFlag(0, 0x39, OracleSaveData.RoomFlag80, value: false);
        // approach from the actual south route, letting each room's placed objects
        // retire before the gathering controller allocates its seven children.
        foreach (var (direction, destination) in new[] {
            (Vector2I.Up, 0x5a), (Vector2I.Left, 0x59), (Vector2I.Up, 0x49) })
        {
            _transitions.BeginValidationScroll(_player, direction, destination);
            FinishActiveScrollingTransitionWithRoomEventsForValidation();
        }
        _transitions.BeginValidationScroll(_player, Vector2I.Up, 0x39);
        NpcCharacter? gatheringFollower = impaEvent.Actor;
        FailIf(
            gatheringFollower is null || !impaEvent.Following ||
            nayruIntro.ActorRegistry.Count != 0 || _roomEvents.Active ||
            !_entities.EntityAdapters<NativeLogicOnlyRoomEntity>().Any(entity => entity.Npc.Record.Id == AgesInteractionId.Miscellaneous1 && entity.Npc.Record.SubId == 1),
            "Room 0:39 must place its gathering controller before allocating the audience.");
        FinishActiveScrollingTransitionWithRoomEventsForValidation();
        for (int visit = 0; visit < 20 && (nayruIntro.ActorRegistry.Count != 7 || _gameplaySession!.ObjectPassSuspended); visit++)
            StepHostGameplayUpdates(1, Vector2.Zero);
        FailIf(
            gatheringFollower.Position != _player.Position + Vector2.Down * 16 ||
            nayruIntro.ActorRegistry.Count != 7 || nayruIntro.ActorRegistry.Values.Any(actor => !actor.Active),
            ($"The complete Nayru gathering or following Impa did not survive the incoming room scroll: Link={_player.Position}, Impa={gatheringFollower.Position}, audience={nayruIntro.ActorRegistry.Count}, visible={nayruIntro.ActorRegistry.Values.Count(actor => actor.Active)}."));

        _transitions.BeginValidationScroll(_player, Vector2I.Down, 0x49);
        List<NpcCharacter> outgoingGathering = _entities.OutgoingEntities<NpcCharacter>()
            .Where(actor => actor.Name.ToString().StartsWith(
                "NayruIntro_", StringComparison.Ordinal))
            .ToList();
        FailIf(
            nayruIntro.ActorRegistry.Count != 0 || !impaEvent.Following ||
            outgoingGathering.Count != 7 || outgoingGathering.Any(actor => !actor.Active),
            "Leaving room 0:39 did not retain all seven dynamic audience actors in the outgoing scroll set.");
        ValidateLinkScrollsForOneTransitionFrame();
        FailIf(
            outgoingGathering.Any(actor => actor.TransitionDrawOffset != Vector2.Up * 4),
            "Room 0:39's dynamic audience did not move with the outgoing room texture.");
        FinishActiveScrollingTransitionWithRoomEventsForValidation();
        _transitions.BeginValidationScroll(_player, Vector2I.Up, 0x39);
        NpcCharacter? returningGatheringFollower = impaEvent.Actor;
        FailIf(
            returningGatheringFollower is null || !impaEvent.Following || nayruIntro.ActorRegistry.Count != 0,
            "Re-entering pre-intro room 0:39 must first recreate its controller.");
        FinishActiveScrollingTransitionWithRoomEventsForValidation();
        for (int visit = 0; visit < 20 && (nayruIntro.ActorRegistry.Count != 7 || _gameplaySession!.ObjectPassSuspended); visit++)
            StepHostGameplayUpdates(1, Vector2.Zero);
        FailIf(nayruIntro.ActorRegistry.Count != 7 || nayruIntro.ActorRegistry.Values.Any(actor => !actor.Active),
            "The re-entry controller did not create all seven gathering actors.");

        ValidateImpaStoneEvent(impaEvent, encounterTrace);

        LoadValidationRoom(0, 0x6a);
        NpcCharacter? completedImpa = _npcNodes.Find(npc =>
            npc.Record.Id == 0x31 && npc.Record.SubId == 0x00);
        FailIf(
            completedImpa is null || completedImpa.Active || _roomEvents.Active ||
            impaEvent.Following || impaEvent.FakeOctoroks.Count != 0,
            "Room flag $40 did not suppress Impa and her fake Octoroks on room 0:6a re-entry.");

        LoadValidationRoom(0, 0x7a);
        _player.WarpTo(new Vector2(0x38, 0x06));
        _player.Face(Vector2I.Up);
        Godot.Input.ActionPress("move_up");
        _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
        Godot.Input.ActionRelease("move_up");
        FailIf(
            impaEvent.HelpWaitingAtEdge || _roomEvents.Active || _dialogue.IsOpen,
            "Room 0:7a flag $40 did not suppress TX_0100 on re-entry.");

        CutsceneCommandTraceEntry[] helpStarts = encounterTrace.Entries
            .Where(entry =>
                entry.Source.Script == "interaction6b_subid00" &&
                entry.Phase == CutsceneCommandTracePhase.Started)
            .ToArray();
        string[] expectedHelpOpcodes =
        {
            "disablemenu", "setdisabledobjectscontinue", "setcounter", "showtext",
            "waitpreloadedcounter", "setdisabledobjectscontinue", "native",
            "orroomflagcontinue", "scriptend"
        };
        FailIf(
            helpStarts.Length != expectedHelpOpcodes.Length ||
            helpStarts.Where((entry, index) =>
                entry.Source.Label != "interaction6b_subid00" ||
                entry.Source.CommandIndex != index ||
                entry.Source.Opcode != expectedHelpOpcodes[index] ||
                entry.Source.SourceLine <= 0 ||
                (index > 0 && entry.Source.SourceLine <=
                    helpStarts[index - 1].Source.SourceLine))
            .Any(),
            "The imported interaction6b_subid00 trace lost source lines, " +
            "native-operation order, or typed opcodes.");

        int HelpCompletedUpdate(int commandIndex) => encounterTrace.Entries.Single(entry =>
            entry.Source.Script == "interaction6b_subid00" &&
            entry.Source.CommandIndex == commandIndex &&
            entry.Phase == CutsceneCommandTracePhase.Completed).ScriptUpdate;
        CutsceneCommandTraceEntry[] helpWaitUpdates = encounterTrace.Entries
            .Where(entry =>
                entry.Source.Script == "interaction6b_subid00" &&
                entry.Source.CommandIndex == 4 &&
                entry.Phase == CutsceneCommandTracePhase.Updated)
            .ToArray();
        FailIf(
            helpStarts[0].ScriptUpdate != helpStarts[1].ScriptUpdate ||
            helpStarts[0].ScriptUpdate != helpStarts[2].ScriptUpdate ||
            helpStarts[0].ScriptUpdate != helpStarts[3].ScriptUpdate ||
            helpStarts[4].ScriptUpdate != HelpCompletedUpdate(3) + 1 ||
            helpWaitUpdates.Length != 29 ||
            helpWaitUpdates.Where((entry, index) => entry.Counter != 29 - index).Any() ||
            helpStarts[5].ScriptUpdate != HelpCompletedUpdate(4) ||
            helpStarts[6].ScriptUpdate != helpStarts[5].ScriptUpdate ||
            helpStarts[7].ScriptUpdate != helpStarts[5].ScriptUpdate ||
            helpStarts[8].ScriptUpdate != helpStarts[5].ScriptUpdate,
            "interaction6b_subid00 did not preserve its same-update setup, " +
            "first-post-text decrement, 30-update counter, or completion handoff.");

        CutsceneCommandTraceEntry[] starts = encounterTrace.Entries
            .Where(entry =>
                entry.Source.Script == "impaScript0" &&
                entry.Phase == CutsceneCommandTracePhase.Started)
            .ToArray();
        string[] expectedOpcodes =
        {
            "checkmemoryeq", "wait", "showtextdifferentforlinked", "wait",
            "setspeed", "move", "orroomflag", "scriptend"
        };
        FailIf(
            starts.Length != expectedOpcodes.Length ||
            starts.Where((entry, index) =>
                entry.Source.Script != "impaScript0" ||
                entry.Source.Label != "impaScript0" ||
                entry.Source.CommandIndex != index ||
                entry.Source.Opcode != expectedOpcodes[index] ||
                entry.Source.SourceLine <= 0 ||
                (index > 0 && entry.Source.SourceLine <= starts[index - 1].Source.SourceLine))
            .Any(),
            "The imported impaScript0 trace lost source lines, command order, or typed opcodes.");

        int CompletedUpdate(int commandIndex) => encounterTrace.Entries.Single(entry =>
            entry.Source.Script == "impaScript0" &&
            entry.Source.CommandIndex == commandIndex &&
            entry.Phase == CutsceneCommandTracePhase.Completed).ScriptUpdate;
        FailIf(
            starts[1].ScriptUpdate != CompletedUpdate(0) + 1 ||
            starts[2].ScriptUpdate != CompletedUpdate(1) ||
            starts[3].ScriptUpdate != CompletedUpdate(2) + 1 ||
            starts[4].ScriptUpdate != CompletedUpdate(3) ||
            starts[5].ScriptUpdate != CompletedUpdate(4) + 1 ||
            starts[6].ScriptUpdate != CompletedUpdate(5) + 1 ||
            starts[7].ScriptUpdate != CompletedUpdate(6) + 1,
            "impaScript0 did not preserve gate, text, wait, setspeed, counter2, " +
            "room-flag yield, or scriptend cadence.");
        _roomEvents.CommandTraceSink = null;

        GD.Print("Validated room 0:7a $6b:$00 edge trigger, imported native-operation " +
            "source trace, fixed-bottom TX_0100, 30-update post-text wait, silent playable-intro " +
            "room music, room flag $40, and eight-Up handoff; " +
            "room 0:6a possessed Impa " +
            "$31:$00 PALH_97, three objectData fake Octoroks, linkCutscene1 $78/$04/$2e " +
            "cadence with SND_CLINK, staggered $14+$50/$3c/$5a escapes and three SND_THROW " +
            "calls, imported TX_0102/TX_0103 selection and source trace, 210/30 waits, " +
            "SPEED_080 movedown $20, MUS_FAIRY_FOUNTAIN volume 3, room flag $40, " +
            "animations $00-$03, single-copy " +
            "always-update scroll following, transition-end 16-entry follower-path rebuild, " +
            "stone-trigger following-slot detachment during TX_0104-$0109 dialogue, " +
            "room 0:39's seven-actor intro gathering during follow, clean leave/re-entry " +
            "recreation, and placed-Impa suppression when the follower returns.");
    }

    private void ValidateImpaStoneEvent(
        ImpaIntroEvent impaEvent,
        ValidationCutsceneTrace commandTrace)
    {
        const int group = 0;
        const int room = 0x59;
        ImpaStoneEventRecord record = impaEvent.Database.StoneRecord;
        ImpaStoneActorRecord stone = record.Actor;
        ImpaStoneTimingRecord timing = record.Timing;
        _saveData.SetRoomFlag(group, room, OracleSaveData.RoomFlag40, value: false);
        _saveData.SetRoomFlag(group, room, OracleSaveData.RoomFlag80, value: false);

        _transitions.BeginValidationScroll(_player, Vector2I.Right, room);
        NpcCharacter? follower = impaEvent.Actor;
        NpcCharacter? stoneActor = impaEvent.StoneActor;
        Color stoneMidtone = new(0x0c / 31.0f, 0x12 / 31.0f, 0x11 / 31.0f);
        FailIf(
            follower is null || stoneActor is null ||
            impaEvent.CurrentStoneStage != StoneStage.WaitingForApproach ||
            stoneActor.Position != new Vector2(stone.InitialX, stone.InitialY) ||
            stone.SourceGrayscaleInverted ||
            stoneActor.CurrentAnimationTextureSize != new Vector2I(24, 16) ||
            stoneActor.CurrentAnimationOpaquePixels != 278 ||
            !stoneActor.CurrentAnimationUsesColor(stoneMidtone) ||
            stoneActor.ZIndex != ObjectDrawPriority.FixedLowPriorityZIndex ||
            follower.ZIndex <= stoneActor.ZIndex,
            "Room 0:59 did not transfer following Impa or instantiate the centered " +
            "INTERAC_TRIFORCE_STONE $34:$00 with its non-inverted 24x16 sprite, PALH_98, " +
            "and fixed priority 3 below follower Impa's relative priority 1/2.");
        FinishActiveScrollingTransitionForValidation();

        // both triforceStone.s @setSolidTile and partCode5a only write WRAM.
        // All background subtiles/attributes across $22-$24 must survive the
        // push and either persistent placement, even where layout becomes $00.
        byte[] StoneBackground() => Enumerable.Range(0, 12).SelectMany(index =>
        {
            int x = 4 + index % 6;
            int y = 4 + index / 6;
            return new[]
            {
                _currentRoom.GetBackgroundSubtileForValidation(x, y),
                _currentRoom.GetBackgroundAttributeForValidation(x, y)
            };
        }).ToArray();
        byte[] originalStoneBackground = StoneBackground();
        void CheckStoneBackground(string phase) => FailIf(
            !StoneBackground().SequenceEqual(originalStoneBackground),
            $"Room 0:59 Triforce stone redrew background $22-$24 {phase}; " +
            "the original only writes layout $00 and collision $0f.");

        int approachX = stone.ApproachX - 8;
        // this event-only fixture positions Link directly instead of running
        // his walking handler. Declare the source entry's retained SPEED_100.
        _player.WarpTo(
            new Vector2(approachX, stone.ApproachY + 0x20), recordSafe: false);
        F1Set(_player, "_topDownMovementSpeedRaw", 0x28);
        for (int y = stone.ApproachY + 0x1f; y >= stone.ApproachY - 1; y--)
        {
            _player.SetScriptedPosition(new Vector2(approachX, y));
            StepRoomEventFrames(1);
        }
        int retainedStoneCutscenePriority = follower.ZIndex;
        FailIf(
            stoneActor.ZIndex != ObjectDrawPriority.FixedLowPriorityZIndex ||
            retainedStoneCutscenePriority != ObjectDrawPriority.InFrontOfLinkZIndex,
            "INTERAC_TRIFORCE_STONE priority 3 did not remain below follower Impa's " +
            "trigger-frame priority 2 after Link approached from below.");
        FailIf(
            !_player.CutsceneControlled || !_roomEvents.Active ||
            impaEvent.CurrentStoneStage != StoneStage.SpotJumpHold ||
            impaEvent.Counter != timing.SpotHoldFrames,
            "Impa did not clear following and begin the $1e-update first jump below $58/$78.");

        StepRoomEventFrames(timing.SpotHoldFrames);
        int firstAirUpdates = 0;
        int firstAirCounter = follower.CurrentAnimationCounter;
        while (impaEvent.CurrentStoneStage == StoneStage.SpotJumpAir &&
            firstAirUpdates++ < 60)
        {
            StepRoomEventFrames(1);
            FailIf(follower.CurrentAnimationCounter != firstAirCounter,
                "Impa's first zero-counter gravity visits must not advance animation.");
        }
        FailIf(
            firstAirUpdates != 29 ||
            impaEvent.CurrentStoneStage != StoneStage.FirstLandingWait ||
            follower.ScriptDrawOffset != Vector2.Zero,
            $"Impa's -$1c0/$20 first jump did not land after 29 gravity updates ({firstAirUpdates}).");
        StepRoomEventFrames(timing.FirstLandingWait);
        FailIf(_dialogue.IsOpen || impaEvent.Counter != 0,
            "impaAnimateAndDecCounter1 must not open TX_0104 on its 1-to-0 visit.");
        StepRoomEventFrames(1);
        FailIf(
            !_dialogue.IsOpen || _dialogue.CurrentMessage !=
            DialogueBox.PlainText(record.Texts.First.Message) ||
            impaEvent.Counter != timing.FirstTextPostFrames,
            "Impa did not show TX_0104 after the first landing wait.");
        _dialogue.Close();
        StepRoomEventFrames(timing.FirstTextPostFrames);
        int approachUpdates = 0;
        while (impaEvent.CurrentStoneStage == StoneStage.ApproachStone &&
            approachUpdates++ < 80)
        {
            StepRoomEventFrames(1);
        }
        FailIf(
            impaEvent.CurrentStoneStage != StoneStage.AtStoneWait ||
            follower.Position != new Vector2(stone.TargetX, stone.TargetY) ||
            !Mathf.IsEqualApprox(follower.AnimationRate, 1.0f) ||
            follower.ZIndex != retainedStoneCutscenePriority,
            "Impa did not reach $38/$38 at SPEED_300 with the original close-radius " +
            "snap and retained trigger-frame priority.");

        StepRoomEventFrames(timing.StoneWaitFrames + 1 + timing.SecondHoldFrames);
        int secondAirUpdates = 0;
        int secondAirCounter = follower.CurrentAnimationCounter;
        while (impaEvent.CurrentStoneStage == StoneStage.SecondJumpAir &&
            secondAirUpdates++ < 60)
        {
            StepRoomEventFrames(1);
            FailIf(follower.CurrentAnimationCounter != secondAirCounter,
                "Impa's second zero-counter gravity visits must not advance animation.");
        }
        FailIf(
            secondAirUpdates != 25 ||
            impaEvent.CurrentStoneStage != StoneStage.SecondLandingWait,
            $"Impa's -$180/$20 second jump did not land after 25 gravity updates ({secondAirUpdates}).");
        StepRoomEventFrames(timing.SecondLandingWait);
        FailIf(
            !_dialogue.IsOpen || _dialogue.CurrentMessage !=
            DialogueBox.PlainText(record.Texts.Sign.Message) ||
            !_dialogue.CurrentMessage.Contains('▲'),
            "Impa did not show expanded TX_0105 with the Triforce glyph.");
        _dialogue.Close();
        StepRoomEventFrames(timing.SignTextPostFrames);

        int linkUpdates = 0;
        while (!_dialogue.IsOpen && linkUpdates++ < 240)
        {
            StepRoomEventFrames(1);
        }
        FailIf(
            !_dialogue.IsOpen || _dialogue.CurrentMessage !=
            DialogueBox.PlainText(record.Texts.Request.Message) ||
            _player.Position != new Vector2(stone.LinkTargetX, stone.LinkTargetY) ||
            follower.ZIndex != retainedStoneCutscenePriority,
            "linkCutscene2 did not route Link through $38/$48 while Impa retained " +
            "priority 2 through its8/60 waits and immediate03 signal before TX_0106.");
        _dialogue.Close();
        int firstRetreatUpdates = 0;
        while (!_dialogue.IsOpen && firstRetreatUpdates++ < 120)
            StepRoomEventFrames(1);
        FailIf(
            firstRetreatUpdates != 98 || !_dialogue.IsOpen || _dialogue.CurrentMessage !=
            DialogueBox.PlainText(record.Texts.Hesitation.Message) ||
            follower.Position.X != stone.TargetX - 16,
            "Imported impaScript_moveAwayFromRock did not reach TX_0107 after " +
            "the exact 98-update first retreat path.");
        _dialogue.Close();
        int secondRetreatUpdates = 0;
        while (!_dialogue.IsOpen && secondRetreatUpdates++ < 120)
            StepRoomEventFrames(1);
        FailIf(
            secondRetreatUpdates != 95 || !_dialogue.IsOpen || _dialogue.CurrentMessage !=
            DialogueBox.PlainText(record.Texts.Failure.Message) ||
            follower.Position.X != stone.TargetX - 32,
            "Imported impaScript_moveAwayFromRock did not reach TX_0108 after " +
            "the exact 95-update second retreat path.");
        _dialogue.Close();
        int finishRetreatUpdates = 0;
        while (impaEvent.CurrentStoneStage != StoneStage.WaitingForPush &&
            finishRetreatUpdates++ < 60)
        {
            StepRoomEventFrames(1);
        }
        FailIf(
            finishRetreatUpdates != 31 ||
            impaEvent.CurrentStoneStage != StoneStage.WaitingForPush ||
            _roomEvents.Active || _player.CutsceneControlled ||
            impaEvent.WaitingNpcInitialized || follower.TextId != 0 ||
            follower.Record.CanFace ||
            follower.CurrentScriptAnimationSource != impaEvent.Database.Record.RightAnimation ||
            _entities.BlocksLink(follower.Position),
            "Impa did not retain animation $01 for the one update between installing " +
            "impaScript_waitForRockToBeMoved and running rungenericnpc TX_010b.");

        CutsceneCommandTraceEntry[] prePushStarts = commandTrace.Entries
            .Where(entry =>
                entry.Source.Script == "impaScript_moveAwayFromRock" &&
                entry.Phase == CutsceneCommandTracePhase.Started)
            .ToArray();
        string[] expectedPrePushOpcodes =
        {
            "checkmemoryeq", "setanimation", "wait", "showtext", "wait",
            "setanimation", "setangle", "setspeed", "applyspeed", "wait",
            "showtext", "wait", "applyspeed", "wait", "showtext", "wait",
            "writememory", "scriptend"
        };
        FailIf(
            prePushStarts.Length != expectedPrePushOpcodes.Length ||
            prePushStarts.Where((entry, index) =>
                entry.Source.Label != "impaScript_moveAwayFromRock" ||
                entry.Source.CommandIndex != index ||
                entry.Source.Opcode != expectedPrePushOpcodes[index] ||
                entry.Source.SourceLine <= 0 ||
                (index > 0 && entry.Source.SourceLine <=
                    prePushStarts[index - 1].Source.SourceLine))
            .Any(),
            "The imported impaScript_moveAwayFromRock trace lost source lines, " +
            "command order, or typed opcodes.");

        int PrePushCompletedUpdate(int commandIndex) => commandTrace.Entries.Single(entry =>
            entry.Source.Script == "impaScript_moveAwayFromRock" &&
            entry.Source.CommandIndex == commandIndex &&
            entry.Phase == CutsceneCommandTracePhase.Completed).ScriptUpdate;
        int PrePushDuration(int commandIndex) =>
            PrePushCompletedUpdate(commandIndex) - prePushStarts[commandIndex].ScriptUpdate;
        int gateUpdates = commandTrace.Entries.Count(entry =>
            entry.Source.Script == "impaScript_moveAwayFromRock" &&
            entry.Source.CommandIndex == 0 &&
            entry.Phase == CutsceneCommandTracePhase.Updated);
        FailIf(
            gateUpdates == 0 ||
            PrePushDuration(2) != timing.RequestLeadFrames ||
            PrePushDuration(4) != timing.RequestPostFrames ||
            PrePushDuration(8) != timing.FirstBackAwayFrames ||
            PrePushDuration(9) != timing.BetweenFirstBackAwayFrames ||
            PrePushDuration(11) != timing.HesitationPostFrames ||
            PrePushDuration(12) != timing.SecondBackAwayFrames ||
            PrePushDuration(13) != timing.BetweenSecondBackAwayFrames ||
            PrePushDuration(15) != timing.FailurePostFrames ||
            prePushStarts[1].ScriptUpdate != PrePushCompletedUpdate(0) + 1 ||
            prePushStarts[2].ScriptUpdate != PrePushCompletedUpdate(1) + 1 ||
            prePushStarts[3].ScriptUpdate != PrePushCompletedUpdate(2) ||
            prePushStarts[4].ScriptUpdate != PrePushCompletedUpdate(3) + 1 ||
            prePushStarts[5].ScriptUpdate != PrePushCompletedUpdate(4) ||
            prePushStarts[6].ScriptUpdate != PrePushCompletedUpdate(5) + 1 ||
            prePushStarts[7].ScriptUpdate != PrePushCompletedUpdate(6) + 1 ||
            prePushStarts[8].ScriptUpdate != PrePushCompletedUpdate(7) + 1 ||
            prePushStarts[9].ScriptUpdate != PrePushCompletedUpdate(8) + 1 ||
            prePushStarts[10].ScriptUpdate != PrePushCompletedUpdate(9) ||
            prePushStarts[11].ScriptUpdate != PrePushCompletedUpdate(10) + 1 ||
            prePushStarts[12].ScriptUpdate != PrePushCompletedUpdate(11) ||
            prePushStarts[13].ScriptUpdate != PrePushCompletedUpdate(12) + 1 ||
            prePushStarts[14].ScriptUpdate != PrePushCompletedUpdate(13) ||
            prePushStarts[15].ScriptUpdate != PrePushCompletedUpdate(14) + 1 ||
            prePushStarts[16].ScriptUpdate != PrePushCompletedUpdate(15) ||
            prePushStarts[17].ScriptUpdate != prePushStarts[16].ScriptUpdate,
            "impaScript_moveAwayFromRock did not preserve the native $02/$03 gate, " +
            "yield boundaries, waits, counter2 movement, or same-update $04 completion.");

        StepRoomEventFrames(1);
        FailIf(follower.TextId != 0x010b || impaEvent.WaitingNpcInitialized || follower.ObjectCollisionBounds.Size != Vector2.Zero,
            "Ages $97 must store TX_010b and yield before genericNpcScript installs its hitbox.");
        StepRoomEventFrames(1);
        FailIf(
            !impaEvent.WaitingNpcInitialized ||
            !_entities.BlocksLink(follower.Position) ||
            !_collision.Collides(follower.Position) || follower.Record.CanFace ||
            follower.CurrentScriptAnimationSource != impaEvent.Database.Record.RightAnimation ||
            follower.ZIndex != ObjectDrawPriority.BehindLinkZIndex,
            "genericNpcScript did not install Impa's $06/$06 collision and TX_010b " +
            "or resume relative priority without changing her animation or enabling " +
            "automatic Link-facing.");

        _player.WarpTo(follower.Position);
        impaEvent.UpdateStoneFrame(pushing: false);
        FailIf(
            _player.Position != follower.Position + Vector2.Left * 12,
            "interactionAnimateAsNpc did not resolve an exact Impa/Link overlap " +
            "horizontally by the combined $06+$06 collision radii.");

        _player.WarpTo(follower.Position + Vector2.Right * 12);
        _player.Face(Vector2I.Left);
        for (int conversation = 0; conversation < 2; conversation++)
        {
            FailIf(!TryInteract(_player) || _dialogue.IsOpen,
                "Impa must consume the selected A press in her own interaction update.");
            StepRoomEventFrames(1);
            FailIf(!_dialogue.IsOpen || _dialogue.SourceTextId != 0x010b ||
                _dialogue.CurrentMessage != DialogueBox.PlainText(record.Texts.Talk.Message) ||
                follower.Record.CanFace || follower.CurrentScriptAnimationSource != impaEvent.Database.Record.RightAnimation,
                $"Waiting Impa conversation {conversation} must show retained TX_010b while holding animation $01.");
            _dialogue.Close();
            StepRoomEventFrames(2);
            FailIf(_dialogue.IsOpen, "The repeated conversation must wait for another A press.");
        }
        _player.WarpTo(new Vector2(0x50, stone.LeaveY + 2));
        impaEvent.UpdateStoneFrame(pushing: false, downPressed: true);
        FailIf(
            !_dialogue.IsOpen || _player.Position.Y != stone.LeaveY ||
            _dialogue.CurrentMessage != DialogueBox.PlainText(record.Texts.Leave.Message) ||
            !_dialogue.CurrentMessage.EndsWith("move this!"),
            "The room $59 boundary guard did not clamp Y=$76 and expand TX_010a -> TX_010c.");
        _dialogue.Close();

        // Clean US $0:$59, capture frames 3060–3061: Right establishes
        // facing, then Up+Right slides along the stone's left edge.
        _player.WarpTo(new Vector2(0x2873 / 256f, 0x2e73 / 256f));
        StepGameplayUpdates(1, Vector2.Right, ["move_right"], ["move_right"]);
        StepGameplayUpdates(1, new Vector2(1, -1), ["move_right", "move_up"], ["move_up"]);
        FailIf(_player.PrecisePosition != new Vector2(0x2828 / 256f, 0x2dbe / 256f) ||
            _player.FacingVector != Vector2I.Right,
            $"The Triforce stone must resolve diagonal movement after Link moves: {_player.PrecisePosition}, facing {_player.FacingVector}.");

        // approach from the stone's left through the normal movement path. The
        // original interaction accepts either horizontal side; this verifies
        // that entity collision leaves Link at the centered pushing distance
        // and that the room event starts counting rightward input there.
        _player.WarpTo(new Vector2(stone.InitialX - 23.5f, stone.InitialY));
        _player.Face(Vector2I.Right);
        Input.ActionPress("move_right");
        int leftApproachGuard = 16;
        while (_player.Position.X < stone.InitialX - 16 && leftApproachGuard-- > 0)
        {
            _player._PhysicsProcess(1.0 / 60.0);
            StepRoomEventFrames(1);
        }
        Input.ActionRelease("move_right");
        FailIf(
            _player.Position != new Vector2(stone.InitialX - 16, stone.InitialY) ||
            impaEvent.StonePushCounter != timing.PushHoldFrames - 1 ||
            !_player.IsPushing,
            "The Triforce stone could not be pushed from its left side through normal movement.");
        StepRoomEventFrames(1);
        FailIf(
            impaEvent.StonePushCounter != timing.PushHoldFrames || _player.IsPushing,
            "Releasing the left-side stone push did not reset its hold counter.");

        _player.Face(Vector2I.Right);
        impaEvent.UpdateStoneFrame(pushing: false);
        FailIf(
            impaEvent.StonePushCounter != timing.PushHoldFrames,
            "The stone push counter did not reset to $14.");

        // dynamic actors are not room-tile walls, so Link's generic wall-push
        // detector is deliberately false here. Drive the actual room-event
        // input path to ensure the interaction observes the held direction.
        UpdatePushingStateForValidation(_player,Vector2.Right);
        FailIf(
            _player.IsPushing,
            "The Triforce stone was incorrectly treated as static room-tile collision.");
        Input.ActionPress("move_right");
        Input.ActionPress("attack");
        StepRoomEventFrames(1);
        Input.ActionRelease("attack");
        FailIf(
            impaEvent.StonePushCounter != timing.PushHoldFrames || _player.IsPushing,
            "objectCheckLinkPushingAgainstCenter counted a push update while A was held.");
        StepRoomEventFrames(timing.PushHoldFrames - 1);
        FailIf(
            impaEvent.CurrentStoneStage != StoneStage.WaitingForPush ||
            impaEvent.StonePushCounter != 1 || !_player.IsPushing,
            "The Triforce stone moved before 20 centered push updates.");
        StepRoomEventFrames(1);
        Input.ActionRelease("move_right");
        FailIf(
            impaEvent.CurrentStoneStage != StoneStage.PushStarted ||
            !_player.CutsceneControlled || !_player.IsPushing ||
            impaEvent.StoneMoveCounter != timing.StoneMoveFrames,
            "INTERAC_TRIFORCE_STONE did not start linkCutscene6 and its $40-update movement.");

        for (int update = 1; update < timing.StoneMoveFrames; update++)
        {
            StepRoomEventFrames(1);
            CheckStoneBackground($"during push update {update}");
            FailIf(
                Mathf.Abs(stoneActor.Position.X - _player.Position.X) <
                    stone.CollisionRadiusX + NpcCharacter.LinkCollisionRadius &&
                Mathf.Abs(stoneActor.Position.Y - _player.Position.Y) <
                    stone.CollisionRadiusY + NpcCharacter.LinkCollisionRadius,
                $"objectPreventLinkFromPassing allowed Link inside the moving stone " +
                $"on update {update} (Link={_player.Position}, stone={stoneActor.Position}).");
        }
        FailIf(
            _saveData.HasRoomFlag(group, room, OracleSaveData.RoomFlag80) ||
            impaEvent.StoneMoveCounter != 1,
            "The stone set room flag $80 before counter1 reached zero.");
        StepRoomEventFrames(1);
        CheckStoneBackground("on push completion");
        FailIf(
            _saveData.HasRoomFlag(group, room, OracleSaveData.RoomFlag40) ||
            !_saveData.HasRoomFlag(group, room, OracleSaveData.RoomFlag80) ||
            stoneActor.Position != new Vector2(stone.RightX, stone.InitialY) ||
            _player.Position != new Vector2(0x37, stone.InitialY) ||
            _collision.Collides(_player.Position) ||
            _currentRoom.GetMetatile(new Vector2(stone.RightX, stone.MovedY)) !=
                0x00 ||
            !_currentRoom.IsSolid(new Vector2(stone.RightX, stone.MovedY)),
            "The right-pushed stone did not snap to X=$48, leave Link outside at X=$37, " +
            $"set room flag $80, and install collision $0f (flags=" +
            $"{_saveData.GetRoomFlags(group, room):x2}, stone={stoneActor.Position}, " +
            $"Link={_player.Position}, LinkCollision={_collision.Collides(_player.Position)}, " +
            $"tile={_currentRoom.GetMetatile(new Vector2(stone.RightX, stone.MovedY)):x2}, " +
            $"solid={_currentRoom.IsSolid(new Vector2(stone.RightX, stone.MovedY))}).");

        int responseUpdates = 0;
        bool sawRightFacingReunion = false;
        while (!_dialogue.IsOpen && responseUpdates++ < 400)
        {
            StepRoomEventFrames(1);
            if (!sawRightFacingReunion && commandTrace.Entries.Any(entry =>
                entry.Source.Script == "impaScript_rockJustMoved" &&
                entry.Source.CommandIndex == 10 &&
                entry.Phase == CutsceneCommandTracePhase.Started))
            {
                sawRightFacingReunion = true;
                FailIf(
                    follower.CurrentScriptAnimationSource !=
                    impaEvent.Database.Record.RightAnimation,
                    "Impa did not retain animation $01 while moving right to rejoin Link.");
            }
        }
        FailIf(
            !_dialogue.IsOpen || _dialogue.CurrentMessage !=
            DialogueBox.PlainText(record.Texts.Thanks.Message) ||
            responseUpdates >= 400 || !sawRightFacingReunion ||
            _player.FacingVector != Vector2I.Right || _player.IsPushing,
            "Impa's right-push 4+65+120 response, SPEED_100 move, " +
            "cfd0=$07 Link pose reset, or TX_0109 timing stalled.");
        Vector2 thanksPosition = follower.Position;
        _entities.UpdateNativeFollowingLinkObject(_player);
        FailIf(
            follower.Position != thanksPosition,
            "TX_0109 replayed the detached following-Link path and teleported Impa " +
            $"from {thanksPosition} to {follower.Position} while dialogue was open.");
        _dialogue.Close();
        int finishUpdates = 0;
        bool sawUpFacingFinalMove = false;
        while (impaEvent.CurrentStoneStage != StoneStage.Moved &&
            finishUpdates++ < 100)
        {
            StepRoomEventFrames(1);
            if (!sawUpFacingFinalMove && commandTrace.Entries.Any(entry =>
                entry.Source.Script == "impaScript_rockJustMoved" &&
                entry.Source.CommandIndex == 21 &&
                entry.Phase == CutsceneCommandTracePhase.Started))
            {
                sawUpFacingFinalMove = true;
                FailIf(
                    follower.FacingVector != Vector2I.Up,
                    "moveup $20 did not select Impa's up-facing animation before reunion movement.");
            }
        }
        FailIf(
            !sawUpFacingFinalMove || !impaEvent.Following ||
            _player.CutsceneControlled || _player.FacingVector != Vector2I.Down ||
            follower.FacingVector != Vector2I.Down || follower.Position != _player.Position,
            "Impa did not face up for moveup $20, finish TX_0109, face down with Link, " +
            "and rebuild following.");

        CutsceneCommandTraceEntry[] rightPostPushStarts = commandTrace.Entries
            .Where(entry =>
                entry.Source.Script == "impaScript_rockJustMoved" &&
                entry.Phase == CutsceneCommandTracePhase.Started)
            .ToArray();
        int[] expectedRightPostPushCommands =
        {
            0, 1, 6, 7, 8, 9, 10, 11, 12, 15, 16, 17, 18, 19, 20, 21, 22
        };
        FailIf(
            rightPostPushStarts.Length != expectedRightPostPushCommands.Length ||
            rightPostPushStarts.Where((entry, pathIndex) =>
                entry.Source.CommandIndex != expectedRightPostPushCommands[pathIndex] ||
                entry.Source.SourceLine <= 0 ||
                (pathIndex > 0 && entry.Source.SourceLine <=
                    rightPostPushStarts[pathIndex - 1].Source.SourceLine))
            .Any(),
            "The right-push impaScript_rockJustMoved trace did not follow the " +
            "imported branch and source order.");

        CutsceneCommandTraceEntry PrimaryRightCompleted(int commandIndex) =>
            commandTrace.Entries.Single(entry =>
                entry.Source.Script == "impaScript_rockJustMoved" &&
                entry.Source.CommandIndex == commandIndex &&
                entry.Phase == CutsceneCommandTracePhase.Completed);
        int PrimaryRightStartedUpdate(int commandIndex) => rightPostPushStarts.Single(entry =>
            entry.Source.CommandIndex == commandIndex).ScriptUpdate;
        int PrimaryRightDuration(int commandIndex) =>
            PrimaryRightCompleted(commandIndex).ScriptUpdate -
            PrimaryRightStartedUpdate(commandIndex);
        FailIf(
            PrimaryRightCompleted(1).NextCommandIndex != 6 ||
            PrimaryRightCompleted(12).NextCommandIndex != 15 ||
            PrimaryRightDuration(0) != timing.ReactionLeadFrames ||
            PrimaryRightDuration(6) != timing.RightBranchWaitFrames ||
            PrimaryRightDuration(7) != timing.CommonWaitFrames ||
            PrimaryRightDuration(10) != timing.ResponseRightFrames ||
            PrimaryRightDuration(11) != timing.ResponseWait1Frames ||
            PrimaryRightDuration(17) != timing.PoseWaitFrames ||
            PrimaryRightDuration(19) != timing.ThanksPostFrames ||
            PrimaryRightDuration(21) != timing.FinalMoveFrames ||
            PrimaryRightStartedUpdate(1) != PrimaryRightCompleted(0).ScriptUpdate ||
            PrimaryRightStartedUpdate(6) != PrimaryRightCompleted(0).ScriptUpdate ||
            PrimaryRightStartedUpdate(12) != PrimaryRightCompleted(11).ScriptUpdate ||
            PrimaryRightStartedUpdate(15) != PrimaryRightStartedUpdate(12) ||
            PrimaryRightStartedUpdate(16) != PrimaryRightStartedUpdate(15) ||
            PrimaryRightStartedUpdate(18) != PrimaryRightCompleted(17).ScriptUpdate ||
            PrimaryRightStartedUpdate(20) != PrimaryRightCompleted(19).ScriptUpdate ||
            PrimaryRightStartedUpdate(22) != PrimaryRightCompleted(21).ScriptUpdate + 1,
            "The right-push post-stone script lost a branch decision, counter duration, " +
            "yield boundary, or same-update continuation.");

        // execute the imported left-push branch independently of room state;
        // the right path above covers the complete native stone/Link integration.
        // This second lane proves both jump targets and all skipped commands.
        ValidationImpaPostPushHost leftPostPushHost = new ValidationImpaPostPushHost(linkAngle: 0x18);
        var leftPostPushRunner = new CutsceneCommandRunner(leftPostPushHost);
        leftPostPushRunner.Start(impaEvent.Database.StonePostPushCommands);
        int leftGuard = 0;
        while (leftPostPushRunner.Active && leftGuard++ < 500)
        {
            leftPostPushHost.AdvanceValidationFrame();
            leftPostPushRunner.AdvanceFrame();
            if (leftPostPushHost.DialogueOpen)
                leftPostPushHost.CloseDialogue();
        }
        int[] expectedLeftPostPushCommands =
        {
            0, 1, 2, 3, 4, 5, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17,
            18, 19, 20, 21, 22
        };
        CutsceneCommandTraceEntry[] leftPostPushStarts = leftPostPushHost.Trace.Entries
            .Where(entry => entry.Phase == CutsceneCommandTracePhase.Started)
            .ToArray();
        CutsceneCommandTraceEntry LeftCompleted(int commandIndex) =>
            leftPostPushHost.Trace.Entries.Single(entry =>
                entry.Source.CommandIndex == commandIndex &&
                entry.Phase == CutsceneCommandTracePhase.Completed);
        FailIf(
            leftPostPushRunner.Active || !leftPostPushHost.Ended ||
            leftPostPushHost.Signal != 0x07 ||
            leftPostPushHost.TextIds.ToArray() is not [0x0109] ||
            leftPostPushStarts.Length != expectedLeftPostPushCommands.Length ||
            leftPostPushStarts.Where((entry, pathIndex) =>
                entry.Source.CommandIndex != expectedLeftPostPushCommands[pathIndex]).Any() ||
            LeftCompleted(1).NextCommandIndex != 2 ||
            LeftCompleted(5).NextCommandIndex != 7 ||
            LeftCompleted(12).NextCommandIndex != 13 ||
            leftPostPushHost.Facing != Vector2I.Up,
            "The imported left-push branch did not run both corrections, signal $07, " +
            "or complete the reunion path.");

        LoadValidationRoom(group, room);
        StepGameplayUpdates(1, Vector2.Zero, batched: false);
        CheckStoneBackground("on right-side re-entry");
        NpcCharacter? movedStone = impaEvent.StoneActor;
        FailIf(
            movedStone is null || movedStone.Position != new Vector2(stone.RightX, stone.MovedY) ||
            _roomEvents.Active || impaEvent.Following ||
            !_currentRoom.IsSolid(new Vector2(stone.RightX, stone.MovedY)),
            "PART_TRIFORCE_STONE $5a:$5a did not restore the right-side solid stone on re-entry.");

        _saveData.SetRoomFlag(group, room, OracleSaveData.RoomFlag80, value: false);
        _saveData.SetRoomFlag(group, room, OracleSaveData.RoomFlag40);
        LoadValidationRoom(group, room);
        StepGameplayUpdates(1, Vector2.Zero, batched: false);
        CheckStoneBackground("on left-side re-entry");
        movedStone = impaEvent.StoneActor;
        FailIf(
            movedStone is null || movedStone.Position != new Vector2(stone.LeftX, stone.MovedY) ||
            !_currentRoom.IsSolid(new Vector2(stone.LeftX, stone.MovedY)) ||
            _currentRoom.IsSolid(new Vector2(stone.RightX, stone.MovedY)),
            "PART_TRIFORCE_STONE $5a:$5a did not select the left-side $40 position on re-entry.");

        GD.Print("Validated room 0:59 Impa/Triforce-stone event: PALH_98 interaction/part " +
            "forms, fixed priority 3 below follower Impa, retained trigger-frame priority 2 " +
            "while Link approaches, two fixed-point jumps, " +
            "TX_0104-$010b, native linkCutscene2 targeting, imported " +
            "impaScript_moveAwayFromRock source trace and $02/$03/$04 handshake, " +
            "two SPEED_080 retreats, exact rungenericnpc wait animation/collision/talk loop, " +
            "A/B-safe 20-update push, 64-update SPEED_40 movement with per-update " +
            "objectPreventLinkFromPassing, linkCutscene6, direction flags $40/$80, imported " +
            "impaScript_rockJustMoved left/right branch traces, response waits, moveup $11/$20 " +
            "facing resets, $07, TX_0109 follower restore, final collision, sounds, and " +
            "completed re-entry.");
    }

    [Godot.IgnoreMember]
    private void ValidateMakuTreeDisappearanceCutscene()
    {
        InitializeCompletedIntroRoom(4, 0x01, clearEntities: false);
        MakuTreeDisappearanceEvent makuEvent = _roomEvents.Get<MakuTreeDisappearanceEvent>();
        MakuTreeCutsceneDatabase makuDatabase = makuEvent.Database;
        MakuTreeCutsceneRecord makuRecord = makuDatabase.Record;
        // m_HardcodedWarpA $0c,$45,$83: $0c is the actual arrival
        // handler; $83 selects a delayed cutscene03 fade, not handler3.
        FailIf(makuRecord.SourceTransition != WarpSourceTransition.FadeOut ||
            makuRecord.DestinationTransition != WarpDestinationTransition.UnknownC || makuRecord.DestinationParameter != 0,
            "The original Maku warp must import parameter-facing $0c independently of the delayed fade.");
        ValidationCutsceneTrace commandTrace = new ValidationCutsceneTrace();
        _roomEvents.CommandTraceSink = commandTrace;
        _sound.ClearPlayRequestAudit();
        // Enter through the actual Lynna City tunnel's north exit.
        // Standing directly on the destination warp tile in a debug reload
        // does not carry the original arrival's deactivated warp marker.
        _player.WarpTo(new Vector2(115, 18));
        _player.Face(Vector2I.Up);
        for (int visit = 0; visit < 30 && !IsTransitioning && _currentRoom.Id != 0x38; visit++)
            StepGameplayUpdates(1, Vector2.Up);
        for (int visit = 0; visit < 180 && _currentRoom.Id != 0x38; visit++)
            StepGameplayUpdates(1, Vector2.Zero);
        FailIf(_activeGroup != 0 || _currentRoom.Id != 0x38 || _player.Position != new Vector2(0x28, 0x58),
            $"The tunnel must enter Maku tree room $0:38 at $52, got {_activeGroup:x}:{_currentRoom.Id:x2} {_player.Position}.");
        NpcCharacter? makuTree = _npcNodes.Find(npc =>
            npc.Record.Id == 0x87 && npc.Record.SubId == 0x00);
        FailIf(
            makuTree is null || !makuEvent.HasState || !makuTree.Active ||
            makuTree.Position != new Vector2(0x50, 0x40),
            "Room 0:38 did not start the $87:$01 Maku Tree entry event at $40/$50.");
        FailIf(_entities.InteractionSlots.At(2) is not MakuTreeRoomEntity pending ||
            !pending.NativeInitializationPending,
            "The placed tree must retain its state-zero allocation until its first native visit.");
        StepGameplayUpdates(1, Vector2.Zero);
        FailIf(makuTree!.NativeState?[0x42] != 1 || makuTree.NativeState?[0x40] != 0x81 ||
            _entities.EntityAdapters<MakuFlowerRoomEntity>().SingleOrDefault() is not { } flower ||
            flower.Npc.NativeState?[0x40] != 0x81 ||
            _player.FacingVector != Vector2I.Up,
            "The native tree visit must reroute to subid $01, set direction up and initialize its related flower.");
        bool retainedPalettes = true;
        for (int header = 0; header < MakuTreeCutsceneDatabase.PaletteCount; header++)
        for (int palette = 4;
            palette < MakuTreeCutsceneDatabase.BackgroundPalettesPerHeader;
            palette++)
        for (int shade = 0; shade < MakuTreeCutsceneDatabase.ColorsPerPalette; shade++)
        {
            retainedPalettes &= makuDatabase.BackgroundPalettes[header, palette, shade]
                .IsEqualApprox(makuDatabase.BackgroundPalettes[
                    makuRecord.InitialPaletteHeader, palette, shade]);
        }
        // metatile $8f at room tile 3,7 selects BG palette 7. Pixel $31,$71
        // uses its first color, making it a focused check for the gate shown
        // during the unswapped-layout lead-in.
        OracleRoomData unswappedRoom = _currentRoom;
        Vector2I gatePixelPosition = new(0x31, 0x71);
        Color gatePixel = unswappedRoom.GetRenderedPixelForValidation(gatePixelPosition);
        Color expectedGate = makuDatabase.BackgroundPalettes[
            makuRecord.InitialPaletteHeader, 5, 0];
        bool GateMatchesExpected(Color color) =>
            Mathf.RoundToInt(color.R * 31) == Mathf.RoundToInt(expectedGate.R * 31) &&
            Mathf.RoundToInt(color.G * 31) == Mathf.RoundToInt(expectedGate.G * 31) &&
            Mathf.RoundToInt(color.B * 31) == Mathf.RoundToInt(expectedGate.B * 31);
        FailIf(
            makuRecord.InitialPaletteHeader != 2 ||
            makuDatabase.BackgroundPalettes.GetLength(0) != 4 ||
            makuDatabase.BackgroundPalettes.GetLength(1) != 6 ||
            makuDatabase.BackgroundPalettes.GetLength(2) != 4 ||
            !retainedPalettes || makuEvent.PaletteHeader != makuRecord.InitialPaletteHeader ||
            Mathf.RoundToInt(expectedGate.R * 31) != 0x19 ||
            Mathf.RoundToInt(expectedGate.G * 31) != 0x15 ||
            Mathf.RoundToInt(expectedGate.B * 31) != 0x02 ||
            !GateMatchesExpected(gatePixel),
            $"The unswapped Maku Tree room did not apply PALH_8f to BG palettes 2-7 " +
            $"before simulated input (header={makuEvent.PaletteHeader}, " +
            $"gate={gatePixel}, expected={expectedGate}, retained={retainedPalettes}).");
        FailIf(
            makuTree.CurrentAnimationTextureSize.X <= 32 ||
            makuTree.CurrentAnimationTextureSize.Y <= 32 ||
            makuTree.CurrentAnimationOffset.Y >= -16,
            $"The Maku Tree face OAM was clipped to an ordinary NPC canvas " +
            $"(size={makuTree.CurrentAnimationTextureSize}, offset={makuTree.CurrentAnimationOffset}).");

        void StepMaku(int count) => StepGameplayUpdates(count, Vector2.Zero);
        Vector2 inputStart = _player.Position;
        for (int visit = 1; visit <= 60; visit++)
        {
            StepMaku(1);
            FailIf(_player.Position != inputStart ||
                _runtimeState.ReadField("wGameKeysPressed") != 0,
                $"Maku Tree simulated neutral input at visit {visit}: {inputStart} -> {_player.Position}, " +
                $"keys={_runtimeState.ReadField("wGameKeysPressed"):x2}, counter={_runtimeState.ReadField("wSimulatedInputCounter")}.");
        }
        StepMaku(48);
        FailIf(
            _player.FacingVector != Vector2I.Right ||
            _player.Position.X <= inputStart.X,
            $"Maku Tree simulated input did not hold BTN_RIGHT for exactly 48 updates " +
            $"(facing={_player.FacingVector}, " +
            $"start={inputStart}, current={_player.Position}).");
        StepMaku(4);
        Vector2 beforeUp = _player.Position;
        StepMaku(14);
        FailIf(
            _player.FacingVector != Vector2I.Up ||
            _player.Position.Y >= beforeUp.Y,
            "Maku Tree simulated input did not hold BTN_UP for exactly 14 updates.");
        StepMaku(84);
        FailIf(
            _dialogue.IsOpen || makuEvent.CurrentCommandIndex != 5 ||
            makuEvent.Counter != 1,
            "The Maku Tree script preamble did not retain its collision/gate update boundaries.");
        StepMaku(1);
        FailIf(
            !_dialogue.IsOpen || _dialogue.Position.Y != 96 ||
            !_dialogue.CurrentMessage.StartsWith("Pleased to meet\nyou, young hero."),
            "TX_0564 did not open after the script preamble and original 210-update wait.");

        _dialogue.Close();
        StepMaku(61);
        FailIf(
            _sound.LastPlayRequestForValidation() !=
                SoundId.SndCtrlStopMusic ||
            _sound.PlayRequestsFor(SoundId.SndCtrlStopMusic) != 1,
            "The Maku Tree did not stop its music after the 60-update post-text wait.");
        StepMaku(1);
        FailIf(
            makuTree.CurrentAnimationFrame != 0 ||
            makuTree.CurrentAnimationOpaquePixels == 0,
            "The Maku Tree animation command did not reset the frown to visible frame zero.");
        StepMaku(3);
        FailIf(
            makuTree.CurrentAnimationFrame != 1,
            "INTERAC_MAKU_TREE animation 4 did not use its original four-update first frame.");
        StepMaku(56);
        var beforeSourceTrigger = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["special"][0].fields;
        StepMaku(1);
        var afterSourceTrigger = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["special"][0].fields;
        // The script's native cutscene07 trigger does not replace D0 or
        // choose a Link state. The original handler calls updateAllObjects.
        foreach (string field in new[] { "state", "substate", "collision_radius_y", "collision_radius_x" })
            FailIf(!beforeSourceTrigger.TryGetValue(field,out var prior) || !afterSourceTrigger.TryGetValue(field,out var current) || !Equals(prior,current),
                $"Maku's source cutscene trigger lost physical {field}; owner={System.Text.Json.JsonSerializer.Serialize(_player.CaptureTasMotionOwnerContext())}.");
        FailIf(
            _sound.LastPlayRequestForValidation() !=
                SoundId.SndMakuDisappear ||
            _sound.PlayRequestsFor(SoundId.SndMakuDisappear) != 1,
            "The first SND_MAKUDISAPPEAR did not start with the palette-cycling disappearance.");

        StepMaku(1);
        int paletteBefore = makuEvent.PaletteHeader;
        StepMaku(8);
        FailIf(
            makuEvent.PaletteHeader == paletteBefore,
            "The $9a/$c4/$8f/$c5 Maku Tree palettes did not cycle within eight updates.");
        StepMaku(202);
        FailIf(
            !_dialogue.IsOpen || _dialogue.Position.Y != 96 || _dialogue.CurrentMessage != "Ahh...",
            "TX_0540 did not open after 210 disappearance updates.");

        _dialogue.Close();
        StepMaku(1);
        FailIf(
            _sound.LastPlayRequestForValidation() !=
                SoundId.SndMakuDisappear ||
            _sound.PlayRequestsFor(SoundId.SndMakuDisappear) != 2,
            "TX_0540 did not replay SND_MAKUDISAPPEAR when its textbox closed.");
        StepMaku(211);
        FailIf(
            !_dialogue.IsOpen || _dialogue.Position.Y != 96 ||
            !_dialogue.CurrentMessage.StartsWith("I feel so weird.\nI'm vanishing!"),
            "TX_0541 did not follow the original 210-update pause.");

        _dialogue.Close();
        StepMaku(1);
        FailIf(
            _sound.LastPlayRequestForValidation() !=
                SoundId.SndMakuDisappear ||
            _sound.PlayRequestsFor(SoundId.SndMakuDisappear) != 3,
            "TX_0541 did not replay SND_MAKUDISAPPEAR when its textbox closed.");
        StepMaku(151);
        FailIf(
            !makuEvent.HasState || makuEvent.Completed || IsTransitioning ||
            _saveData.MakuTreeState != 1 ||
            _saveData.HasGlobalFlag(AgesGlobalFlag.MakuTreeDisappeared),
            "The Maku Tree script did not increment wMakuTreeState and defer its native handler by one update.");
        var preFadeLink = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["special"][0].fields;
        StepMaku(1);
        FailIf(
            !makuEvent.Completed || _roomEvents.Active || !IsTransitioning ||
            _activeGroup != 0 || _currentRoom.Id != 0x38 ||
            !_saveData.HasGlobalFlag(AgesGlobalFlag.MakuTreeDisappeared) ||
            !_saveData.HasRoomFlag(0, 0x38, OracleSaveData.RoomFlagLayoutSwap) ||
            _saveData.MakuTreeState != 1 ||
            _sound.LastPlayRequestForValidation() != SoundId.SndFadeOut ||
            _sound.PlayRequestsFor(SoundId.SndFadeOut) != 1,
            "The Maku Tree event did not persist GLOBALFLAG_0c, wMakuTreeState, room bit 0, " +
            "and initiate its hardcoded same-room warp after 150 updates.");
        // makuTreeDisappearing_body sets DISABLE_LINK and wWarpTransition2
        // without selecting a new Link state; cutscene03 retains the page.
        void CompareSourceLink()
        {
            var current = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["special"][0].fields;
            foreach (string field in new[] { "state", "substate", "angle", "speed", "var33", "collision_type", "visible_flags", "oam_flags" })
                FailIf(!preFadeLink.TryGetValue(field,out var prior) || !current.TryGetValue(field,out var value) || !Equals(prior,value),
                    $"Maku's direct source fade must retain actual physical {field}.");
        }
        CompareSourceLink();
        Color fadeStartGate = unswappedRoom.GetRenderedPixelForValidation(gatePixelPosition);
        FailIf(
            _currentRoom.TilesetId != 0x22 || !makuTree.Active || _warpFade.Color.A != 0.0f ||
            !GateMatchesExpected(fadeStartGate),
            $"The delayed $83 fade replaced room 0:38 or restored its corrupt base palette " +
            $"before beginning its transition to white (gate={fadeStartGate}).");

        for (int frame = 0; frame < RoomTransitionController.DelayedWarpFadeFrames - 1; frame++)
            UpdateRoomWarpTransition(1.0 / 60.0);
        CompareSourceLink();
        Color nearWhiteGate = unswappedRoom.GetRenderedPixelForValidation(gatePixelPosition);
        FailIf(
            _currentRoom.TilesetId != 0x22 || _warpFade.Color.A != 1.0f ||
            !GateMatchesExpected(nearWhiteGate),
            $"The $83 delayed fade did not retain the old layout and cutscene palette " +
            $"for 124 updates (tileset={_currentRoom.TilesetId:x2}, " +
            $"alpha={_warpFade.Color.A}, gate={nearWhiteGate}).");
        UpdateRoomWarpTransition(1.0 / 60.0);
        FailIf(!ReferenceEquals(_currentRoom, unswappedRoom) ||
            _transitions.PhaseName != "LoadFadedRoom" || _warpFade.Color.A != 1.0f,
            "The native palette's terminal visit must return with the old room still allocated.");
        UpdateRoomWarpTransition(1.0 / 60.0);
        Color retiredGate = unswappedRoom.GetRenderedPixelForValidation(gatePixelPosition);
        FailIf(_entities.InteractionSlots.At(2) is not MakuTreeRoomEntity reloaded ||
            !reloaded.NativeInitializationPending || reloaded.Npc.Visible ||
            GateMatchesExpected(retiredGate) || !_rooms.IsLayoutSwapped(0, 0x38) ||
            _currentRoom.TilesetId != 0x23 || _currentRoom.GetMetatile(new Vector2(0x48, 0x28)) != 0xf9,
            "The next cutscene03 visit must load group 2's layout and its hidden state-zero tree.");
        StepMaku(1);
        FailIf(_entities.InteractionSlots.At(2) is not null,
            "Maku state01 must delete the allocated tree on the first arrival object pass.");
        var arrival = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["special"][0];
        FailIf(Convert.ToInt32(arrival.fields["state"]) != 1 || Convert.ToInt32(arrival.fields["angle"]) != 0 ||
            Convert.ToInt32(arrival.fields["speed"]) != 0 || _player.FacingVector != Vector2I.Up,
            "Maku parameter-facing arrival must retain the cleared motion bytes while its palette fades.");

        for (int visit = 0; visit < 60 && IsTransitioning; visit++) StepMaku(1);
        FailIf(
            IsTransitioning || _player.Position != new Vector2(0x58, 0x48),
            $"The room $38/$45 hardcoded warp did not remain at $48/$58; got {_player.Position}.");
        StepMaku(1);
        FailIf(_activeGroup != 0 || _currentRoom.Id != 0x38 || IsTransitioning,
            "The $45 re-entry incorrectly walked Link into room 0:38's $ee/$ef warp to 5:cf.");

        LoadValidationRoom(0, 0x38);
        FailIf(_roomEvents.Active || _entities.InteractionSlots.At(2) is not MakuTreeRoomEntity repeat ||
            !repeat.NativeInitializationPending || repeat.Npc.Visible,
            "Completed Maku reload must retain only its hidden state-zero placement.");
        StepMaku(1);
        FailIf(_entities.InteractionSlots.At(2) is not null || makuEvent.HasState,
            "The completed Maku Tree event must delete on its first visit without restarting the script.");

        CutsceneCommandTraceEntry[] starts = commandTrace.Entries
            .Where(entry => entry.Phase == CutsceneCommandTracePhase.Started)
            .ToArray();
        string[] expectedOpcodes =
        {
            "disablemenu", "setanimationcontinue", "setcollisionradii",
            "makeabuttonsensitive", "gate", "wait", "showtext", "wait",
            "playsound", "setanimationcontinue", "wait", "playsound",
            "writememory", "wait", "showtext", "playsound", "wait",
            "showtext", "playsound", "wait", "writememory", "native",
            "scriptend"
        };
        FailIf(
            starts.Length != expectedOpcodes.Length ||
            starts.Where((entry, index) =>
                entry.Source.Script != "makuTree_subid01Script_body" ||
                entry.Source.Label != "makuTree_subid01Script_body" ||
                entry.Source.CommandIndex != index ||
                entry.Source.Opcode != expectedOpcodes[index] ||
                entry.Source.SourceLine <= 0 ||
                (index > 0 && entry.Source.SourceLine <= starts[index - 1].Source.SourceLine))
            .Any(),
            "The imported Maku Tree command trace lost source lines, command order, or typed opcodes.");

        int CompletedUpdate(int commandIndex) => commandTrace.Entries.Single(entry =>
            entry.Source.CommandIndex == commandIndex &&
            entry.Phase == CutsceneCommandTracePhase.Completed).ScriptUpdate;
        FailIf(
            starts[1].ScriptUpdate != starts[0].ScriptUpdate ||
            starts[2].ScriptUpdate != starts[0].ScriptUpdate ||
            starts[3].ScriptUpdate != CompletedUpdate(2) + 1 ||
            starts[4].ScriptUpdate != starts[3].ScriptUpdate ||
            starts[5].ScriptUpdate != CompletedUpdate(4) + 1 ||
            starts[6].ScriptUpdate != CompletedUpdate(5) ||
            starts[7].ScriptUpdate != CompletedUpdate(6) + 1 ||
            starts[8].ScriptUpdate != CompletedUpdate(7) ||
            starts[9].ScriptUpdate != CompletedUpdate(8) + 1 ||
            starts[10].ScriptUpdate != starts[9].ScriptUpdate ||
            starts[11].ScriptUpdate != CompletedUpdate(10) ||
            starts[12].ScriptUpdate != CompletedUpdate(11) + 1 ||
            starts[13].ScriptUpdate != starts[12].ScriptUpdate ||
            starts[14].ScriptUpdate != CompletedUpdate(13) ||
            starts[15].ScriptUpdate != CompletedUpdate(14) + 1 ||
            starts[16].ScriptUpdate != CompletedUpdate(15) + 1 ||
            starts[17].ScriptUpdate != CompletedUpdate(16) ||
            starts[18].ScriptUpdate != CompletedUpdate(17) + 1 ||
            starts[19].ScriptUpdate != CompletedUpdate(18) + 1 ||
            starts[20].ScriptUpdate != CompletedUpdate(19) ||
            starts[21].ScriptUpdate != starts[20].ScriptUpdate ||
            starts[22].ScriptUpdate != starts[20].ScriptUpdate,
            "makuTree_subid01Script_body did not preserve carry-through, yield, wait, " +
            "dialogue, or final same-update command cadence.");
        _roomEvents.CommandTraceSink = null;

        GD.Print("Validated room 0:38 Maku Tree $87:$01 simulated input, two-sheet unclipped face OAM, " +
            "initial six-palette PALH_8f gate/ground colors, fixed-bottom \\pos(2) dialogue, " +
            "imported typed script/source trace, exact command yields, 210/60/60/210/210/150 waits, four-header " +
            "palette cycle, STOPMUSIC/three SND_MAKUDISAPPEAR/SND_FADEOUT cue chain, " +
            "cutscene palette retained through the delayed 125-update white fade, " +
            "and one-shot $45 re-entry warp.");
    }

    private void StepRoomEventFrames(int frames)
    {
        for (int frame = 0; frame < frames; frame++)
        {
            if (_roomEvents.Get<NayruIntroEvent>().SingingControllerActive)
            {
                // the singing controller is foreground-owned, not an
                // interaction update. Use the actual dispatcher for it.
                StepHostGameplayUpdates(1, Vector2.Zero);
                continue;
            }
            if (_roomEvents.ObjectUpdateSuspended)
            {
                _roomEvents.ResumeObjectUpdate();
                _player.PublishNativeWalkAnimation();
                if (!_roomEvents.ObjectUpdateSuspended)
                    _entities.UpdateNativeFollowingLinkObject(_player);
                _sound.Tick();
                continue;
            }
            if (_player.AgesLinkCutscenePathPending) _player.AdvanceApplicationUpdate();
            var impa = _roomEvents.Get<ImpaIntroEvent>();
            bool helpInputOnEntry = impa.HelpSimulatedInputActive;
            if (helpInputOnEntry) impa.UpdateSpecialObjectFrame();
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
            // This isolated legacy fixture ordinarily invokes special objects
            // after interactions. For the help-to-Link handoff, the native
            // special-object phase must not consume newly installed input.
            if (helpInputOnEntry || impa.HelpSimulatedInputActive) _roomEvents.UpdateFrame();
            else _roomEvents.Update(1.0 / 60.0);
            if (helpInputOnEntry) _transitions.CheckRoomExit(_player);
            // this isolated event fixture explicitly supplies the shared tails.
            _player.PublishNativeWalkAnimation();
            if (!_roomEvents.ObjectUpdateSuspended)
                _entities.UpdateNativeFollowingLinkObject(_player);
            _sound.Tick();
        }
    }

    [Godot.IgnoreMember]
    private void ValidateMakuSproutRescueCutscene()
    {
        const int group = 1;
        const int roomId = 0x38;
        MakuSproutRescueEvent rescue = _roomEvents.Get<MakuSproutRescueEvent>();
        MakuSproutRescueDatabase database = rescue.Database;
        MakuSproutRescueDatabaseEventRecord record = database.Record;
        var gateRom = ValidationRom.LoadCleanUs(OracleGame.Ages).Span;
        const int gateBank = 0x0a * 0x4000;
        for (int subId = 0; subId < 2; subId++)
        for (int state = 0; state < 4; state++)
        {
            var phase = database.GatePhase(subId, state);
            int tiles = gateBank + (state >= 2 ? 0x1fa2 : state == 0 && subId == 1 ? 0x1f99 : 0x1f90);
            int puffs = gateBank + 0x1fab + state * 9;
            FailIf(phase.Interleaved != ((state & 1) == 0) || phase.Tiles.Length != gateRom[tiles] ||
                phase.Puffs.Length != gateRom[puffs], $"Maku gate subtype {subId} phase {state}: source table shape.");
            for (int i = 0; i < phase.Tiles.Length; i++)
            {
                int at = tiles + 1 + i * 4;
                FailIf(phase.Tiles[i] != new MakuGateTile(gateRom[at], gateRom[at + 1], gateRom[at + 2], gateRom[at + 3]),
                    $"Maku gate subtype {subId} phase {state}: source tile {i}.");
            }
            for (int i = 0; i < phase.Puffs.Length; i++)
                FailIf(phase.Puffs[i] != new Vector2(gateRom[puffs + 2 + i * 2], gateRom[puffs + 1 + i * 2]),
                    $"Maku gate subtype {subId} phase {state}: source puff order {i}.");
        }
        var roomDatabase = new MakuSproutRoomDatabase();
        MakuSproutRoomRecord roomRecord = roomDatabase.Record;
        int originalState = _saveData.MakuTreeState;
        int originalMapText = _saveData.MakuMapTextPast;
        bool originalLinked = _saveData.IsLinkedGame;
        bool originalFinished =
            _saveData.HasGlobalFlag(roomRecord.FinishedFlag);
        bool originalSaved = _saveData.HasGlobalFlag(record.SavedFlag);
        bool originalAdvice = _saveData.HasGlobalFlag(record.AdviceFlag);
        bool originalRoom80 = _saveData.HasRoomFlag(group, roomId, (byte)record.RoomFlag);
        bool originalPresentSwap = _saveData.HasRoomFlag(
            0, 0x38, OracleSaveData.RoomFlagLayoutSwap);
        bool originalPastSwap = _saveData.HasRoomFlag(
            1, 0x48, OracleSaveData.RoomFlagLayoutSwap);

        _saveData.SetGlobalFlag(record.SavedFlag, false);
        _saveData.SetGlobalFlag(record.AdviceFlag, false);
        _saveData.SetRoomFlag(group, roomId, (byte)record.RoomFlag, false);
        _saveData.SetMakuTreeState(0);
        LoadValidationRoom(group, roomId);
        FailIf(
            rescue.HasState || _roomEvents.Active,
            "Room 1:38 rescue ignored its wMakuTreeState $01/$02 predicate.");

        _saveData.SetMakuTreeState(1);
        _saveData.SetGlobalFlag(roomRecord.FinishedFlag, false);
        ValidationCutsceneTrace trace = new ValidationCutsceneTrace();
        _roomEvents.CommandTraceSink = trace;
        _sound.ClearPlayRequestAudit();
        LoadValidationRoom(group, roomId);
        FailIf(
            !rescue.HasState || rescue.Stage != MakuSproutRescueEventStage.Running,
            "Room 1:38 did not start the unsaved Maku Sprout rescue at state $01.");

        FailIf(_entities.InteractionSlots.Resolve(2) is not NativeEventScriptNpcRoomEntity { NativeInitializationPending: true } ||
            _entities.InteractionSlots.Resolve(3) is not MakuLinkStatueRoomEntity ||
            _entities.InteractionSlots.Resolve(4) is not null || rescue.BlocksGameplay,
            "Room 1:38 must retain only its original placed, uninitialized slots before the object pass.");
        // The real entrance starts below the controller. Starting in its
        // collision rectangle skips the observable state5 signal when the
        // source checkcollided opcode continues on the same update.
        // Use the nearby ordinary floor, not the incoming warp tile.
        _player.WarpTo(new Vector2(0x58, 0x58));
        _player.Face(Vector2I.Down);
        FailIf(_collision.Collides(_player.Position), "Rescue trigger fixture needs clear floor below the controller.");
        StepGameplayUpdates(1, Vector2.Zero);

        MakuSproutRescueDatabaseActorRecord sproutActor = database.Actors["Sprout"];
        MakuSproutRescueDatabaseActorRecord leftActor = database.Actors["MoblinLeft"];
        MakuSproutRescueDatabaseActorRecord rightActor = database.Actors["MoblinRight"];
        NpcCharacter? initialSprout = _entities.Entities<NpcCharacter>().SingleOrDefault(
            npc => npc.Record.Id == sproutActor.Id && npc.Record.SubId == sproutActor.SubId);
        NpcCharacter? initialLeft = _entities.Entities<NpcCharacter>().SingleOrDefault(
            npc => npc.Record.Id == leftActor.Id && npc.Record.SubId == leftActor.SubId);
        NpcCharacter? initialRight = _entities.Entities<NpcCharacter>().SingleOrDefault(
            npc => npc.Record.Id == rightActor.Id && npc.Record.SubId == rightActor.SubId);
        FailIf(
            initialSprout is null || initialLeft is null || initialRight is null ||
            database.FearfulSproutAnimation == sproutActor.DownAnimation ||
            initialSprout.CurrentScriptAnimationSource != database.FearfulSproutAnimation ||
            initialLeft.CurrentScriptAnimationSource == leftActor.LeftAnimation ||
            initialRight.CurrentScriptAnimationSource != rightActor.RightAnimation ||
            !rescue.BlocksGameplay || !rescue.ScreenTransitionsDisabled ||
            rescue.CutsceneState != 0 ||
            _entities.Entities<ArrowMoblinCharacter>().Any(enemy => enemy.Record.Id == EnemyId.MaskedMoblin),
            "Room 1:38 exposed its ordinary sprout frame before the rescue's " +
            "state-0 sprout/controller/Moblin initialization completed.");

        StepGameplayUpdates(1, Vector2.Zero);
        FailIf(initialLeft!.CurrentScriptAnimationSource != leftActor.LeftAnimation,
            "Room 1:38 earlier Moblin slot must initialize on the next visit.");

        bool movedToTrigger = false;
        bool killedFirst = false;
        bool killedSecond = false;
        bool sawOneEnemyText = false;
        bool movedToEdge = false;
        bool sawUpFacingMakuDialogue = false;
        bool sawBottomExitDialogue = false;
        var textIds = new HashSet<int>();
        for (int frame = 0; frame < 5000 && rescue.HasState; frame++)
        {
            Vector2 movement = !movedToTrigger && rescue.CutsceneState == 5 ? Vector2.Up : Vector2.Zero;
            StepGameplayUpdates(1, movement);
            if (rescue.CutsceneState >= 6) movedToTrigger = true;

            List<ArrowMoblinCharacter> moblins =
                _entities.Entities<ArrowMoblinCharacter>().Where(enemy => enemy.Record.Id == EnemyId.MaskedMoblin).ToList();
            if (!killedFirst && moblins.Count == 2 && !moblins[0].InitializationPending)
            {
                ArrowMoblinCharacter moblin = moblins[0];
                _entities.ApplySwordHit(moblin.CollisionBounds.Grow(1), moblin.Position);
                _entities.ResolvePostObjectCollisions(_player);
                killedFirst = moblin.Health == 0;
            }
            if (sawOneEnemyText && !killedSecond && moblins.Count == 1)
            {
                ArrowMoblinCharacter moblin = moblins[0];
                _entities.ApplySwordHit(moblin.CollisionBounds.Grow(1), moblin.Position);
                _entities.ResolvePostObjectCollisions(_player);
                killedSecond = moblin.Health == 0;
            }

            if (_dialogue.IsOpen)
            {
                if (_dialogue.SourceTextId is int textId)
                {
                    textIds.Add(textId);
                    sawOneEnemyText |= textId == 0x05d1;
                    if (textId == 0x05d3)
                        sawUpFacingMakuDialogue = _player.FacingVector == Vector2I.Up;
                    if (textId == 0x05d4)
                        sawBottomExitDialogue = _dialogue.Position.Y == 96;
                }
                _dialogue.Close();
            }

            if (!movedToEdge && _saveData.HasGlobalFlag(record.SavedFlag))
            {
                _player.WarpTo(new Vector2(0x50, 0x7a));
                movedToEdge = true;
            }
        }

        int[] requiredTextIds =
        [
            0x1202, 0x05d0, 0x1203, 0x05d1, 0x05d2,
            0x05d3, 0x05d6, 0x05d4
        ];
        Vector2 GatePoint(int packed) => new(
            (packed & 0x0f) * OracleRoomData.MetatileSize + 8,
            (packed >> 4) * OracleRoomData.MetatileSize + 8);
        FailIf(
            rescue.HasState || rescue.Stage != MakuSproutRescueEventStage.Completed ||
            !movedToTrigger || !killedFirst || !killedSecond || !movedToEdge ||
            !sawUpFacingMakuDialogue || !sawBottomExitDialogue ||
            requiredTextIds.Any(id => !textIds.Contains(id)) ||
            !_saveData.HasGlobalFlag(record.SavedFlag) ||
            !_saveData.HasGlobalFlag(record.AdviceFlag) ||
            _saveData.MakuTreeState != 2 || _saveData.MakuMapTextPast != record.MapTextLow ||
            !_saveData.HasRoomFlag(group, roomId, (byte)record.RoomFlag) ||
            _saveData.HasRoomFlag(0, 0x38, OracleSaveData.RoomFlagLayoutSwap) ||
            !_saveData.HasRoomFlag(1, 0x48, OracleSaveData.RoomFlagLayoutSwap) ||
            _currentRoom.GetMetatile(GatePoint(record.GateLeft)) != record.ClearTile ||
            _currentRoom.GetMetatile(GatePoint(record.GateInnerLeft)) != record.ClearTile ||
            _currentRoom.GetMetatile(GatePoint(record.GateInnerRight)) != record.ClearTile ||
            _currentRoom.GetMetatile(GatePoint(record.GateRight)) != record.ClearTile ||
            _sound.PlayRequestsFor(SoundId.SndDing) != 4 ||
            _sound.PlayRequestsFor(SoundId.SndDoorClose) != 4 ||
            _roomCamera.Offset != Vector2.Zero,
            "Room 1:38 did not complete its Moblin fight, dialogue, four gate phases, " +
            "up-facing Link handoff, lower exit textbox, music/flag/layout mutations, " +
            "or final screen-edge release. " +
            $"state={rescue.CutsceneState}, stage={rescue.Stage}, killed={killedFirst}/{killedSecond}, " +
            $"enemies={string.Join(';', _entities.Entities<ArrowMoblinCharacter>().Select(enemy => $"{enemy.Record.Id:x2}:{enemy.State}:{enemy.Health}:{enemy.KnockbackCounter}:{enemy.NativeHitPending}"))}, " +
            $"texts={string.Join(',', textIds.Select(id => id.ToString("x4")))}.");

        StageAcceptedVerticalEdgeWarp(Vector2I.Down);
        FailIf(
            !IsTransitioning || _transitions.ScrollActive ||
            _activeGroup != group || _currentRoom.Id != roomId,
            "Room 1:38's unlocked bottom edge did not start its $03 exit warp.");
        AdvanceTopDownEdgeWarpToRoomLoad();
        FailIf(
            _activeGroup != group || _currentRoom.Id != 0x48,
            "Room 1:38's bottom exit did not load past room 1:48.");
        UpdateRoomWarpTransition(
            RoomTransitionController.RoomLoadRevealCompletionFrame / 60.0);
        UpdateRoomWarpTransition(RoomTransitionController.WarpEnterFrames / 60.0);
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        TimePortal? returnPortal = _entities.Entities<TimePortal>().SingleOrDefault();
        FailIf(
            IsTransitioning || _activeGroup != group || _currentRoom.Id != 0x48 ||
            returnPortal is null || returnPortal.Record.SubId != 0x02 ||
            returnPortal.Position != new Vector2(0x58, 0x48) ||
            !returnPortal.Active ||
            _currentRoom.GetMetatile(returnPortal.Position) != 0xd7 ||
            _saveData.HasTreasure(TreasureId.SeedSatchel),
            "The post-rescue layout swap did not expose and activate room 1:48's " +
            "$e1:$02 portal for a Seed-Satchel-less Link.");

        string[] scripts = trace.Entries
            .Where(entry => entry.Phase == CutsceneCommandTracePhase.Started)
            .Select(entry => entry.Source.Script)
            .Distinct()
            .ToArray();
        string[] requiredScripts =
        [
            "makuSprout_subid01Script", "interaction6b_subid04Script",
            "moblin_subid00Script", "moblin_subid01Script"
        ];
        FailIf(
            requiredScripts.Any(script => !scripts.Contains(script)) ||
            trace.Entries.Any(entry => entry.Source.SourceLine <= 0),
            "Room 1:38 importer-generated command trace lost source ownership.");

        LoadValidationRoom(group, roomId);
        NpcCharacter? savedSprout = _npcNodes.Find(npc =>
            npc.Record.Id == record.SproutId && npc.Record.SubId == record.SproutSubId);
        FailIf(
            rescue.HasState || _roomEvents.Active || savedSprout is null ||
            savedSprout.TextId != record.PostTextId ||
            savedSprout.Message != record.PostText ||
            _currentRoom.GetMetatile(GatePoint(record.GateLeft)) != record.ClearTile,
            "Room 1:38 saved re-entry retriggered or lost TX_05d5/the cleared gate.");

        var enemyDatabase = new EnemyDatabase(AgesGameContent.AssetRoot);
        ImportedEnemyDefinition masked = EnemyDefinitionDatabase.For(AgesGameContent.AssetRoot).Get(EnemyId.MaskedMoblin);
        ArrowMoblinBehaviorProfile route = ArrowMoblinBehaviorProfile.For(AgesGameContent.AssetRoot);
        EnemyArrowRecord arrowRecord = EnemyArrowDatabase.For(AgesGameContent.AssetRoot).Record;
        FailIf(
            masked is not
            { Id: EnemyId.MaskedMoblin, SubId: 0, RadiusY: 6, RadiusX: 6,
              DamageQuarters: 2, Health: 2, Animations.Length: 4 } ||
            route is not { SpeedRaw: ObjectSpeed.Speed80, MoveCounterBase: 0x30,
                MoveCounterMask: 0x3f, TurnWait: 8 } ||
            arrowRecord is not
            { DamageQuarters: 2, SpeedRaw: ObjectSpeed.Speed200 },
            "The dynamically-created masked Moblin/enemy-arrow records diverged from source.");
        var deflectedArrow = new EnemyArrowProjectile();
        deflectedArrow.Initialize(
            arrowRecord, _currentRoom, _runtimeState, new Vector2(0x50, 0x40), ObjectAngle.Right);
        deflectedArrow.InitializeFlight();
        FailIf(
            !deflectedArrow.DeflectWithSword() ||
            deflectedArrow.State != HostileProjectileState.Flying || !deflectedArrow.NativeHitPending,
            "PART_ENEMY_ARROW must publish the sword hit before its next PART dispatch.");
        deflectedArrow.UpdateFrame(_player);
        FailIf(deflectedArrow.State != HostileProjectileState.Bouncing || deflectedArrow.Counter != 0x20,
            "PART_ENEMY_ARROW did not enter its shared 32-update sword-bounce state on the next update.");
        for (int frame = 0; frame < 31; frame++)
            deflectedArrow.UpdateFrame(_player);
        FailIf(
            deflectedArrow.Finished || deflectedArrow.Counter != 1 ||
            deflectedArrow.ZFixed == 0,
            "PART_ENEMY_ARROW ended before its $20 SPEED_40 -$00e0/$0e bounce completed.");
        deflectedArrow.UpdateFrame(_player);
        FailIf(!deflectedArrow.Finished, "PART_ENEMY_ARROW did not delete on bounce counter zero.");
        deflectedArrow.Free();

        NpcCharacter LoadAdviceSprout(int state, bool linked)
        {
            if (_dialogue.IsOpen)
                _dialogue.Close();
            _interactions.Update(0.0, _player);
            _saveData.SetMakuTreeState(state);
            _saveData.SetLinkedGame(linked);
            _saveData.SetGlobalFlag(roomRecord.FinishedFlag, false);
            LoadValidationRoom(group, roomId);
            _player.WarpTo(new Vector2(
                roomRecord.SproutX,
                roomRecord.SproutY + 0x10));
            _player.Face(Vector2I.Up);
            return _entities.Entities<NpcCharacter>().Single(npc =>
                npc.Record.Id == roomRecord.SproutId &&
                npc.Record.SubId == roomRecord.SproutSubId);
        }

        void CheckOpenAdvice(
            NpcCharacter sprout,
            MakuSproutDialogue expected,
            string scenario)
        {
            FailIf(
                !_interactions.TryInteract(_player) ||
                !_dialogue.IsOpen ||
                sprout.TextId != expected.TextId ||
                DialogueBox.PlainText(_dialogue.CurrentMessage) !=
                    DialogueBox.PlainText(expected.Message) ||
                _dialogue.Position.Y != 96 ||
                _saveData.MakuMapTextPast != (expected.TextId & 0xff),
                $"Room 1:38 Maku advice {scenario} did not use " +
                $"TX_{expected.TextId:x4}, textbox position 2, and its " +
                "past map-text byte.");
        }

        // this is the reported post-first-Essence state. It is mode $01:
        // animation $00 at rest, animation $01 while speaking, then the
        // source's one-update wait before returning to animation $00.
        MakuSproutAdviceRecord state3Advice = roomDatabase.GetAdvice(0x03);
        NpcCharacter adviceSprout = LoadAdviceSprout(0x03, linked: false);
        FailIf(
            adviceSprout.CurrentScriptAnimationSource !=
            roomRecord.SproutAnimation0,
            "Room 1:38 state $03 Maku Sprout did not begin in animation $00.");
        CheckOpenAdvice(
            adviceSprout,
            state3Advice.StandardFirst,
            "state $03 first talk");
        FailIf(
            adviceSprout.CurrentScriptAnimationSource !=
            roomRecord.SproutAnimation1,
            "Room 1:38 state $03 Maku Sprout did not use happy " +
            "animation $01 while speaking.");
        _dialogue.Close();
        _interactions.Update(0.0, _player);
        FailIf(
            adviceSprout.CurrentScriptAnimationSource !=
            roomRecord.SproutAnimation1,
            "Room 1:38 state $03 Maku Sprout skipped its one-update " +
            "post-text happy-animation wait.");
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            adviceSprout.CurrentScriptAnimationSource !=
            roomRecord.SproutAnimation0,
            "Room 1:38 state $03 Maku Sprout did not restore animation $00.");

        // mode $00 keeps the distressed pose and changes to base+1 after the
        // first talk in this room instance.
        MakuSproutAdviceRecord state6Advice = roomDatabase.GetAdvice(0x06);
        adviceSprout = LoadAdviceSprout(0x06, linked: false);
        FailIf(
            adviceSprout.CurrentScriptAnimationSource !=
            roomRecord.SproutAnimation2,
            "Room 1:38 state $06 Maku Sprout did not begin in " +
            "distressed animation $02.");
        CheckOpenAdvice(
            adviceSprout,
            state6Advice.StandardFirst,
            "state $06 first talk");
        _dialogue.Close();
        _interactions.Update(0.0, _player);
        CheckOpenAdvice(
            adviceSprout,
            state6Advice.StandardRepeat,
            "state $06 repeat talk");
        _dialogue.Close();
        _interactions.Update(0.0, _player);
        FailIf(
            adviceSprout.CurrentScriptAnimationSource !=
            roomRecord.SproutAnimation2,
            "Room 1:38 state $06 Maku Sprout lost its distressed pose.");

        // mode $02 also changes to base+1 after the first talk, but remains in
        // ordinary animation $00.
        MakuSproutAdviceRecord state8Advice = roomDatabase.GetAdvice(0x08);
        adviceSprout = LoadAdviceSprout(0x08, linked: false);
        CheckOpenAdvice(
            adviceSprout,
            state8Advice.StandardFirst,
            "state $08 first talk");
        _dialogue.Close();
        _interactions.Update(0.0, _player);
        CheckOpenAdvice(
            adviceSprout,
            state8Advice.StandardRepeat,
            "state $08 repeat talk");
        _dialogue.Close();
        _interactions.Update(0.0, _player);
        FailIf(
            adviceSprout.CurrentScriptAnimationSource !=
            roomRecord.SproutAnimation0,
            "Room 1:38 state $08 Maku Sprout did not retain animation $00.");

        // state $10 has a unique branch: linked games use mode $00 and add
        // $20 to TX_058a, producing TX_05aa/TX_05ab.
        MakuSproutAdviceRecord state10Advice = roomDatabase.GetAdvice(0x10);
        adviceSprout = LoadAdviceSprout(0x10, linked: true);
        FailIf(
            adviceSprout.CurrentScriptAnimationSource !=
            roomRecord.SproutAnimation2,
            "Room 1:38 linked state $10 did not select mode $00.");
        CheckOpenAdvice(
            adviceSprout,
            state10Advice.LinkedFirst,
            "linked state $10 first talk");
        _dialogue.Close();
        _interactions.Update(0.0, _player);
        CheckOpenAdvice(
            adviceSprout,
            state10Advice.LinkedRepeat,
            "linked state $10 repeat talk");
        _dialogue.Close();
        _interactions.Update(0.0, _player);

        // the room's second source object is a silent Link statue which
        // deletes itself unless GLOBALFLAG_FINISHEDGAME is set.
        _saveData.SetLinkedGame(false);
        _saveData.SetMakuTreeState(0x03);
        _saveData.SetGlobalFlag(roomRecord.FinishedFlag, false);
        LoadValidationRoom(group, roomId);
        FailIf(_entities.InteractionSlots.Resolve(3) is not MakuLinkStatueRoomEntity { Initialized: false },
            "Room 1:38 must allocate $6b:$15 before checking GLOBALFLAG_FINISHEDGAME.");
        StepGameplayUpdates(1, Vector2.Zero);
        FailIf(_entities.InteractionSlots.Resolve(3) is not null ||
            _entities.Entities<NpcCharacter>().Any(npc => npc.Record.Id == roomRecord.StatueId &&
                npc.Record.SubId == roomRecord.StatueSubId),
            "Room 1:38 $6b:$15 must delete on its state-zero visit when the game is unfinished.");

        _saveData.SetGlobalFlag(roomRecord.FinishedFlag);
        LoadValidationRoom(group, roomId);
        FailIf(_entities.InteractionSlots.Resolve(3) is not MakuLinkStatueRoomEntity { Initialized: false },
            "Room 1:38 finished-game statue must also begin in its placed state-zero slot.");
        StepGameplayUpdates(1, Vector2.Zero);
        List<NpcCharacter> placedInteractions = _entities.Entities<NpcCharacter>()
            .Where(npc =>
                npc.Record.Id == roomRecord.SproutId ||
                npc.Record.Id == roomRecord.StatueId)
            .ToList();
        NpcCharacter? statue = placedInteractions.SingleOrDefault(npc =>
            npc.Record.Id == roomRecord.StatueId &&
            npc.Record.SubId == roomRecord.StatueSubId);
        Vector2 statuePosition = new(
            roomRecord.StatueX, roomRecord.StatueY);
        Vector2[] statueQuadrants =
        [
            statuePosition + new Vector2(-4, -4),
            statuePosition + new Vector2(4, -4),
            statuePosition + new Vector2(-4, 4),
            statuePosition + new Vector2(4, 4)
        ];
        FailIf(
            placedInteractions.Count != 2 ||
            placedInteractions[0].Record.Id != roomRecord.SproutId ||
            placedInteractions[1].Record.Id != roomRecord.StatueId ||
            statue is null ||
            statue.Position != statuePosition ||
            statue.CurrentScriptAnimationSource !=
                roomRecord.StatueNormalAnimation ||
            statue.BodyBounds.Size != new Vector2(20, 16) ||
            !statue.CurrentAnimationUsesColor(roomDatabase.StatuePalette[1]) ||
            statueQuadrants.Any(point => !_currentRoom.IsSolid(point)),
            "Room 1:38 postgame $6b:$15 lost source order, position, " +
            "animation $04, $080a radii, PALH_c7, or collision $0f.");
        _player.WarpTo(statuePosition + new Vector2(0, 0x10));
        _player.Face(Vector2I.Up);
        FailIf(
            _entities.FindTalkTarget(_player) is not null,
            "Room 1:38 postgame $6b:$15 incorrectly became talkable.");

        if (_dialogue.IsOpen)
            _dialogue.Close();
        _interactions.Update(0.0, _player);
        _saveData.SetMakuTreeState(originalState);
        _saveData.SetMakuMapTextPast(originalMapText);
        _saveData.SetLinkedGame(originalLinked);
        _saveData.SetGlobalFlag(roomRecord.FinishedFlag, originalFinished);
        _saveData.SetGlobalFlag(record.SavedFlag, originalSaved);
        _saveData.SetGlobalFlag(record.AdviceFlag, originalAdvice);
        _saveData.SetRoomFlag(group, roomId, (byte)record.RoomFlag, originalRoom80);
        _saveData.SetRoomFlag(
            0, 0x38, OracleSaveData.RoomFlagLayoutSwap, originalPresentSwap);
        _saveData.SetRoomFlag(
            1, 0x48, OracleSaveData.RoomFlagLayoutSwap, originalPastSwap);
        _roomEvents.CommandTraceSink = null;

        GD.Print("Validated room 1:38 Maku Sprout interactions: exact state/flag predicate, " +
            "pre-display state-0 actor initialization, four typed script owners, " +
            "synchronized jumping Moblins, dynamic masked-Moblin " +
            "combat and one-enemy branch, Link approach/reposition, four interleaved gate " +
            "bursts with shake/sounds, advice/saved/map-text/layout persistence, room music " +
            "restore, final DIR_UP waypoint, lower TX_05d4, screen-edge transition lock, " +
            "bottom exit to the active 1:48 $e1:$02 portal, TX_05d5, all advice modes and " +
            "linked offsets, one-update talk animation, plus the postgame $6b:$15 statue.");
    }

    [Godot.IgnoreMember]
    private void ValidateMakuTreeSavedCutscene()
    {
        const int group = 0;
        const int room = 0x38;
        MakuTreeSavedEvent savedEvent = _roomEvents.Get<MakuTreeSavedEvent>();
        MakuTreeSavedDatabase database = savedEvent.Database;
        SavedEventRecord record = database.Record;
        int originalState = _saveData.MakuTreeState;
        int originalMapText = _saveData.MakuMapTextPresent;
        int originalSatchelX = _saveData.MakuTreeSeedSatchelXPosition;
        byte originalRoomFlags = _saveData.GetRoomFlags(group, room);
        bool originalAdvice = _saveData.HasGlobalFlag(record.AdviceFlag);
        var inventorySnapshot = new byte[0x36];
        _saveData.ReadWramBytes(AgesWramAddress.wInventoryB, inventorySnapshot);

        _saveData.SetMakuTreeState(1);
        _saveData.SetRoomFlag(group, room, OracleSaveData.RoomFlagLayoutSwap, false);
        _saveData.SetRoomFlag(group, room, OracleSaveData.RoomFlagItem, false);
        _saveData.SetRoomFlag(group, room, OracleSaveData.RoomFlag80, false);
        _saveData.SetGlobalFlag(record.AdviceFlag, false);
        _saveData.SetMakuMapTextPresent(0);
        LoadValidationRoom(group, room);
        FailIf(
            savedEvent.HasState,
            "Room 0:38 adult Maku Tree event ignored its wMakuTreeState=$02 predicate.");

        _saveData.SetMakuTreeState(2);
        ValidationCutsceneTrace trace = new ValidationCutsceneTrace();
        _roomEvents.CommandTraceSink = trace;
        _sound.ClearPlayRequestAudit();
        LoadValidationRoom(group, room);
        _player.WarpTo(new Vector2(0x50, 0x4d));
        _player.Face(Vector2I.Up);
        NpcCharacter tree = _entities.Entities<NpcCharacter>().Single(npc =>
            npc.Record.Id == record.InteractionId && npc.Record.SubId == record.SubId);
        FailIf(!savedEvent.HasState || tree.NativeState is not { } nativeTree ||
            tree.NativeState[0x44] != 0 || _entities.EntityAdapters<MakuFlowerRoomEntity>().Any(),
            "Room 0:38 must reserve its physical state-zero tree without allocating the flower early.");
        StepRoomEventFrames(1);
        FailIf(
            !savedEvent.HasState || savedEvent.BlocksGameplay || !tree.Active ||
            tree.Position != new Vector2(0x50, 0x40) ||
            tree.CurrentAnimationTextureSize.X <= 32 ||
            tree.CurrentAnimationTextureSize.Y <= 32 ||
            tree.NativeState![0x42] != 2 || tree.NativeState[0x40] != 0x81 ||
            _entities.EntityAdapters<MakuFlowerRoomEntity>().SingleOrDefault() is not { } flower ||
            flower.Npc.NativeState![0x40] != 0x81,
            "Room 0:38 did not initialize its native subid-$02 tree and related flower on the first visit.");

        StepRoomEventFrames(2);
        FailIf(
            !savedEvent.ButtonSensitive || savedEvent.CurrentCommandIndex != 6 ||
            savedEvent.BlocksGameplay || _sound.ActiveMusic != record.Music,
            "makuTree_subid02Script_body did not reach its initial A-button wait with Maku music.");
        FailIf(
            !_interactions.TryInteract(_player),
            "The normal A-button target path could not reach the adult Maku Tree.");
        // exercise the helper's lower Link-X band after the real centered
        // interaction point has routed A to pressedAButton.
        _player.WarpTo(new Vector2(0x45, 0x4d));

        var textIds = new List<int>();
        int handledTextStarts = 0;
        int choiceCount = 0;
        for (int frame = 0; frame < 5000; frame++)
        {
            StepRoomEventFrames(1);
            CutsceneCommandTraceEntry[] textStarts = trace.Entries.Where(entry =>
                entry.Phase == CutsceneCommandTracePhase.Started &&
                entry.Source.Opcode == "showtext").ToArray();
            if (_dialogue.IsOpen && textStarts.Length > handledTextStarts)
            {
                CutsceneCommandTraceEntry started = textStarts[handledTextStarts++];
                CutsceneCommand command =
                    database.Commands[started.Source.CommandIndex];
                FailIf(
                    command is not CutsceneShowTextCommand,
                    "Saved Maku Tree showtext trace did not resolve to typed text metadata.");
                var text = (CutsceneShowTextCommand)command;
                textIds.Add(text.TextId);
                FailIf(
                    _dialogue.Position.Y != 96,
                    $"Saved Maku Tree TX_{text.TextId:x4} ignored its \\pos(2) textbox.");
                if (text.TextId == 0x054a)
                {
                    _dialogue.SubmitChoiceForValidation(choiceCount++ == 0 ? 0 : 1);
                }
                else
                {
                    _dialogue.Close();
                }
            }

            GroundTreasurePickup? falling =
                _entities.Entities<GroundTreasurePickup>().SingleOrDefault();
            if (savedEvent.CurrentCommandIndex == 60 &&
                !savedEvent.BlocksGameplay && falling?.State ==
                    PickupState.Waiting)
            {
                break;
            }
        }

        int[] expectedTexts =
        [
            0x0542, 0x0543, 0x0544, 0x0545, 0x0546, 0x0547,
            0x0548, 0x0549, 0x054a,
            0x0548, 0x0549, 0x054a,
            0x054b, 0x054c, 0x054d, 0x054e, 0x054f, 0x0550, 0x0561
        ];
        GroundTreasurePickup dropped =
            _entities.Entities<GroundTreasurePickup>().Single();
        FailIf(
            !textIds.SequenceEqual(expectedTexts) || choiceCount != 2 ||
            savedEvent.CurrentCommandIndex != 60 || savedEvent.BlocksGameplay ||
            _player.CutsceneControlled ||
            !_saveData.HasGlobalFlag(record.AdviceFlag) ||
            _saveData.MakuMapTextPresent != record.MapTextLow ||
            !_saveData.HasRoomFlag(group, room, OracleSaveData.RoomFlag80) ||
            _saveData.HasRoomFlag(group, room, OracleSaveData.RoomFlagItem) ||
            _saveData.MakuTreeSeedSatchelXPosition != record.LowerBandX ||
            dropped.Record.TreasureObject != record.FallingTreasureObject ||
            dropped.Position != new Vector2(record.LowerBandX, record.DropY) ||
            dropped.Record.SpawnMode != 2 || dropped.Record.GrabMode != 1 ||
            dropped.Record.InventoryWrite !=
                GroundTreasureInventoryWrite.TreasureObject ||
            dropped.Record.RoomFlagTiming !=
                GroundTreasureRoomFlagTiming.OnActivation ||
            dropped.Record.DialogueTiming !=
                GroundTreasureDialogueTiming.BeforeGrab ||
            dropped.Record.CompletionOwner !=
                GroundTreasureCompletionOwner.SharedInteraction ||
            dropped.State != PickupState.Waiting ||
            dropped.ZFixed != 0 ||
            _sound.PlayRequestsFor(record.SpawnSound) != 1 ||
            _sound.PlayRequestsFor(record.LandingSound) != record.BounceCount,
            "Room 0:38 did not preserve the explanation repeat, advice state, " +
            "dynamic Satchel X selection, 40-update fall, or two landing cues.");

        _player.WarpTo(new Vector2(0x50, 0x4d));
        _player.Face(Vector2I.Up);
        FailIf(
            !_interactions.TryInteract(_player),
            "The normal A-button target path could not reach the adult Maku Tree NPC loop.");
        StepRoomEventFrames(1);
        FailIf(
            !_dialogue.IsOpen || _dialogue.Position.Y != 96 ||
            database.Commands[savedEvent.CurrentCommandIndex - 1]
                is not CutsceneShowTextCommand { TextId: 0x054f },
            "The completed adult Maku Tree NPC loop did not repeat bottom TX_054f.");
        _dialogue.Close();
        StepRoomEventFrames(31);

        // leave before collecting. Room bit $80 and wMakuTreeSeedSatchelXPosition
        // must recreate var03=$03 instantly at $58 on the next entry.
        LoadValidationRoom(0, 0x39);
        LoadValidationRoom(group, room);
        StepRoomEventFrames(1);
        GroundTreasurePickup respawned =
            _entities.Entities<GroundTreasurePickup>().Single();
        FailIf(
            respawned.Record.TreasureObject != record.RespawnTreasureObject ||
            respawned.Position != new Vector2(record.LowerBandX, record.RespawnY) ||
            respawned.Record.SpawnMode != 0 ||
            respawned.Record.GrabMode != 1 ||
            respawned.Record.InventoryWrite !=
                GroundTreasureInventoryWrite.TreasureObject ||
            respawned.Record.RoomFlagTiming !=
                GroundTreasureRoomFlagTiming.OnActivation ||
            respawned.Record.CompletionOwner !=
                GroundTreasureCompletionOwner.SharedInteraction,
            "The uncollected Seed Satchel did not respawn from persisted room bit $80/X data.");
        StepRoomEventFrames(2);
        FailIf(
            savedEvent.CurrentCommandIndex != 60 ||
            respawned.State != PickupState.Waiting ||
            _dialogue.IsOpen,
            "Satchel re-entry retriggered the full adult-tree conversation or delayed var03=$03.");

        int emberSeedsBefore = _inventory.EmberSeeds;
        _sound.ClearPlayRequestAudit();
        _player.WarpTo(respawned.Position);
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            _interactions.GroundTreasures.Active != respawned ||
            !_saveData.HasRoomFlag(group, room, OracleSaveData.RoomFlagItem) ||
            _inventory.SeedSatchelLevel != 1 ||
            _inventory.EmberSeeds != Math.Max(emberSeedsBefore, 0x20) ||
            !_dialogue.IsOpen ||
            _sound.PlayRequestsFor(SoundId.SndGetItem) != 1,
            "Touching the respawned Satchel did not grant its level, 20 Ember Seeds, " +
            $"$20, text, and sound (tracked={ReferenceEquals(_interactions.GroundTreasures.Active, respawned)}, " +
            $"flag={_saveData.HasRoomFlag(group, room, OracleSaveData.RoomFlagItem)}, " +
            $"level={_inventory.SeedSatchelLevel}, seeds={_inventory.EmberSeeds}/" +
            $"{emberSeedsBefore}, dialogue={_dialogue.IsOpen}, " +
            $"sounds={_sound.PlayRequestsFor(SoundId.SndGetItem)}).");
        _interactions.Update(1.0 / 60.0, _player);
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            !respawned.Held || _player.IsHoldingItemOneHand ||
            respawned.Position != _player.Position + new Vector2(-4, -14) ||
            _sound.PlayRequestsFor(SoundId.SndGetItem) != 2,
            "Seed Satchel collection did not use grab mode $01 and its -4/-14 offset.");
        InitializeGetItemStateForValidation();
        FailIf(!_player.IsHoldingItemOneHand, "State04 initialization must apply the Satchel's one-hand pose.");
        _dialogue.Close();
        _player.AdvanceApplicationUpdate();
        _interactions.Update(1.0 / 60.0, _player);
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            _player.IsHoldingItemOneHand ||
            _entities.Entities<GroundTreasurePickup>().Count != 0,
            "Closing the Seed Satchel text did not release Link and delete INTERAC_TREASURE.");
        LoadValidationRoom(group, room);
        StepRoomEventFrames(3);
        FailIf(
            _entities.Entities<GroundTreasurePickup>().Count != 0 ||
            savedEvent.CurrentCommandIndex != 60 || _dialogue.IsOpen,
            "Collected room-$20 Satchel respawned or retriggered the first conversation.");
        tree = _entities.Entities<NpcCharacter>().Single(npc =>
            npc.Record.Id == record.InteractionId &&
            npc.Record.SubId == record.SubId);
        ValidateInteractiveInfiniteScriptCancellation(
            savedEvent,
            tree,
            "Saved Maku Tree");

        CutsceneCommandTraceEntry[] commandStarts = trace.Entries.Where(entry =>
            entry.Phase == CutsceneCommandTracePhase.Started &&
            entry.Source.Script == "makuTree_subid02Script_body").ToArray();
        FailIf(
            commandStarts.Any(entry => entry.Source.SourceLine <= 0) ||
            !commandStarts.Any(entry => entry.Source.Opcode == "jumpifroomflagset") ||
            !commandStarts.Any(entry => entry.Source.Opcode == "jumpiftextoptioneq") ||
            !commandStarts.Any(entry => entry.Source.Opcode == "checkabutton") ||
            !commandStarts.Any(entry => entry.Source.Opcode == "setmusic"),
            "Saved Maku Tree typed trace lost its source lines or new branch/input/music opcodes.");
        LoadValidationRoom(0, 0x39);
        _saveData.WriteWramBytes(AgesWramAddress.wInventoryB, inventorySnapshot);
        _saveData.CommitInventoryChange();

        _saveData.SetMakuTreeState(originalState);
        _saveData.SetMakuMapTextPresent(originalMapText);
        _saveData.SetMakuTreeSeedSatchelXPosition(originalSatchelX);
        _saveData.SetGlobalFlag(record.AdviceFlag, originalAdvice);
        _saveData.SetRoomFlag(
            group, room, OracleSaveData.RoomFlagLayoutSwap,
            (originalRoomFlags & OracleSaveData.RoomFlagLayoutSwap) != 0);
        _saveData.SetRoomFlag(
            group, room, OracleSaveData.RoomFlagItem,
            (originalRoomFlags & OracleSaveData.RoomFlagItem) != 0);
        _saveData.SetRoomFlag(
            group, room, OracleSaveData.RoomFlag80,
            (originalRoomFlags & OracleSaveData.RoomFlag80) != 0);
        _roomEvents.CommandTraceSink = null;

        GD.Print("Validated room 0:38 Maku Tree $87:$02: exact state predicate, " +
            "68-command typed NPC loop, fixed-bottom TX_0542-$0550/$0561 sequence, " +
            "Yes repeat/No continuation, five face animations, present-map advice state, " +
            "Link-relative Satchel X, persistent $80/X respawn, 40-update falling bounce, " +
            "SND_SOLVEPUZZLE/two SND_DROPESSENCE cues, room-$20 suppression, one-hand " +
            "collection, and shared infinite-script cancellation.");
    }

    [Godot.IgnoreMember]
    private void ValidateOrdinaryPastOldLadyAndIntroMonkeysPlacementRom()
    {
        foreach(int room in new[] {0x48,0x55,0x86,0x88})
        {
            ReinitializeGameplayForValidation();
            LoadValidationRoom(0,room);
            var dog=_entities.EntityAdapters<MamamuRoamingDogRoomEntity>().Single();
            int slot=_entities.InteractionSlots.RequireIndex(dog),at=0xd040+slot*256;
            var original=new BraceletRom(_currentRoom,_player.PrecisePosition,ObjectDirection.Up,0xff,game:OracleGame.Ages);
            original.LoadSave(_saveData);
            original[0xcc05]=2; original[0xcd00]=0;
            original.GeneratePlacementBuffer();
            original.ParseObjectAddress(NativeObjectStreamDatabase.For(AgesGameContent.AssetRoot).Root(0,room));
            var physical=TasObjectSlots.Capture(_gameplaySession!,_player,true).Slots["interaction"][slot].fields;
            foreach(var (field,offset) in new (string,int)[] { ("enabled",0),("id",1),("subid",2),("state",4) })
                FailIf(!physical.TryGetValue(field,out var value)||Convert.ToInt32(value)!=original[at+offset],
                    $"Placed roaming dog room0:{room:x2} {field} differs from actual parser.");
        }
        foreach (var (group,room,ids) in new (int Group,int Room,(int Id,int Sub)[] Ids)[]
        {
            (0,0x58,[(0x41,4)]),(0,0x67,[(0x41,3)]),(1,0x45,[(0x43,1)]),
            (1,0x58,[(0x4f,2),(0x36,0x0d)]),(1,0x65,[(0x4d,0x0a),(0x37,0x12)]),
            (1,0x68,[(0x43,2),(0x4e,0),(0x36,0x0c)]),
            (2,0xfd,[(0x68,1)]),(2,0xff,[(0x4e,2)])
        })
        {
            ReinitializeGameplayForValidation();
            LoadValidationRoom(group,room);
            var original=new BraceletRom(_currentRoom,_player.PrecisePosition,ObjectDirection.Up,0xff,game:OracleGame.Ages);
            original.LoadSave(_saveData);
            original[0xcc05]=2; original[0xcd00]=0;
            original.GeneratePlacementBuffer();
            original.ParseObjectAddress(NativeObjectStreamDatabase.For(AgesGameContent.AssetRoot).Root(group,room));
            foreach(var identity in ids)
            {
                var actors=_entities.EntityAdapters<NpcRoomEntity>().Where(n=>n.Npc.Record.Id==identity.Id&&n.Npc.Record.SubId==identity.Sub).ToArray();
                FailIf(actors.Length==0,$"Source room {group:x}:{room:x2} must allocate its ordinary NPC {identity.Id:x2}:{identity.Sub:x2}.");
                foreach(var actor in actors)
                {
                    int slot=_entities.InteractionSlots.RequireIndex(actor),at=0xd040+slot*256;
                    var physical=TasObjectSlots.Capture(_gameplaySession!,_player,true).Slots["interaction"][slot];
                    foreach(var (field,offset) in new (string,int)[] { ("enabled",0),("id",1),("subid",2),("state",4) })
                        FailIf(!physical.fields.TryGetValue(field,out var value)||Convert.ToInt32(value)!=original[at+offset],
                            $"Placed ordinary source NPC {identity.Id:x2}:{identity.Sub:x2} {field} differs.");
                }
            }
        }
        foreach (var (group,room,root,id,sub) in new[]
        {
            (1,0x74,0x60bb,AgesInteractionId.PastOldLady,0),
            (0,0x5a,0x5bd2,0x39,2),
            (0,0x5a,0x5bd2,0x39,3)
        })
        {
            ReinitializeGameplayForValidation();
            if(group==0) _saveData.SetGlobalFlag(GlobalFlag.IntroDone,false);
            LoadValidationRoom(group,room);
            var actor=_entities.EntityAdapters<NpcRoomEntity>().Single(n => n.Npc.Record.Id==id&&n.Npc.Record.SubId==sub);
            int slot=_entities.InteractionSlots.RequireIndex(actor),at=0xd040+slot*256;
            var original=new BraceletRom(_currentRoom,_player.PrecisePosition,ObjectDirection.Up,0xff,game:OracleGame.Ages);
            original.LoadSave(_saveData);
            original[0xcc05]=2;original[0xcd00]=0;
            original.GeneratePlacementBuffer();
            original.ParseObjectAddress(root);
            var physical=TasObjectSlots.Capture(_gameplaySession!,_player,true).Slots["interaction"][slot];
            foreach(var (field,offset) in new (string,int)[] { ("enabled",0),("id",1),("subid",2),("state",4) })
                FailIf(!physical.fields.TryGetValue(field,out var value)||Convert.ToInt32(value)!=original[at+offset],
                    $"Placed old lady/intro monkey {id:x2}:{sub:x2} {field} differs.");
        }
    }

    [Godot.IgnoreMember]
    private void ValidateOrdinarySoldierAndMiscManPlacementRom()
    {
        foreach (var (group,room,root,id,sub) in new[]
        {
            (1,0x84,0x6128,AgesInteractionId.Soldier,1),
            (1,0x93,0x6166,AgesInteractionId.Soldier,1),
            (1,0x83,0x6118,AgesInteractionId.MiscMan,0),
            (0,0x57,0x5bbc,AgesInteractionId.MiscMan,1)
        })
        {
            ReinitializeGameplayForValidation();
            if (room == 0x93) _saveData.SetGlobalFlag(0x0b);
            LoadValidationRoom(group,room);
            var actor = _entities.EntityAdapters<NpcRoomEntity>().Single(n => n.Npc.Record.Id==id && n.Npc.Record.SubId==sub);
            int index = _entities.InteractionSlots.RequireIndex(actor), at = 0xd040+index*256;
            var native = new BraceletRom(_currentRoom,_player.PrecisePosition,ObjectDirection.Up,0xff,game:OracleGame.Ages);
            native.LoadSave(_saveData);
            native[0xcc05]=2;native[0xcd00]=0;
            native.GeneratePlacementBuffer();
            native.ParseObjectAddress(root);
            var physical = TasObjectSlots.Capture(_gameplaySession!,_player,true).Slots["interaction"][index];
            foreach(var (field,offset) in new (string,int)[] { ("enabled",0),("id",1),("subid",2),("state",4) })
                FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value)!=native[at+offset],
                    $"Placed NPC ${id:x2}:{sub:x2} room {group:x}:{room:x2} {field} differs.");
            if(id==AgesInteractionId.Soldier)
                FailIf(!physical.fields.TryGetValue("var03",out var selector)||Convert.ToInt32(selector)!=native[at+3],
                    "Original soldier's actual progress gate selector differs.");
        }
    }

    [Godot.IgnoreMember]
    private void ValidateComedianPlacementRom()
    {
        ReinitializeGameplayForValidation(); LoadValidationRoom(0, 0x56);
        var comedian = _entities.EntityAdapters<NpcTalkRoomEntity>().Single(actor => actor.Npc is ComedianCharacter);
        int index = _entities.InteractionSlots.RequireIndex(comedian), address = 0xd040 + index * 256;
        var native = new BraceletRom(_currentRoom, _player.PrecisePosition, ObjectDirection.Up, 0xff, game: OracleGame.Ages);
        native.LoadSave(_saveData);
        native[0xcc05] = 2; native.GeneratePlacementBuffer();
        native.ParseObjectAddress(0x5bb2); // actual group0Map56ObjectData
        var sample = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][index];
        foreach (var (field, offset) in new (string, int)[] { ("enabled",0), ("id",1), ("subid",2) })
            FailIf(!sample.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[address + offset],
                $"The actual placed comedian $65:$00 {field} differs.");
        CheckVillager(4, native);
        // Original state zero is admitted by the actual physical visit,
        // not by construction or the earlier room event start.
        _entities.UpdateNativeInteractionPass(_player,_entities.FrameCounter,lcdDisabled:true);
        if (comedian.Npc is ComedianCharacter { NativePresentationInitialized:true })
        {
            native.AdvanceInteractions(_entities.FrameCounter);
            var fields = TasObjectSlots.Capture(_gameplaySession!,_player,true).Slots["interaction"][index].fields;
            foreach(var (field,offset) in new (string,int)[] { ("visible_flags",0x1a),("oam_flags",0x1c) })
                FailIf(!fields.TryGetValue(field,out var value) || Convert.ToInt32(value)!=native[address+offset],
                    $"Comedian initialized draw {field} {value}/{native[address+offset]}.");
        }

        LoadValidationRoom(0, 0x68);
        var nativeSecond = new BraceletRom(_currentRoom, _player.PrecisePosition, ObjectDirection.Up, 0xff, game: OracleGame.Ages);
        nativeSecond.LoadSave(_saveData);
        nativeSecond[0xcc05] = 2; nativeSecond.GeneratePlacementBuffer();
        nativeSecond.ParseObjectAddress(0x5c2b); // actual group0Map68ObjectData
        CheckVillager(5, nativeSecond);

        void CheckVillager(int subtype, BraceletRom original)
        {
            var villager = _entities.EntityAdapters<NpcRoomEntity>().Single(actor =>
                actor.Npc.Record.Id == AgesInteractionId.MaleVillager && actor.Npc.Record.SubId == subtype);
            int slot = _entities.InteractionSlots.RequireIndex(villager), at = 0xd040 + slot * 256;
            var physical = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][slot];
            foreach (var (field, offset) in new (string, int)[] { ("enabled",0), ("id",1), ("subid",2), ("state",4) })
                FailIf(!physical.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != original[at + offset],
                    $"Actual placed male villager $3a:${subtype:x2} {field} differs.");
        }
    }

    [Godot.IgnoreMember]
    private void ValidateRoom056Comedian()
    {
        const int group = 0;
        const int room = 0x56;
        const int essencesAddress = 0xc6bf;
        const int tradeItemAddress = 0xc6c0;
        const int tradeObtainedAddress = 0xc69a +
            (TreasureId.TradeItem >> 3);
        const int tradeObtainedMask =
            1 << (TreasureId.TradeItem & 7);

        ComedianEvent comedianEvent = _roomEvents.Get<ComedianEvent>();
        ComedianEventDatabase database = comedianEvent.Database;
        ComedianEventRecord record = database.Record;
        byte originalRoomFlags = _saveData.GetRoomFlags(group, room);
        var inventorySnapshot = new byte[0x39];
        _saveData.ReadWramBytes(AgesWramAddress.wInventoryB, inventorySnapshot);


        void SetInventoryState(int essences, int tradeItem, bool obtained)
        {
            byte flags = _saveData.ReadWramByte(tradeObtainedAddress);
            flags = obtained
                ? (byte)(flags | tradeObtainedMask)
                : (byte)(flags & ~tradeObtainedMask);
            _saveData.WriteWramByte(essencesAddress, (byte)essences);
            _saveData.WriteWramByte(tradeItemAddress, (byte)tradeItem);
            _saveData.WriteWramByte(tradeObtainedAddress, flags);
            _saveData.CommitInventoryChange();

        }

        CutsceneShowTextCommand Text(int textId) =>
            database.Commands.OfType<CutsceneShowTextCommand>().Single(
                text => text.TextId == textId);

        void ExpectDialogue(int textId, string phase)
        {
            CutsceneShowTextCommand text = Text(textId);
            FailIf(
                !_dialogue.IsOpen ||
                _dialogue.CurrentMessage != DialogueBox.PlainText(text.Message),
                $"Room 0:56 {phase} did not show TX_{textId:x4}.");
        }

        void PositionForTalk()
        {
            _player.WarpTo(new Vector2(0x78, 0x55));
            _player.Face(Vector2I.Up);
        }

        void BeginTalk()
        {
            PositionForTalk();
            FailIf(
                !_interactions.TryInteract(_player),
                "Room 0:56 comedian was not reachable through the normal A-button path.");
            StepRoomEventFrames(1);
        }

        void FinishSimpleTalk()
        {
            _dialogue.Close();
            StepRoomEventFrames(31);
            FailIf(
                comedianEvent.BlocksGameplay || _player.CutsceneControlled ||
                comedianEvent.CurrentCommandIndex != 8,
                "comedianScript did not restore input and return to checkabutton.");
        }

        _saveData.SetRoomFlag(
            group, room, OracleSaveData.RoomFlagItem, false);
        SetInventoryState(essences: 0, tradeItem: 0, obtained: false);
        var trace = new ValidationCutsceneTrace();
        _roomEvents.CommandTraceSink = trace;
        LoadValidationRoom(group, room);

        List<NpcCharacter> actors = _entities.Entities<NpcCharacter>();
        ComedianCharacter comedian =
            (actors.ElementAtOrDefault(1) as ComedianCharacter)!;
        FailIf(
            actors.Count != 2 ||
            actors[0].Record is not { Id: AgesInteractionId.MaleVillager, SubId: 0x04 } ||
            actors[0].Position != new Vector2(0x68, 0x48) ||
            comedian is null ||
            comedian.Record is not { Id: AgesInteractionId.Comedian, SubId: 0x00 } ||
            comedian.Position != new Vector2(0x78, 0x48) ||
            !comedianEvent.HasState || comedianEvent.BlocksGameplay ||
            !comedianEvent.ButtonSensitive ||
            comedianEvent.CurrentCommandIndex != 8 ||
            comedianEvent.Progress != 0 ||
            comedian.CurrentScriptAnimationSource != record.Animation1,
            "Room 0:56 did not preserve its ordered sidekick/comedian composition " +
            "or two-update INTERAC_COMEDIAN initialization.");
        FailIf(
            comedianEvent.TryInteractNpc(actors[0]),
            "The comedian infinite-script host accepted the unrelated sidekick actor.");

        _player.WarpTo(new Vector2(0x60, 0x48));
        StepRoomEventFrames(1);
        FailIf(
            comedian.CurrentScriptAnimationSource != record.Animation0,
            "Comedian did not select no-moustache animation $00 for Link on his left.");
        _player.WarpTo(new Vector2(0x90, 0x48));
        StepRoomEventFrames(1);
        FailIf(
            comedian.CurrentScriptAnimationSource != record.Animation1,
            "Comedian did not select no-moustache animation $01 for Link on his right.");

        BeginTalk();
        ExpectDialogue(0x0b2c, "pre-D2 branch");
        FinishSimpleTalk();

        SetInventoryState(essences: 0x02, tradeItem: 0, obtained: false);
        LoadValidationRoom(group, room);
        FailIf(comedianEvent.Progress != 1, "Essence bit 1 did not select comedian progress 1.");
        BeginTalk();
        ExpectDialogue(0x0b2d, "post-D2 branch");
        FinishSimpleTalk();

        SetInventoryState(essences: 0x04, tradeItem: 0, obtained: false);
        LoadValidationRoom(group, room);
        FailIf(comedianEvent.Progress != 2, "Essence bit 2 did not select comedian progress 2.");
        BeginTalk();
        ExpectDialogue(0x0b2e, "post-Moonlit-Grotto branch");
        _dialogue.Close();
        StepRoomEventFrames(32); // wait 30, then $c8 yields before the response
        ExpectDialogue(0x0b31, "missing-trade-item branch");
        FinishSimpleTalk();

        _inventory.GiveTreasure(
            TreasureId.TradeItem, record.RequiredTradeItem);
        LoadValidationRoom(group, room);
        BeginTalk();
        ExpectDialogue(0x0b2e, "trade preamble");
        _dialogue.Close();
        StepRoomEventFrames(32);
        ExpectDialogue(0x0b2f, "trade prompt");
        _dialogue.SubmitChoiceForValidation(1);
        StepRoomEventFrames(31);
        ExpectDialogue(0x0b31, "declined-trade branch");
        FailIf(
            _inventory.TradeItem != record.RequiredTradeItem ||
            _saveData.HasRoomFlag(group, room, OracleSaveData.RoomFlagItem),
            "Declining the Cheesy Mustache trade mutated inventory or room flag $20.");
        FinishSimpleTalk();

        BeginTalk();
        ExpectDialogue(0x0b2e, "accepted-trade preamble");
        _dialogue.Close();
        StepRoomEventFrames(32);
        ExpectDialogue(0x0b2f, "accepted-trade prompt");
        _dialogue.SubmitChoiceForValidation(0);
        StepRoomEventFrames(31);
        ExpectDialogue(0x0b30, "accepted-trade response");
        comedian = _entities.Entities<ComedianCharacter>().Single();
        FailIf(
            !comedian.MustacheEnabled ||
            comedian.CurrentScriptAnimationSource != record.Animation5,
            "Accepting the trade did not immediately enable the moustache animation bank.");

        _sound.ClearPlayRequestAudit();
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
            reward.Record.SpawnMode != 0 || reward.Record.GrabMode != 2 ||
            !reward.Held || !_player.IsHoldingItemTwoHands ||
            reward.Position != _player.Position + new Vector2(0, -14) ||
            _inventory.TradeItem != record.RewardParameter ||
            !_saveData.HasRoomFlag(group, room, OracleSaveData.RoomFlagItem) ||
            !_dialogue.IsOpen ||
            _dialogue.CurrentMessage != DialogueBox.PlainText(rewardObject.Message) ||
            _sound.PlayRequestsFor(SoundId.SndGetItem) != 2,
            "comedianScript giveitem did not grant the Funny Joke through " +
            "grab mode $02 with text, sounds, inventory, and room flag $20.");

        _dialogue.Close();
        _player.AdvanceApplicationUpdate();
        _interactions.Update(1.0 / 60.0, _player);
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            _player.IsHoldingItemTwoHands ||
            _entities.Entities<GroundTreasurePickup>().Count != 0,
            "Closing the Funny Joke text did not release Link and delete the reward.");
        StepRoomEventFrames(33);
        FailIf(
            comedianEvent.BlocksGameplay || comedianEvent.CurrentCommandIndex != 8,
            "comedianScript did not finish its post-reward 30-update input wait.");

        LoadValidationRoom(0, 0x55);
        LoadValidationRoom(group, room);
        comedian = _entities.Entities<ComedianCharacter>().Single();
        FailIf(
            !comedian.MustacheEnabled ||
            comedian.CurrentScriptAnimationSource != record.Animation5 ||
            _entities.Entities<GroundTreasurePickup>().Count != 0,
            "Room flag $20 did not restore the moustache or suppressed reward on re-entry.");
        BeginTalk();
        ExpectDialogue(0x0b32, "completed-trade branch");
        FinishSimpleTalk();
        ValidateInteractiveInfiniteScriptCancellation(
            comedianEvent,
            comedian,
            "Comedian");

        CutsceneCommandTraceEntry[] commandStarts = trace.Entries.Where(entry =>
            entry.Phase == CutsceneCommandTracePhase.Started &&
            entry.Source.Script == "comedianScript").ToArray();
        string[] requiredOpcodes =
        [
            "jumptablememory",
            "jumpiftradeitemeq",
            "jumpiftextoptioneq",
            "giveitem"
        ];
        FailIf(
            commandStarts.Any(entry => entry.Source.SourceLine <= 0) ||
            requiredOpcodes.Any(opcode =>
                !commandStarts.Any(entry => entry.Source.Opcode == opcode)),
            "Comedian typed trace lost source lines or a room-specific script opcode.");

        LoadValidationRoom(0, 0x55);
        _saveData.WriteWramBytes(AgesWramAddress.wInventoryB, inventorySnapshot);
        _saveData.CommitInventoryChange();

        foreach (byte flag in new byte[] { 1, 2, 4, 8, 0x10, 0x20, 0x40, 0x80 })
        {
            _saveData.SetRoomFlag(
                group, room, flag, (originalRoomFlags & flag) != 0);
        }
        _roomEvents.CommandTraceSink = null;

        GD.Print("Validated room 0:56 ordered sidekick/comedian actors, two-update " +
            "typed script initialization, horizontal $00/$01 and moustache $04/$05 " +
            "facing, essence-progress TX_0b2c-$0b2e branches, missing/No/Yes trade " +
            "paths, exact 30-update waits, two-hand Funny Joke reward, room flag $20, " +
            "completed re-entry TX_0b32, exact actor matching, and shared " +
            "infinite-script cancellation.");
    }

    private void ValidateInteractiveInfiniteScriptCancellation<TActor>(
        InteractiveInfiniteScriptHost<TActor> script,
        TActor actor,
        string label)
        where TActor : NpcCharacter
    {
        ((ICutsceneCommandHost)script).SetInputEnabled(enabled: false);
        FailIf(
            !script.BlocksGameplay || _player.CutsceneControlled ||
            _runtimeState.ReadField("wDisabledObjects") != 0x81 || _runtimeState.ReadField("wMenuDisabled") != 0x80,
            $"{label} shared infinite-script host did not write its native $81/$80 control bytes.");

        script.Cancel();
        FailIf(
            script.HasState ||
            script.ButtonSensitive ||
            script.BlocksGameplay ||
            _player.CutsceneControlled ||
            _runtimeState.ReadField("wDisabledObjects") != 0 || _runtimeState.ReadField("wMenuDisabled") != 0 ||
            actor.AnimationRate != 1.0f,
            $"{label} shared infinite-script cancellation did not clear its " +
            "runner, A-button state, native control bytes, and actor animation rate.");
    }

    [Godot.IgnoreMember]
    private void ValidateNayruIntroCutscene()
    {
        NayruIntroEvent nayruIntro = _roomEvents.Get<NayruIntroEvent>();
        ValidationCutsceneTrace nayruTrace = new ValidationCutsceneTrace();
        _roomEvents.CommandTraceSink = nayruTrace;
        const int group = 0;
        const int roomId = 0x39;
        Vector2 portalPoint = new(0x28, 0x28);
        OracleRoomData sourceRoom = _rooms.World.LoadRoom(group, roomId);
        byte sourcePortalTile = sourceRoom.GetMetatile(portalPoint);
        if (sourcePortalTile != 0x3a)
            sourceRoom.ReplaceMetatile(portalPoint, sourcePortalTile, 0x3a, (long)_animationTicks);
        _saveData.SetGlobalFlag(AgesGlobalFlag.PregameIntroDone);
        _saveData.SetGlobalFlag(GlobalFlag.IntroDone, value: false);
        _saveData.SetRoomFlag(group, roomId, OracleSaveData.RoomFlag40, value: false);
        _saveData.SetRoomFlag(group, roomId, OracleSaveData.RoomFlag80, value: false);
        _sound.PlayMusicIfChanged(SoundId.MusFairyFountain);
        _sound.SetMusicVolume(3);
        LoadValidationRoom(group, 0x59);
        _transitions.BeginValidationScroll(_player, Vector2I.Up, 0x49);
        FailIf(
            _sound.ActiveMusic != SoundId.MusFairyFountain ||
            _sound.MusicVolume != 3 || !_entities.EntityAdapters<NativeLogicOnlyRoomEntity>().Any(entity =>
                entity.Npc.Record.Id == AgesInteractionId.PlayNayruMusic),
            "Placed $2f must reserve its interaction before the first destination object update.");
        bool MusicControllerPresent() => _entities.EntityAdapters<NativeLogicOnlyRoomEntity>().Any(entity =>
            entity.Npc.Record.Id == AgesInteractionId.PlayNayruMusic);
        for (int visit = 0; visit < 10 && _transitions.ScrollActive && MusicControllerPresent(); visit++)
            StepHostGameplayUpdates(1, Vector2.Zero);
        FailIf(!_transitions.ScrollActive || _sound.ActiveMusic != SoundId.MusNayru || _sound.MusicVolume != 2 ||
            MusicControllerPresent(),
            $"INTERAC_PLAY_NAYRU_MUSIC must run and delete during the incoming scroll: scroll={_transitions.ScrollActive}, music={_sound.ActiveMusic:x2}, volume={_sound.MusicVolume}, retained={MusicControllerPresent()}.");
        FinishActiveScrollingTransitionForValidation();
        _transitions.BeginValidationScroll(_player, Vector2I.Up, roomId);
        FailIf(
            _sound.ActiveMusic != SoundId.MusNayru ||
            _sound.MusicVolume != 2,
            "The 0:49 -> 0:39 scroll changed Nayru's volume before her interaction resumed.");
        FinishActiveScrollingTransitionWithRoomEventsForValidation();
        FailIf(
            _sound.ActiveMusic != SoundId.MusNayru ||
            _sound.MusicVolume != 3,
            "Nayru's own state-zero visit must restore volume 3 during the incoming scroll.");

        FailIf(
            _inventory.HasTreasure(TreasureId.Sword) ||
            _inventory.SwordLevel != 0 || _inventoryMenu.CanOpenForValidation ||
            _mapMenu.CanOpenNormalForValidation,
            "The pre-intro save retained the development sword or allowed Start/Select " +
            "before GLOBALFLAG_INTRO_DONE $0a.");

        int errorRequests = _sound.PlayRequestsFor(SoundId.SndError);
        int openMenuRequests = _sound.PlayRequestsFor(SoundId.SndOpenMenu);
        foreach (string[] actions in new[]
        {
            new[] { "inventory" },
            new[] { "map" },
            new[] { "inventory", "map" }
        })
        {
            foreach (string action in actions)
                Input.ActionPress(action);
            _inventoryMenu.Update(1.0 / 60.0);
            foreach (string action in actions)
                Input.ActionRelease(action);
        }
        FailIf(
            _sound.LastPlayRequestForValidation() != SoundId.SndError ||
            _sound.PlayRequestsFor(SoundId.SndError) != errorRequests + 3 ||
            _sound.PlayRequestsFor(SoundId.SndOpenMenu) != openMenuRequests ||
            _inventoryMenu.IsActive || _mapMenu.IsActive ||
            _inventoryScreen.Visible || _mapScreen.Visible,
            "Pre-GLOBALFLAG_INTRO_DONE $0a Start, Select, and Start+Select did not " +
            "each reject the blocked menu request with exactly one SND_ERROR $5a.");

        NayruActorRegistry actors = nayruIntro.ActorRegistry;
        (string Name, Vector2 Position)[] expectedActors =
        {
            ("Nayru", new Vector2(0x78, 0x18)),
            ("Ralph", new Vector2(0x88, 0x30)),
            ("Bear", new Vector2(0x58, 0x38)),
            ("Monkey", new Vector2(0x78, 0x50)),
            ("Rabbit", new Vector2(0x88, 0x50)),
            ("Boy", new Vector2(0x68, 0x48)),
            ("Bird", new Vector2(0x48, 0x2c))
        };
        FailIf(
            actors.Count != expectedActors.Length || nayruIntro.CurrentStage != 1 ||
            _roomEvents.Active || _player.CutsceneControlled ||
            _currentRoom.GetMetatile(portalPoint) != 0x3a,
            "Room 0:39 did not create the pre-intro $6b:$01 audience while retaining Link control.");

        // Clean US $0:$39, frames 3841–3842. The bear resolves the tie
        // horizontally after Link moves up, preserving both subpixels.
        _player.WarpTo(new Vector2(0x4dda / 256f, 0x440a / 256f), recordSafe: false);
        StepGameplayUpdates(1, Vector2.Up, ["move_up"], ["move_up"]);
        FailIf(_player.PrecisePosition != new Vector2(0x4cda / 256f, 0x430a / 256f),
            $"Bear collision must resolve after the movement pass: {_player.PrecisePosition}.");

        var nayruDatabase = new NayruIntroEventDatabase();
        NayruIntroEventRecord nayruEvent = nayruDatabase.Event;
        FailIf(
            nayruEvent.BearMoveSpeed != 0x14 ||
            nayruEvent.NpcJumpSpeedZ != -0x200 || nayruEvent.NpcJumpGravity != 0x30 ||
            nayruEvent.DarkFadeFrames != 0x20 || nayruEvent.WhiteFadeOutFrames != 0x20 ||
            nayruEvent.PossessionFadeHoldFrames != 0x3c ||
            nayruEvent.WhiteFadeInFrames != 97 || nayruEvent.NayruAscentSpeedZ != -0x400 ||
            nayruEvent.NayruTransferZ != -0x8000 || nayruEvent.NayruLandingDelay != 0x1e || nayruEvent.NayruPortalWait != 60 ||
            nayruEvent.NayruFallSpeedZ != 0x40 || nayruEvent.NayruFallGravity != 0x20 ||
            nayruDatabase.DarkBackgroundPalettes.GetLength(0) != 6 ||
            nayruDatabase.Actor("RalphSword").Id != 0x5e ||
            nayruDatabase.Flee("Bear").SpeedRaw != 0x28 ||
            nayruDatabase.Flee("Monkey").SpeedRaw != 0x3c ||
            nayruDatabase.Flee("Monkey").WaitJumpSpeedZ != -0x120 ||
            nayruDatabase.Flee("Rabbit").EscapeJumpSpeedZ != -0x200 ||
            !nayruDatabase.Flee("Boy").WaitForLanding ||
            nayruDatabase.Flee("Bird").EscapeGravity != 0 ||
            nayruDatabase.Effect("MusicNote").VelocityXFixed != 53 ||
            nayruDatabase.Effect("MusicNote").VelocityYFixed != -79 ||
            nayruDatabase.Vignette(0) != new VignetteRecord(0, 0, 0x98, 937) ||
            nayruDatabase.Vignette(1) != new VignetteRecord(1, 0, 0x5a, 600) ||
            nayruDatabase.Vignette(2) != new VignetteRecord(2, 2, 0x0e, 645) ||
            nayruDatabase.VignetteMonkeys.Count != 10 ||
            nayruDatabase.VignetteMonkeys[8] !=
                new VignetteMonkeyRecord(8, 0x50, 0x46, 180, 2) ||
            nayruDatabase.Actor("VignetteGuy").InitialAnimation != 3 ||
            nayruDatabase.Actor("VignetteGirl").InitialAnimation != 1 ||
            nayruDatabase.Actor("VignetteBoy").InitialAnimation != 1 ||
            nayruDatabase.Actor("Exclamation").Id != 0x9f ||
            nayruDatabase.PossessedSpritePalette.Length != 4 ||
            nayruDatabase.StoneSpritePalette.Length != 4 ||
            !nayruDatabase.StoneSpritePalette[2].IsEqualApprox(
                new Color(17.0f / 31.0f, 17.0f / 31.0f, 25.0f / 31.0f, 1.0f)) ||
            !nayruDatabase.PossessedSpritePalette[2].IsEqualApprox(
                new Color(3.0f / 31.0f, 13.0f / 31.0f, 27.0f / 31.0f, 1.0f)),
            "The imported bear SPEED_080, Ralph jump, PALH $99, audience escape, " +
            "linked sword, white flash, or Nayru portal-flight records changed.");
        foreach ((string name, Vector2 position) in expectedActors)
        {
            ActorRecord record = nayruDatabase.Actor(name);
            FailIf(
                !actors.TryGetValue(name, out NpcCharacter? actor) || !actor.Active ||
                actors.NameOf(actor) != name ||
                actor.Position != position || actor.CurrentAnimationOpaquePixels == 0 ||
                actors.AnimationSource(name, record.InitialAnimation) !=
                    record.Animation(record.InitialAnimation) ||
                actor.CurrentScriptAnimationSource != record.Animation(record.InitialAnimation),
                $"objectData.nayruAndAnimalsInIntro actor {name} was missing, blank, " +
                $"at {actor?.Position} instead of {position}, or not using initial " +
                $"animation ${record.InitialAnimation:x2}.");
        }
        StepRoomEventFrames(1);
        FailIf(
            _sound.ActiveMusic != SoundId.MusNayru ||
            _sound.MusicVolume != 3,
            "INTERAC_NAYRU $36:$00 did not restore MUS_NAYRU to volume 3 on its first update.");
        FailIf(
            actors["Nayru"].SourceGraphicsWidth != 256,
            "Nayru's short first sheet did not retain its full 128-pixel VRAM slot before spr_nayru_2.");
        Vector2 beforeAudienceContact = _player.PrecisePosition;
        foreach ((string name, Vector2 position) in expectedActors)
        {
            if (name is "Nayru" or "Ralph")
            {
                FailIf(!_entities.BlocksLink(position), $"Gathering actor {name} has no Link collision.");
                continue;
            }

            FailIf(_entities.BlocksLink(position), $"Audience actor {name} blocks Link before the movement pass.");
            _player.WarpTo(position, recordSafe: false);
            StepRoomEventFrames(1);
            FailIf(_player.Position == position, $"Audience actor {name} did not resolve Link contact after movement.");
        }
        _player.WarpTo(beforeAudienceContact, recordSafe: false);
        // the second note is created on phase 45 after effect movement runs. Give it
        // 18 movement updates so its rightward SPEED_60 path always exceeds the
        // global-frame sway, regardless of the frame phase established by earlier
        // validation scenarios. The first note remains inside its 70-update life;
        // its native Y byte may wrap at the top of the screen.
        StepRoomEventFrames(63);
        List<NpcCharacter> singingNotes = _entities.Entities<NpcCharacter>()
            .Where(actor => actor.Name.ToString().StartsWith(
                "NayruIntroEffect_MusicNote", StringComparison.Ordinal))
            .ToList();
        NpcCharacter leftNote = singingNotes.SingleOrDefault(note =>
            note.Name.ToString().EndsWith("MusicNote0", StringComparison.Ordinal))!;
        NpcCharacter rightNote = singingNotes.SingleOrDefault(note =>
            note.Name.ToString().EndsWith("MusicNote1", StringComparison.Ordinal))!;
        FailIf(
            nayruDatabase.Effect("MusicNote").SpriteName != "spr_common_sprites" ||
            nayruDatabase.Effect("MusicNote").TileBase != 0x44 ||
            !nayruTrace.Saw("NoteSpawn", value: 2) || singingNotes.Count != 2 ||
            singingNotes.Any(note => note.Record.SpriteName != "spr_common_sprites" ||
                note.Record.TileBase != 0x44) ||
            singingNotes.Any(note => !note.Active || note.CurrentAnimationOpaquePixels == 0) ||
            leftNote is null || rightNote is null ||
            leftNote.Position.X >= 0x78 - 6 || (leftNote.Position + leftNote.SourceOamWrapOffset).Y >= 0x18 - 4 ||
            rightNote.Position.X <= 0x78 + 8 || (rightNote.Position + rightNote.SourceOamWrapOffset).Y >= 0x18 - 4 ||
            !nayruTrace.Saw("NoteMotion", value: 0x01) ||
            !nayruTrace.Saw("NoteMotion", value: 0x02),
            "Nayru's animation $04 did not create both visible music notes from " +
            "fixed bank-1 VRAM tile $44 in spr_common_sprites, with the original opposing " +
            "SPEED_60 paths and global-frame sway distinct from the snore Z at $40. " +
            $"count={singingNotes.Count}, names/positions=" +
            string.Join(", ", singingNotes.Select(note =>
                $"{note.Name}:{note.Position}:tile{note.Record.TileBase}:" +
                $"active={note.Active}:pixels={note.CurrentAnimationOpaquePixels}")) +
            $", motion={nayruTrace.OrValues("NoteMotion"):x2}.");

        NpcCharacter bird = actors["Bird"];
        int birdSlot = _entities.InteractionSlot(bird), birdAddress = 0xd040 + birdSlot * 256;
        var nativeBird = new LinkCollisionRom(bankedStack: true, game: OracleGame.Ages);
        // Execute the actual allocator once for each physical page through
        // the Bird page. Its source script later sets and clears bit7 in
        // this same byte; neither the text gate nor presentation owns it.
        for (int slot = 2; slot <= birdSlot; slot++)
            nativeBird.Call(0x3aef, bank: 0);
        void CompareBirdEnabled(string stage)
        {
            var physical = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][birdSlot];
            FailIf(physical.fields["enabled"] is not int enabled ||
                enabled != nativeBird[birdAddress] || _runtimeState.ReadWramByte(birdAddress) != nativeBird[birdAddress],
                $"Bird {stage}: physical enabled byte must match the source allocator and bit writes.");
        }
        CompareBirdEnabled("allocated");
        _player.WarpTo(bird.Position + Vector2.Left * 12, recordSafe: false);
        _player.Face(Vector2I.Right);
        FailIf(!TryInteract(_player), "The songbird did not admit its normal A-button script.");
        // ROM update $e84 accepts A. Three yielded commands precede TX_3214.
        StepRoomEventFrames(1);
        FailIf(!_player.CutsceneControlled || _dialogue.IsOpen,
            "The songbird must lock Link before opening the textbox.");
        StepRoomEventFrames(2);
        FailIf(_dialogue.IsOpen, "The songbird skipped the imported setup commands.");
        StepRoomEventFrames(1);
        FailIf(
            !_dialogue.IsOpen || _dialogue.CurrentMessage != "No! I have to\nhear Nayru's\nsong!" ||
            nayruTrace.LastValue("AudienceMask") != 0x01 ||
            bird.CurrentScriptAnimationSource != nayruDatabase.Actor("Bird").Animation(2),
            "The intro bird did not route TX_3214 through normal NPC interaction or select " +
            "its cplinkx+$02 left-facing talk animation.");
        nativeBird.Call(0x2701, bank: 0, objectPage: 0xd0 + birdSlot);
        CompareBirdEnabled("dialogue");
        int birdTalkAnimationFrame = bird.CurrentAnimationFrame;
        Vector2 birdInitialHopOffset = bird.ScriptDrawOffset;
        Dictionary<string, int> frozenBirdListenerFrames = actors
            .Where(pair => pair.Key != "Bird")
            .ToDictionary(pair => pair.Key, pair => pair.Value.CurrentAnimationFrame);
        StepRoomEventFrames(8);
        FailIf(
            bird.CurrentAnimationFrame != birdTalkAnimationFrame ||
            bird.ScriptDrawOffset == birdInitialHopOffset,
            "The intro bird did not retain animation $02's first $0a-update frame " +
            "while its always-update talk hop continued under TX_3214.");
        StepRoomEventFrames(1);
        FailIf(
            bird.CurrentAnimationFrame == birdTalkAnimationFrame ||
            bird.ScriptDrawOffset.Y >= 0 ||
            frozenBirdListenerFrames.Any(pair =>
                actors[pair.Key].CurrentAnimationFrame != pair.Value),
            "The intro bird did not advance animation $02 when its original $0a counter reached zero " +
            "while continuing its repeating -$00c0/$0020 talk hop, or another room " +
            "actor advanced without a source always-update bit.");
        _dialogue.Close();
        StepRoomEventFrames(2);
        FailIf(
            bird.ScriptDrawOffset != Vector2.Zero || !_player.CutsceneControlled ||
            bird.CurrentScriptAnimationSource != nayruDatabase.Actor("Bird").Animation(2),
            "The intro bird did not stop hopping and hold its talk pose for the post-text wait.");
        StepRoomEventFrames(10);
        FailIf(!_player.CutsceneControlled, "The songbird released Link before wait 10 expired.");
        StepRoomEventFrames(1);
        FailIf(_player.CutsceneControlled, "The songbird did not release Link on enableallobjects.");
        StepRoomEventFrames(1);
        FailIf(
            bird.CurrentScriptAnimationSource != nayruDatabase.Actor("Bird").Animation(1),
            "The intro bird did not restore animation $01 after its 10-update post-text wait.");
        StepRoomEventFrames(1);
        nativeBird.Call(0x277b, bank: 0, objectPage: 0xd0 + birdSlot);
        CompareBirdEnabled("script stop always-update");

        NpcCharacter rabbit = actors["Rabbit"];
        _player.WarpTo(rabbit.Position + Vector2.Right * 16, recordSafe: false);
        FailIf(!nayruIntro.TryInteractNpc(rabbit) || _dialogue.IsOpen, "Rabbit must queue its A-button before the object visit.");
        StepRoomEventFrames(1);
        FailIf(
            !_dialogue.CurrentMessage.StartsWith("♪La la li li la♪", StringComparison.Ordinal) ||
            nayruTrace.LastValue("AudienceMask") != 0x03 ||
            rabbit.CurrentScriptAnimationSource != nayruDatabase.Actor("Rabbit").Animation(1),
            "The rabbit did not face Link through turnToFaceLink, set audience bit $02, " +
            "or decode TX_5705's music symbols.");
        _dialogue.Close();
        StepRoomEventFrames(11);

        NpcCharacter boy = actors["Boy"];
        _player.WarpTo(boy.Position + Vector2.Down * 16, recordSafe: false);
        FailIf(!nayruIntro.TryInteractNpc(boy) || _dialogue.IsOpen, "Boy must queue its A-button before the object visit.");
        StepRoomEventFrames(1);
        FailIf(
            boy.CurrentScriptAnimationSource != nayruDatabase.Actor("Boy").Animation(2),
            "The intro boy did not use turnToFaceLink's down-facing animation.");
        _dialogue.Close();
        StepRoomEventFrames(11);

        NpcCharacter monkey = actors["Monkey"];
        _player.WarpTo(monkey.Position + Vector2.Right * 16, recordSafe: false);
        FailIf(!nayruIntro.TryInteractNpc(monkey) || _dialogue.IsOpen, "Monkey must queue its A-button before the object visit.");
        StepRoomEventFrames(1);
        FailIf(
            _dialogue.IsOpen || monkey.CurrentScriptAnimationSource != nayruDatabase.Actor("Monkey").Animation(1),
            "The intro monkey did not use cplinkx's right-facing animation before text.");
        StepRoomEventFrames(1);
        FailIf(!_dialogue.IsOpen || nayruTrace.LastValue("AudienceMask") != 0x0f,
            "The monkey's setanimationfromobjectbyte must yield before TX_5704.");
        _dialogue.Close();
        StepRoomEventFrames(21);
        FailIf(
            nayruTrace.LastValue("AudienceMask") != 0x0f ||
            !nayruIntro.TryInteractNpc(actors["Bear"]) ||
            nayruTrace.LastValue("AudienceMask") != 0x1f ||
            nayruIntro.CurrentStage != 2 || _roomEvents.Active ||
            _player.CutsceneControlled,
            "The $01/$02/$04/$08 audience bits did not unlock the bear's $10 lead-in.");

        StepRoomEventFrames(1); // setdisabledobjectsto11 yields in the bear's slot.
        FailIf(!_player.CutsceneControlled, "The bear's first script command must acquire Link control.");
        // setanimation, setangle and setspeed each yield. wait20's zero
        // update dispatches setangle; applyspeed starts its counter later.
        StepRoomEventFrames(1 + 1 + 20 + 1 + 1 + 16);
        FailIf(
            actors["Bear"].Position != new Vector2(0x58, 0x30) ||
            actors["Bear"].CurrentScriptAnimationSource !=
                nayruDatabase.Actor("Bear").Animation(1),
            "The bear's raw angle-$00 movement did not preserve its explicit right-facing animation $01.");
        StepRoomEventFrames(15 + 1 + 1 + 20 + 1 + 30 + 1 + 1);
        FailIf(
            !_dialogue.IsOpen || _dialogue.CurrentMessage !=
            "Sit here and\nlisten. How\ncharming..." ||
            actors["Bear"].Position != new Vector2(0x58, 0x28) ||
            !_saveData.HasRoomFlag(group, roomId, OracleSaveData.RoomFlag80),
            "The bear did not preserve its wait20, counter$20/31 movements, wait20/wait30, room flag$80 and control-release yield before text.");
        _dialogue.Close();
        StepRoomEventFrames(1);
        FailIf(
            _roomEvents.Active || _player.CutsceneControlled ||
            nayruIntro.CurrentStage != 1,
            "The bear lead-in did not restore Link control.");

        _sound.ClearPlayRequestAudit();
        _player.WarpTo(new Vector2(0x60, 0x3d), recordSafe: false);
        StepRoomEventFrames(1);
        FailIf(
            nayruIntro.CurrentStage != 6 || nayruIntro.Counter != 120 ||
            !_player.CutsceneControlled,
            "The x>=$60/y<$3e initial Nayru cutscene boundary did not install the 120-update wait.");
        var originalLink = new LinkCollisionRom(game: OracleGame.Ages);
        originalLink[0xd001] = SpecialObjectId.LinkCutscene;
        originalLink.Call(0x2b0a, bank: 0, accumulator: 1);
        // a real special-object visit after the trigger, not a visual frame delay.
        nayruIntro.UpdateSpecialObjectFrame();
        foreach (int address in new[] { 0xd020, 0xd021, 0xd022, 0xd023, 0xd030, 0xd031 })
            FailIf(_runtimeState.ReadWramByte(address) != originalLink[address],
                $"Initial Link cutscene animation differs at native byte ${address:x4}.");
        StepRoomEventFrames(120);
        FailIf(
            !_dialogue.IsOpen || _dialogue.CurrentMessage != "Isn't it \nenchanting?",
            "TX_5706 did not follow the bear's 120-update wait.");
        _dialogue.Close();
        StepRoomEventFrames(1);
        StepRoomEventFrames(30);
        FailIf(nayruIntro.CurrentStage != (int)NayruStage.SingingRequested,
            "The post-TX_5706 wait did not request the native singing controller.");
        StepRoomEventFrames(1);
        FailIf(nayruIntro.CurrentStage != (int)NayruStage.SingingSetup || !_hud.Visible,
            "The controller's sound update must leave the room visible.");
        StepRoomEventFrames(1);
        FailIf(nayruIntro.CurrentStage != (int)NayruStage.SingingFadeIn || nayruIntro.Counter != 10,
            "The graphics setup update must also run the first palette update.");
        StepRoomEventFrames(10);
        NayruSingingScreen? singing =
            _scene.InterfaceLayer.GetNodeOrNull<NayruSingingScreen>("NayruSingingScreen");
        using Image? singingBackground = singing?.Background.GetImage();
        FailIf(
            nayruIntro.CurrentStage != 10 || singing is null || singing.ScrollX != 0 ||
            singingBackground is null ||
            OracleGraphicsCache.PixelHash(singingBackground) != 0x95c5df57b7e479f5UL ||
            _hud.Visible || _warpFade.Position != Vector2.Zero ||
            _warpFade.Size != new Vector2(
                OracleRoomData.ViewportWidth, OracleRoomData.ScreenHeight) ||
            _sound.PlayRequestsFor(SoundId.SndCloseMenu) != 1,
            "GFXH_NAYRU_SINGING_CUTSCENE did not play SND_CLOSEMENU and replace the " +
            "room/HUD after 11 updates.");
        StepRoomEventFrames(320);
        FailIf(
            singing.ScrollX != 40 || nayruIntro.CurrentStage != 10,
            "The singing still did not perform 40 one-pixel scrolls at eight-update intervals.");
        StepRoomEventFrames(280);
        StepRoomEventFrames(11);
        FailIf(
            nayruIntro.CurrentStage != 12 || !_hud.Visible ||
            _warpFade.Position !=
                new Vector2(0, OracleRoomData.GameplayScreenTop) ||
            _warpFade.Size != new Vector2(
                OracleRoomData.ViewportWidth, OracleRoomData.ViewportHeight) ||
            _sound.PlayRequestsFor(SoundId.SndCloseMenu) != 2,
            "The 600-update singing screen did not replay SND_CLOSEMENU and enter the room script.");

        int scriptFrames = 0;
        ValidateNayruGhostImport(nayruDatabase);
        int ghostUpwardMoves = 0;
        int ghostDownwardMoves = 0;
        int ghostInitialRiseMoves = 0;
        bool ghostInitialRiseZero = false;
        int observedVignettes = 0;
        int ralphFallFrames = 0;
        bool sawStaticFallenRalph = false;
        bool sawVisibleLightning = false;
        bool sawVisibleSwordGift = false;
        bool sawSwordPickupPose = false;
        int giftDialogueFrames = 0;
        bool sawHudDuringVignetteSequence = false;
        bool hudHiddenDuringVignetteSequence = false;
        bool sawLinkFaceNayru = false;
        bool sawLinkFaceNayruSecond = false;
        bool sawLinkFaceRalph = false;
        bool sawLinkFaceImpaAfterReveal = false;
        bool sawNayruStopSingingForRalph = false;
        bool sawRalphAirborne = false;
        bool sawDarkPalette = false;
        bool sawAudienceAirborne = false;
        bool sawBoyShockDoubleCadence = false;
        bool sawBoyEscapeNormalCadence = false;
        bool sawVeranReactionMovement = false;
        bool sawPossessionFlash = false;
        bool sawRalphSword = false;
        bool sawNayruAscent = false;
        bool sawNayruDescent = false;
        bool sawNeutralLinkDuringVeranSpeech = false;
        bool sawSideviewMusic = false;
        bool sawRoomOfRitesMusic = false;
        bool sawVignetteRestartSilence = false;
        bool sawDisasterMusic = false;
        bool sawSadnessMusic = false;
        bool checkedImpaTextboxAnimation = false;
        int originalImpaSlot = -1;
        NpcCharacter? originalImpa = null;
        bool checkedCollapsedImpaSlot = false;
        bool checkedGhostTextboxAnimation = false;
        string swordMessage = DialogueBox.PlainText(nayruDatabase.Text(0x001c).Message);
        string nayruGreeting = DialogueBox.PlainText(nayruDatabase.Text(0x1d00).Message);
        string nayruSecondGreeting = DialogueBox.PlainText(nayruDatabase.Text(0x1d22).Message);
        string ralphIntroduction = DialogueBox.PlainText(nayruDatabase.Text(0x2a00).Message);
        string ralphReply = DialogueBox.PlainText(nayruDatabase.Text(0x2a22).Message);
        string impaRevealSpeech = DialogueBox.PlainText(nayruDatabase.Text(0x5600).Message);
        string ghostThreat = DialogueBox.PlainText(nayruDatabase.Text(0x5602).Message);
        string veranAgeSpeech = DialogueBox.PlainText(nayruDatabase.Text(0x5605).Message);
        string nayruDownAnimation = nayruDatabase.Actor("Nayru").Animation(2);
        string impaRevealAnimation = nayruDatabase.Actor("AftermathImpa").Animation(4);
        string ralphFallAnimation = nayruDatabase.Actor("AftermathRalph").Animation(8);
        while (!_saveData.HasGlobalFlag(GlobalFlag.IntroDone) &&
            scriptFrames < 20000)
        {
            NayruActorRegistry currentActors = nayruIntro.ActorRegistry;
            int visitedVignettes = nayruTrace.OrValues("VignetteVisited");
            sawSideviewMusic |= _sound.ActiveMusic == SoundId.MusLadxSideview;
            sawRoomOfRitesMusic |= _sound.ActiveMusic == SoundId.MusRoomOfRites;
            sawVignetteRestartSilence |= nayruIntro.CurrentVignetteIndex == 0 &&
                nayruIntro.VignetteElapsed is >= 1 and <= 120 && _sound.ActiveMusic == 0;
            sawDisasterMusic |= visitedVignettes != 0 &&
                !currentActors.ContainsKey("AftermathRalph") &&
                _sound.ActiveMusic == SoundId.MusDisaster;
            sawSadnessMusic |= currentActors.ContainsKey("AftermathRalph") &&
                _sound.ActiveMusic == SoundId.MusSadness;
            if (visitedVignettes != 0 && _roomEvents.Active)
            {
                sawHudDuringVignetteSequence |= _hud.Visible;
                hudHiddenDuringVignetteSequence |= !_hud.Visible;
            }
            if (_dialogue.IsOpen && _dialogue.CurrentMessage == nayruGreeting &&
                _runtimeState.ReadWramByte(0xd030) == 0)
                sawLinkFaceNayru = true;
            if (_dialogue.IsOpen && _dialogue.CurrentMessage == nayruSecondGreeting &&
                _runtimeState.ReadWramByte(0xd030) == 0)
                sawLinkFaceNayruSecond = true;
            if (_dialogue.IsOpen && _dialogue.CurrentMessage == ralphReply &&
                _runtimeState.ReadWramByte(0xd030) == 1)
                sawLinkFaceRalph = true;
            if (_dialogue.IsOpen && _dialogue.CurrentMessage == veranAgeSpeech &&
                !_player.Walking)
            {
                sawNeutralLinkDuringVeranSpeech = true;
            }
            if (_dialogue.IsOpen && _dialogue.CurrentMessage == ralphIntroduction &&
                currentActors.TryGetValue("Nayru", out NpcCharacter? listeningNayru) &&
                listeningNayru.CurrentScriptAnimationSource == nayruDownAnimation)
            {
                sawNayruStopSingingForRalph = true;
            }
            if (!checkedImpaTextboxAnimation &&
                _dialogue.IsOpen &&
                _dialogue.CurrentMessage == impaRevealSpeech &&
                currentActors.TryGetValue("Impa", out NpcCharacter? textboxImpa))
            {
                FailIf(_dialogue.NativeTextboxPosition != 0 || _dialogue.SourceTextId != 0x5600,
                    "Impa TX_5600 must honor its imported initial fixed-top text command.");
                originalImpa = textboxImpa;
                originalImpaSlot = Enumerable.Range(0, ObjectSlotPool.Capacity)
                    .Single(index => ReferenceEquals(_entities.InteractionSlots.Resolve(index)?.PresentationNode, textboxImpa));
                int impaFrame = textboxImpa.CurrentAnimationFrame;
                bool impaAdvanced = false;
                Dictionary<string, int> frozenFrames = new();
                foreach (string name in new[]
                         {
                             "Nayru", "Ralph", "Bear", "Monkey", "Rabbit", "Boy", "Bird"
                         })
                {
                    if (currentActors.TryGetValue(name, out NpcCharacter? actor) &&
                        actor.Active)
                    {
                        frozenFrames.Add(name, actor.CurrentAnimationFrame);
                    }
                }
                for (int update = 0; update < 60; update++)
                {
                    nayruIntro.UpdateDuringDialogueFrame();
                    impaAdvanced |= textboxImpa.CurrentAnimationFrame != impaFrame;
                }
                FailIf(
                    !impaAdvanced ||
                    frozenFrames.Any(pair =>
                        currentActors[pair.Key].CurrentAnimationFrame != pair.Value),
                    "Follower Impa did not retain enabled bit 7 and animate under TX_5600, " +
                    "or a Nayru/audience actor without that bit advanced with the textbox.");
                checkedImpaTextboxAnimation = true;
            }
            if (!checkedCollapsedImpaSlot && currentActors.TryGetActive("CollapsedImpa", out NpcCharacter collapsed))
            {
                FailIf(originalImpaSlot < 0 || !ReferenceEquals(collapsed, originalImpa) ||
                    !ReferenceEquals(_entities.InteractionSlots.Resolve(originalImpaSlot)?.PresentationNode, collapsed) ||
                    collapsed.CurrentAnimationOpaquePixels == 0 || collapsed.AnimationRate != 0,
                    "Impa $31:$00 must switch to fainted graphics in its original physical slot and stop animating.");
                checkedCollapsedImpaSlot = true;
            }
            if (!checkedGhostTextboxAnimation &&
                _dialogue.IsOpen &&
                _dialogue.CurrentMessage == ghostThreat &&
                currentActors.TryGetValue("GhostVeran", out NpcCharacter? textboxGhost))
            {
                int ghostFrame = textboxGhost.CurrentAnimationFrame;
                int nayruFrame = currentActors["Nayru"].CurrentAnimationFrame;
                int ralphFrame = currentActors["Ralph"].CurrentAnimationFrame;
                bool ghostAdvanced = false;
                _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
                ghostAdvanced |= textboxGhost.CurrentAnimationFrame != ghostFrame;
                _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
                ghostAdvanced |= textboxGhost.CurrentAnimationFrame != ghostFrame;
                FailIf(
                    !ghostAdvanced ||
                    currentActors["Nayru"].CurrentAnimationFrame != nayruFrame ||
                    currentActors["Ralph"].CurrentAnimationFrame != ralphFrame,
                    "INTERAC_GHOST_VERAN $3e:$00 did not animate through TX_5602's " +
                    "textbox updates, or Nayru/Ralph advanced without enabled bit 7.");
                checkedGhostTextboxAnimation = true;
            }
            if (currentActors.TryGetValue("Impa", out NpcCharacter? revealingImpa) &&
                revealingImpa.Active &&
                revealingImpa.CurrentScriptAnimationSource == impaRevealAnimation &&
                _runtimeState.ReadWramByte(0xd030) == 2)
            {
                sawLinkFaceImpaAfterReveal = true;
            }
            if (currentActors.TryGetValue("Ralph", out NpcCharacter? introRalph) &&
                introRalph.ScriptDrawOffset.Y < 0)
                sawRalphAirborne = true;
            sawDarkPalette |= _currentRoom.TemporaryBackgroundPaletteBlend >= 1.0f;
            foreach (string audienceName in new[] { "Monkey", "Rabbit", "Boy", "Bird" })
            {
                if (currentActors.TryGetValue(audienceName, out NpcCharacter? audience) &&
                    audience.ScriptDrawOffset.Y < 0)
                    sawAudienceAirborne = true;
            }
            if (currentActors.TryGetValue("Boy", out NpcCharacter? shockedBoy))
            {
                if (shockedBoy.CurrentScriptAnimationSource ==
                        nayruDatabase.Actor("Boy").Animation(2) &&
                    Mathf.IsEqualApprox(shockedBoy.AnimationRate, 2.0f))
                {
                    sawBoyShockDoubleCadence = true;
                }
                if (sawBoyShockDoubleCadence && shockedBoy.ScriptDrawOffset.Y < 0 &&
                    Mathf.IsEqualApprox(shockedBoy.AnimationRate, 1.0f))
                {
                    sawBoyEscapeNormalCadence = true;
                }
            }
            if (currentActors.ContainsKey("GhostVeran") && _scene.WarpFade.Color.A >= 0.99f)
                sawPossessionFlash = true;
            if (currentActors.TryGetValue("RalphSword", out NpcCharacter? ralphSword) &&
                ralphSword.Active && ralphSword.CurrentAnimationOpaquePixels > 0)
                sawRalphSword = true;
            if (currentActors.TryGetValue("Nayru", out NpcCharacter? flyingNayru) &&
                flyingNayru.ScriptDrawOffset.Y < 0)
            {
                if (flyingNayru.Position.X == 0x78)
                    sawNayruAscent = true;
                if (flyingNayru.Position == new Vector2(0x28, 0x38))
                    sawNayruDescent = true;
            }
            foreach (NpcCharacter effect in _entities.Entities<NpcCharacter>())
            {
                if (effect.Name.ToString().StartsWith(
                        "NayruIntroEffect_Lightning", StringComparison.Ordinal) &&
                    effect.Active && effect.CurrentAnimationOpaquePixels > 0)
                {
                    sawVisibleLightning = true;
                }
            }
            GroundTreasurePickup? swordGift =
                _scene.WorldRoot.GetNodeOrNull<GroundTreasurePickup>("NayruSwordGift");
            bool giftText = _dialogue.IsOpen && _dialogue.CurrentMessage == swordMessage;
            if (giftText && swordGift is not null)
            {
                sawVisibleSwordGift = true;
                sawSwordPickupPose |= _player.IsHoldingItemOneHand &&
                    swordGift.Held && swordGift.Position == _player.Position + new Vector2(-4, -14);
            }
            // Native treasure grants, then raises the sprite and queues Link's
            // state04 on distinct visits. Keep this textbox open for the pose.
            if (giftText) giftDialogueFrames++;
            if (_dialogue.IsOpen && (!giftText || sawSwordPickupPose || giftDialogueFrames >= 8))
                _dialogue.Close();
            NayruGhostScriptHost ghostScript = nayruIntro.GhostScript;
            CutsceneCommand? ghostCommand = ghostScript.Runner.CurrentCommand;
            int ghostCounter = ghostScript.Runner.Counter;
            int ghostUpdates = ghostScript.Runner.CurrentCommandUpdates;
            Vector2 ghostPosition = ghostScript.PrecisePosition;
            bool initialRise = nayruIntro.CommandRunner.CurrentCommand?.Source.Script == "runVeranGhostSubid0";
            int riseUpdate = nayruIntro.CommandRunner.CurrentCommandUpdates;
            Vector2 risePosition = riseUpdate == 0 && initialRise
                ? OracleObjectPosition.FromPixels(currentActors["GhostVeran"].Position).PrecisePosition
                : nayruIntro.GhostRisePosition;
            bool alarmVisit = nayruIntro.CommandRunner.CurrentCommand is CutsceneNativeCommand { Handler: "SignalImpaReveal" };
            bool escapeVisit = nayruIntro.CommandRunner.CurrentCommand is CutsceneNativeYieldCommand { Handler: "BeginNayruAudienceEscape" };
            int observedSignal = -1;
            PartMovementScratchProbe? signalProbe = null;
            if (alarmVisit || escapeVisit)
            {
                signalProbe = new PartMovementScratchProbe(() => observedSignal = _runtimeState.ReadWramByte(0xcfd0));
                _entities.EnemySlots.Bind(signalProbe, 15);
                _entities.AddEntity(signalProbe);
            }
            StepGameplayUpdates(1, Vector2.Zero);
            if (signalProbe is not null) _entities.RetireEntity(signalProbe);
            if (alarmVisit)
            {
                // Impa's actual script visit is after ENEMY and before all
                // audience slots: they must install source animation on the
                // same update, without ticking the new animation or wait.
                FailIf(observedSignal != 0x0d || _runtimeState.ReadWramByte(0xcfd0) != 0x0e ||
                    nayruIntro.CommandRunner.Counter != 60,
                    "Impa reveal must publish the alarm in its own visit and install the source wait once.");
                foreach (var (name, animation) in new (string, int)[]
                    { ("Bear", 2), ("Monkey", 6), ("Rabbit", 2), ("Boy", 2), ("Bird", 1) })
                {
                    NpcCharacter audience = currentActors[name];
                    var nativeAnimation = new ObjectAnimationRom(0, audience.Record.Id);
                    nativeAnimation.Set(animation);
                    FailIf(audience.CurrentAnimationCounter != nativeAnimation.Counter ||
                        audience.CurrentAnimationParameter != nativeAnimation.Parameter,
                        $"Audience {name} must install the original shocked animation on Impa's signal visit.");
                }
            }
            if (escapeVisit)
            {
                // state5 writes $10 before updateAllObjects, so even the
                // earlier ENEMY probe sees it before any audience dispatch.
                FailIf(observedSignal != 0x10 ||
                    SomariaPrivate<List<FleeingAudience>>(nayruIntro, "_nayruFleeingAudience").Count != 5,
                    "Native palette-complete state must publish escape before all five physical audience visits.");
            }
            if (initialRise)
            {
                Vector2 expected = risePosition;
                if (riseUpdate < 89)
                {
                    expected += Vector2.Up * 0.25f;
                    ghostInitialRiseMoves++;
                }
                else ghostInitialRiseZero = true;
                FailIf(nayruIntro.GhostRisePosition != expected,
                    $"Ghost native rise update {riseUpdate}: expected {expected}, got {nayruIntro.GhostRisePosition}.");
            }
            CheckNayruGhostUpdate(ghostScript, ghostCommand, ghostCounter, ghostUpdates,
                ghostPosition, ref ghostUpwardMoves, ref ghostDownwardMoves);
            scriptFrames++;

            int newVignettes = visitedVignettes & ~observedVignettes;
            if (newVignettes != 0)
            {
                (int Group, int Room) expected = newVignettes switch
                {
                    1 => (0, 0x98),
                    2 => (0, 0x5a),
                    4 => (2, 0x0e),
                    _ => throw new InvalidOperationException(
                        $"Multiple Nayru vignettes advanced on one update (${newVignettes:x2}).")
                };
                FailIf(
                    _rooms.ActiveGroup != expected.Group ||
                    _rooms.CurrentRoom.Id != expected.Room,
                    $"Nayru vignette ${newVignettes:x2} showed " +
                    $"{_rooms.ActiveGroup:x1}:{_rooms.CurrentRoom.Id:x2} instead of " +
                    $"{expected.Group:x1}:{expected.Room:x2}.");
                observedVignettes |= newVignettes;
            }

            if (nayruIntro.ActorRegistry.TryGetValue(
                    "AftermathRalph", out NpcCharacter? aftermathRalph) &&
                aftermathRalph.Active &&
                aftermathRalph.CurrentScriptAnimationSource == ralphFallAnimation)
            {
                ralphFallFrames++;
                if (ralphFallFrames > 60)
                {
                    sawStaticFallenRalph = true;
                    FailIf(
                        aftermathRalph.CurrentAnimationFrame != 9,
                        "Ralph's animation $08 restarted its falling frames during TX_2a03.");
                }
            }
        }
        var audiencePrograms = nayruDatabase.AudienceCommands.Values.SelectMany(commands => commands).ToArray();
        var audienceSources = audiencePrograms.Select(command => command.Source.Script).ToHashSet(StringComparer.Ordinal);
        FailIf(audiencePrograms.Any(command => !nayruTrace.Entries.Any(entry =>
            entry.Phase == CutsceneCommandTracePhase.Started && entry.Source == command.Source)),
            "Each imported audience script must execute its complete source command stream.");
        FailIf(nayruDatabase.RalphPossessionCommands.TakeWhile(command => command.Source.CommandIndex<=40)
            .Any(command => !nayruTrace.Entries.Any(entry =>
            entry.Phase == CutsceneCommandTracePhase.Started && entry.Source == command.Source)),
            "Ralph must execute his independent source script through the phase-$1d handoff.");
        FailIf(nayruDatabase.ImpaAftermathCommands.Where(command => command is not CutsceneGiveItemCommand { TreasureId: TreasureId.Shield })
            .Any(command => !nayruTrace.Entries.Any(entry =>
            entry.Phase == CutsceneCommandTracePhase.Started && entry.Source == command.Source)),
            "Impa must execute her original unlinked gift and aftermath script.");
        FailIf(nayruDatabase.RalphAftermathCommands.Any(command => !nayruTrace.Entries.Any(entry =>
            entry.Phase == CutsceneCommandTracePhase.Started && entry.Source == command.Source)),
            "Ralph's full independent aftermath script must execute every source instruction.");
        FailIf(nayruDatabase.PortalTravelCommands.Any(command => !nayruTrace.Entries.Any(entry =>
            entry.Phase == CutsceneCommandTracePhase.Started && entry.Source == command.Source)),
            "Nayru must execute every source instruction of her independent portal travel script.");
        FailIf(nayruDatabase.PossessionCommands.Any(command => !nayruTrace.Entries.Any(entry =>
            entry.Phase == CutsceneCommandTracePhase.Started && entry.Source == command.Source)),
            "Nayru must execute every source instruction of her independent possession script.");
        FailIf(nayruDatabase.GhostChargeTailCommands.Any(command => !nayruTrace.Entries.Any(entry =>
            entry.Phase == CutsceneCommandTracePhase.Started && entry.Source == command.Source)),
            "Ghost Veran must execute every instruction of his independent charge tail.");
        FailIf(nayruDatabase.HumanVeranCommands.Any(command => !nayruTrace.Entries.Any(entry =>
            entry.Phase == CutsceneCommandTracePhase.Started && entry.Source == command.Source)),
            "Human Veran must execute every instruction of his independent source script.");
        FailIf(nayruDatabase.VignetteLightningCommands.Any(command => !nayruTrace.Entries.Any(entry =>
            entry.Phase == CutsceneCommandTracePhase.Started && entry.Source == command.Source)),
            "The native lightning vignette controller must execute every source instruction, including the loop branches.");
        FailIf(nayruDatabase.VignetteOldManCommands.Take(5).Any(command => !nayruTrace.Entries.Any(entry =>
            entry.Phase == CutsceneCommandTracePhase.Started && entry.Source == command.Source)) ||
            nayruDatabase.VignetteGirlCommands.Take(5).Any(command => !nayruTrace.Entries.Any(entry =>
            entry.Phase == CutsceneCommandTracePhase.Started && entry.Source == command.Source)),
            "The vignette actors must execute their original source scripts through the transition signal.");
        CutsceneCommandTraceEntry[] nayruStarts = nayruTrace.Entries
            .Where(entry => entry.Phase == CutsceneCommandTracePhase.Started &&
                !audienceSources.Contains(entry.Source.Script) &&
                entry.Source.Script is not ("bearSubid00Script_part1" or "ghostVeranSubid1Script_part2" or "humanVeranScript" or "ghostVeranChargeTail" or "nayruPossessionRecovery" or "ralphPossessionRecovery" or "ralphSubid02Script" or "impaScript1" or "nayruPortalTravel" or
                    "birdScript_listeningToNayruGameStart" or "boySubid01Script" or "oldLadySubid1Script" or
                    "interaction6b_subid05Script" or "npcTurnedToOldManCutsceneScript" or "villagerGalSubid00Script"))
            .ToArray();
        int importedTranslateCount = nayruDatabase.Commands
            .Count(command => command is CutsceneTranslateCommand or
                CutsceneParallelTranslateCommand);
        int startedTranslateCount = nayruStarts.Count(entry =>
            entry.Source.Opcode is "translate" or "paralleltranslate");
        int linkVeranFacingMask = nayruTrace.OrValues("LinkVeranFacing");
        int ralphVeranFacingMask = nayruTrace.OrValues("RalphVeranFacing");
        int ghostTrackingPhases = nayruTrace.OrValues("GhostTrackingPhase");
        sawVeranReactionMovement =
            nayruTrace.SawPosition(
                "ActorPosition", "Player", new Vector2(0x58, 0x30)) &&
            nayruTrace.SawPosition(
                "ActorPosition", "Ralph", new Vector2(0x88, 79.5f));
        bool movementFacingShown =
            startedTranslateCount == importedTranslateCount &&
            nayruTrace.Saw("VignetteMovement", "VignetteGirl", 0) &&
            nayruTrace.Entries.Count(entry => entry.Phase == CutsceneCommandTracePhase.Started &&
                entry.Source.Script == "boySubid01Script" && entry.Source.Opcode == "move") == 3 &&
            nayruTrace.Entries.Count(entry => entry.Phase == CutsceneCommandTracePhase.Started &&
                entry.Source.Script == "oldLadySubid1Script" && entry.Source.Opcode == "move") == 2;
        bool vignetteDetailShown =
            nayruTrace.Saw("VignetteGirlJump") &&
            nayruTrace.Saw("VignetteMonkeyHop") &&
            nayruTrace.Saw("VignetteMonkeyPacing") &&
            nayruTrace.Saw("VignetteMonkeyStone") &&
            nayruTrace.Saw("VignetteMonkeyFlicker") &&
            nayruTrace.Count("VignetteExclamation") == 3;
        bool completeCommandTrace = nayruStarts.Length == nayruDatabase.Commands.Count &&
            nayruStarts.Select(entry => entry.Source.CommandIndex)
                .SequenceEqual(Enumerable.Range(0, nayruDatabase.Commands.Count));
        int rumbleRequests = _sound.PlayRequestsFor(SoundId.SndRumble2);
        bool exactCutsceneSounds =
            _sound.PlayRequestsFor(SoundId.SndCloseMenu) == 2 &&
            _sound.PlayRequestsFor(SoundId.SndJump) == 4 &&
            _sound.PlayRequestsFor(SoundId.SndBossDead) == 1 &&
            _sound.PlayRequestsFor(SoundId.SndUnknown5) == 4 &&
            _sound.PlayRequestsFor(SoundId.SndSwordSpin) == 8 &&
            _sound.PlayRequestsFor(SoundId.SndTeleport) == 2 &&
            _sound.PlayRequestsFor(SoundId.SndSwordObtained) == 2 &&
            rumbleRequests is >= 13 and <= 15 &&
            // The six native PART_LIGHTNING animations each spawn two
            // INTERAC_KILLENEMYPUFF ($08) interactions on $c3/$c4.
            _sound.PlayRequestsFor(SoundId.SndKillEnemy) == 1 + 6 * 2 &&
            _sound.PlayRequestsFor(SoundId.SndSwordSlash) == 1 &&
            _sound.PlayRequestsFor(SoundId.SndLightning) == 6 &&
            _sound.PlayRequestsFor(SoundId.SndSlash) == 1 &&
            _sound.PlayRequestsFor(SoundId.SndWarpStart) == 1 &&
            _sound.PlayRequestsFor(SoundId.SndClink) == 13 &&
            _sound.PlayRequestsFor(SoundId.SndBoomerang) == 1 &&
            // Native sword collection plays SND_GETITEM at grant and at grab-mode entry.
            _sound.PlayRequestsFor(SoundId.SndGetItem) == 2;
        // The native enableinput command runs after Link's state08 visit.
        // On the next game update Link returns to state01, without also moving.
        FailIf(!_player.NativeState08Active || _runtimeState.ReadField("wDisabledObjects") != 0 ||
            _runtimeState.ReadField("wMenuDisabled") != 0,
            "Impa's final script update must clear input masks while Link remains in state08.");
        Vector2 releasedPosition = _player.Position;
        StepGameplayUpdates(1, Vector2.Zero);
        FailIf(_player.CutsceneControlled || _player.Position != releasedPosition,
            "Link must return to normal control on the next state08 dispatch.");
        var failedChecks = new List<string>();
        void Check(bool failed, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(failed))] string condition = "")
        {
            if (failed) failedChecks.Add(condition);
        }
        Check(!_saveData.HasGlobalFlag(GlobalFlag.IntroDone));
        Check(!_saveData.HasRoomFlag(group, roomId, OracleSaveData.RoomFlag40));
        Check(_currentRoom.GetMetatile(portalPoint) != 0xd7);
        Check(nayruIntro.CurrentStage != 0);
        Check(nayruIntro.ActorRegistry.Count != 0);
        Check(_roomEvents.Active);
        Check(_player.CutsceneControlled);
        Check(!_hud.Visible);
        Check(_rooms.ActiveGroup != group);
        Check(_rooms.CurrentRoom.Id != roomId);
        Check(observedVignettes != 0x07);
        Check(nayruTrace.Count("LightningSpawn") != 6);
        Check(!sawVisibleLightning);
        Check(!nayruTrace.Saw("CollapsedImpaRendered"));
        Check(!nayruTrace.SawPosition(
                "ActorPosition", "Nayru", new Vector2(0x78, 0x1fc0 / 256.0f)));
        Check(!nayruTrace.Saw("SwordGift"));
        Check(!sawVisibleSwordGift);
        Check(!sawSwordPickupPose);
        Check(_player.IsHoldingItemOneHand);
        Check(!sawHudDuringVignetteSequence);
        Check(hudHiddenDuringVignetteSequence);
        Check(!sawStaticFallenRalph);
        Check(!sawLinkFaceNayru);
        Check(!sawLinkFaceNayruSecond);
        Check(!sawLinkFaceRalph);
        Check(!sawLinkFaceImpaAfterReveal);
        Check(!sawNeutralLinkDuringVeranSpeech);
        Check(!checkedImpaTextboxAnimation);
        Check(!checkedGhostTextboxAnimation);
        Check(!checkedCollapsedImpaSlot);
        Check(!sawNayruStopSingingForRalph);
        Check(!sawRalphAirborne);
        Check(nayruTrace.Count("RalphJump") != 2);
        Check(!sawDarkPalette);
        Check(!nayruTrace.Saw("DarkPalette"));
        Check(!sawAudienceAirborne);
        Check(!nayruTrace.Saw("AudienceAirborne"));
        Check(!sawBoyShockDoubleCadence);
        Check(!sawBoyEscapeNormalCadence);
        Check(!nayruTrace.Saw("BoyEscapeStarted"));
        Check(!nayruTrace.Saw("BoyEscaped"));
        Check(ghostTrackingPhases != 0x3c);
        Check(linkVeranFacingMask != 0x0f);
        Check(ralphVeranFacingMask != 0x0d);
        Check(!sawVeranReactionMovement);
        Check(!sawPossessionFlash);
        Check(!sawRalphSword);
        Check(!nayruTrace.Saw("RalphSwordVisible"));
        Check(!nayruTrace.SawPosition(
                "ActorPosition", "Nayru", new Vector2(0x78, 0x18)));
        Check(!nayruTrace.Saw("GhostHiddenAfterPossession"));
        Check(!nayruTrace.Saw("PostChargeFacing"));
        Check(!nayruTrace.Saw("PossessionSway"));
        Check(!nayruTrace.Saw("PossessionBlink"));
        Check(!nayruTrace.Saw("PossessionMovementSync"));
        Check(ghostUpwardMoves != 68);
        Check(ghostDownwardMoves != 34);
        Check(ghostInitialRiseMoves != 89);
        Check(!ghostInitialRiseZero);
        Check(!nayruTrace.Saw("RalphSwordSpacing"));
        Check(!nayruTrace.Saw("AftermathLinkWalk"));
        Check(!movementFacingShown);
        Check(!vignetteDetailShown);
        Check((nayruTrace.OrValues("AftermathRalphFacing") & 0x07) != 0x07);
        Check(!sawNayruAscent);
        Check(!sawNayruDescent);
        Check(!nayruTrace.Saw("PortalFlight"));
        Check(!completeCommandTrace);
        Check(!sawSideviewMusic);
        Check(!sawRoomOfRitesMusic);
        Check(!sawVignetteRestartSilence);
        Check(!sawDisasterMusic);
        Check(!sawSadnessMusic);
        Check(!exactCutsceneSounds);
        Check(_sound.ActiveMusic != SoundId.MusOverworld);
        Check(_sound.MusicVolume != 3);
        Check(!_inventory.HasTreasure(TreasureId.Sword));
        Check(_inventory.SwordLevel != 1);
        Check(!_inventoryMenu.CanOpenForValidation);
        Check(!_mapMenu.CanOpenNormalForValidation);
        Check(scriptFrames >= 20000);
        FailIf(failedChecks.Count != 0,
            $"The Nayru possession/portal/vignette/aftermath sequence did not complete " +
            $"(failed={string.Join(", ", failedChecks)}, frames={scriptFrames}, stage={nayruIntro.CurrentStage}, " +
            $"faces={sawLinkFaceNayru}/{sawLinkFaceNayruSecond}/" +
            $"{sawLinkFaceRalph}/{sawLinkFaceImpaAfterReveal}, " +
            $"neutralLink={sawNeutralLinkDuringVeranSpeech}, " +
            $"textboxActors={checkedImpaTextboxAnimation}/" +
            $"{checkedGhostTextboxAnimation}, " +
            $"boy={sawBoyShockDoubleCadence}/{sawBoyEscapeNormalCadence}/" +
            $"{nayruTrace.Saw("BoyEscapeStarted")}/{nayruTrace.Saw("BoyEscaped")}" +
            $", track={ghostTrackingPhases:x2}:" +
            $"{linkVeranFacingMask:x2}/{ralphVeranFacingMask:x2}, " +
            $"ghostHidden={nayruTrace.Saw("GhostHiddenAfterPossession")}, " +
            $"listen/down={sawNayruStopSingingForRalph}/" +
            $"{nayruTrace.Saw("PostChargeFacing")}, " +
            $"possession={nayruTrace.Saw("PossessionSway")}/" +
            $"{nayruTrace.Saw("PossessionBlink")}/" +
            $"{nayruTrace.Saw("PossessionMovementSync")}/" +
            $"ghostMoves={ghostUpwardMoves}/{ghostDownwardMoves}, " +
            $"swordSpace={nayruTrace.Saw("RalphSwordSpacing")}, " +
            $"moveFacing={movementFacingShown}, vignette={vignetteDetailShown}, " +
            $"hud={sawHudDuringVignetteSequence}/{hudHiddenDuringVignetteSequence}, " +
            $"ralphTracking={nayruTrace.OrValues("AftermathRalphFacing"):x2}, " +
            $"linkWalk={nayruTrace.Saw("AftermathLinkWalk")}, " +
            $"reaction={sawVeranReactionMovement}, flash={sawPossessionFlash}, " +
            $"sword={sawRalphSword}/{nayruTrace.Saw("RalphSwordVisible")}/" +
            $"{sawSwordPickupPose}/{_player.IsHoldingItemOneHand}, " +
            $"flight={sawNayruAscent}/{sawNayruDescent}/" +
            $"{nayruTrace.Saw("PortalFlight")}, trace={nayruStarts.Length}/" +
            $"{nayruDatabase.Commands.Count}, " +
            $"sfx={exactCutsceneSounds}:jump" +
            $"{_sound.PlayRequestsFor(SoundId.SndJump)}/" +
            $"spin{_sound.PlayRequestsFor(SoundId.SndSwordSpin)}/" +
            $"clink{_sound.PlayRequestsFor(SoundId.SndClink)}/" +
            $"lightning{_sound.PlayRequestsFor(SoundId.SndLightning)}/" +
            $"killPuff{_sound.PlayRequestsFor(SoundId.SndKillEnemy)}/" +
            $"rumble{rumbleRequests}, " +
            $"music={sawSideviewMusic}/{sawRoomOfRitesMusic}/" +
            $"{sawVignetteRestartSilence}/{sawDisasterMusic}/{sawSadnessMusic}/" +
            $"{_sound.ActiveMusic:x2}:{_sound.MusicVolume}).");
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        TimePortal? portal = _entities.Entities<TimePortal>().SingleOrDefault();
        FailIf(portal is null || !portal.Active, "Lightning tile $22=$d7 did not activate portal $e1:$01.");

        _currentRoom.ReplaceMetatile(portalPoint, 0xd7, 0x3a, (long)_animationTicks);
        LoadValidationRoom(group, roomId);
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        portal = _entities.Entities<TimePortal>().SingleOrDefault();
        FailIf(
            _currentRoom.GetMetatile(portalPoint) != 0xd7 || portal is null || !portal.Active ||
            nayruIntro.CurrentStage != 0,
            "Room flag $40 did not restore the opened portal without retriggering the intro.");

        // leave the cached room in its imported state for the independent portal validation.
        _currentRoom.ReplaceMetatile(portalPoint, 0xd7, 0x3a, (long)_animationTicks);
        _saveData.SetRoomFlag(group, roomId, OracleSaveData.RoomFlag40, value: false);
        _saveData.SetRoomFlag(group, roomId, OracleSaveData.RoomFlag80, value: false);
        _roomEvents.CommandTraceSink = null;
        LoadValidationRoom(group, 0x49);
        _sound.PlayMusicIfChanged(SoundId.MusOverworld);
        _sound.SetMusicVolume(3);
        FailIf(!_entities.EntityAdapters<NativeLogicOnlyRoomEntity>().Any(entity =>
            entity.Npc.Record.Id == AgesInteractionId.PlayNayruMusic),
            "Completed intro still allocates the placed $2f interaction before its visit.");
        _entities.AdvanceEntityFrames(FixedUpdateClock.UpdateDelta, _player);
        FailIf(_sound.ActiveMusic != SoundId.MusOverworld || _sound.MusicVolume != 3 ||
            _entities.EntityAdapters<NativeLogicOnlyRoomEntity>().Any(entity => entity.Npc.Record.Id == AgesInteractionId.PlayNayruMusic),
            "Completed intro $2f must delete without changing the existing music.");
        GD.Print("Validated room 0:39's pre-GLOBALFLAG_INTRO_DONE $6b:$01 audience, " +
            "$01/$02/$04/$08/$10 talk mask, cplinkx/turnToFaceLink talk facings, bird " +
            "$02/$03 hop, bit-7 textbox animation, and exact pose resets, " +
            "bear room flag $80 movement, $60/$3e trigger, " +
            "solid dynamic actors and outgoing scrolling, visible singing notes, 120/30/600 " +
            "timing, imported singing OAM and 40-pixel scroll, opposing SPEED_60 notes, all " +
            "Link/Nayru/Ralph/Impa dialogue, neutral Link holds after translated movement, " +
            "and cfd5/cfd6 ghost-facing handoffs with Link's " +
            "8-update and Ralph's 16-update cadence, Nayru's held $02, cached collision target, " +
            "clockwise diagonal rounding and cfd2 left turn, opcode-driven movement " +
            "facings with preserved raw-angle backwalk poses, aftermath Ralph tracking, two Ralph jumps, PALH $99 " +
            "darkening, the boy's $0e-$10 double animation cadence and normal-speed jumping escape, " +
            "boy-inclusive audience escapes, Link/Ralph reaction movement, " +
            "Nayru's stopped singing/down-facing backstep, possession white flash, exact " +
            "palette blink/sway and 150/220-start offset, hand-raised ghost emergence, spaced " +
            "linked Ralph sword, animated aftermath Link walking, Nayru's ascent/landing, fainted Impa, " +
            "portal/vignette lightning, exact $98/$5a/2:$0e room swaps and 937/600/645-update " +
            "actor scripts with jumps, pacing, stone palettes, flicker, and exclamation marks, one-shot Ralph fall, " +
            "visible sword handoff, Fairy Fountain/Nayru/sideview/Room of Rites/" +
            "vignette-stop/Disaster/Sadness/room-music cue chain, " +
            "all actor/part/treasure SFX calls and repeated global-frame cues, " +
            "$22=$d7/flag $40, aftermath, and persistent completion.");
    }

    [Godot.IgnoreMember]
    private void ValidateRalphPortalDepartureEvent() => ValidateRalphPortalDepartureCore(false);
    [Godot.IgnoreMember]
    private void ValidateRalphPortalMovementPublicationRom()
    {
        foreach(bool batched in new[]{false,true})
        { ReinitializeGameplayForValidation();ValidateRalphPortalDepartureCore(true,batched); }
    }
    [Godot.IgnoreMember]
    private void ValidateRalphPortalDepartureCore(bool nativeMovement, bool batched=false)
    {
        void StepRoomEventFrames(int frames)
        {
            Application.StepLogicalUpdates(frames, Vector2.Zero, batched: batched);
        }
        RalphPortalEvent ralphEvent = _roomEvents.Get<RalphPortalEvent>();
        ScriptMovementPublicationTrace? motion=nativeMovement?new(_runtimeState,source=>
        {
            if(source.SourceLine!=2388)return null;
            var actor=SomariaPrivate<NpcCharacter>(ralphEvent,"_ralph");
            return (0x28,8,actor.Position);
        }):null;
        ValidationCutsceneTrace commandTrace = new ValidationCutsceneTrace{Forward=motion};
        _roomEvents.CommandTraceSink = commandTrace;
        _sound.ClearPlayRequestAudit();
        // Ralph's departure is the immediate post-possession room-entry
        // event. Declare that story fixture here instead of inheriting
        // GLOBALFLAG_INTRO_DONE from the Nayru validation.
        _saveData.SetGlobalFlag(GlobalFlag.IntroDone);
        _saveData.SetGlobalFlag(
            AgesGlobalFlag.RalphEnteredPortal, value: false);
        _saveData.SetGlobalFlag(AgesGlobalFlag.MakuTreeDisappeared);
        _saveData.SetMakuTreeState(1);
        _saveData.SetRoomFlag(0, 0x38, OracleSaveData.RoomFlagLayoutSwap);
        // Direct entry allocates the placed $37 before its first handler
        // rejects the source direction and deletes it.
        LoadValidationRoom(0, 0x39);
        FailIf(_entities.EntityAdapters<NativeEventScriptNpcRoomEntity>().Where(entity => entity.Npc.Record is { Id: 0x37, SubId: 0x0d }).SingleOrDefault() is not { NativeInitializationPending: true },
            "Direct entry must retain Ralph's native state-zero allocation.");
        StepRoomEventFrames(1);
        FailIf(_entities.EntityAdapters<NativeEventScriptNpcRoomEntity>().Where(entity => entity.Npc.Record is { Id: 0x37, SubId: 0x0d }).Any() || ralphEvent.HasState,
            "INTERAC_RALPH $37:$0d ignored its DIR_RIGHT room-entry guard.");

        LoadValidationRoom(0, 0x38);
        _player.WarpTo(new Vector2(151, 48));
        _player.Face(Vector2I.Right);
        _transitions.BeginValidationScroll(_player, Vector2I.Right, 0x39);
        FailIf(!_transitions.IsTransitioning || _transitions.ScrollActive,
            "Room 0:38 -> 0:39 must use checkRoomPack's white fade, not scrolling.");
        for (int visit = 0; visit < 130 && _currentRoom.Id != 0x39; visit++)
            StepRoomEventFrames(1);
        var ralph = _npcNodes.Find(npc => npc.Record is { Id: 0x37, SubId: 0x0d });
        FailIf(ralph is null || !ralph.Active || !ralphEvent.InitializationPending ||
            _entities.EntityAdapters<NativeEventScriptNpcRoomEntity>().Where(entity => entity.Npc.Record is { Id: 0x37, SubId: 0x0d }).SingleOrDefault() is not { NativeInitializationPending: true },
            "Destination placement must retain Ralph's unvisited original slot at $28/$18.");
        StepRoomEventFrames(1);
        FailIf(_player.NativeCutsceneControlled || ralphEvent.Counter != 40 ||
            _runtimeState.ReadField("wDisabledObjects") != 0x81 ||
            _runtimeState.ReadField("wMenuDisabled") != 0x80 || !_transitions.IsTransitioning,
            "Ralph's state-zero script must install its full 40-update wait during the arrival palette, not after it.");

        StepRoomEventFrames(39);
        FailIf(_dialogue.IsOpen || ralphEvent.Counter != 1, "Ralph's introductory wait ended early.");
        StepRoomEventFrames(1);
        FailIf(
            !_dialogue.IsOpen || _dialogue.CurrentMessage !=
            "The Maku Tree?\nThis is more\nof Veran's work!\nLink! You made\nit! Veran just\nleapt through\nthis Time\nPortal! If we go\nback in time, we\nshould be able\nto save Nayru\nand the Maku\nTree! I'm\ncoming, Nayru!",
            "TX_2a1e did not open after Ralph's original 40-update wait.");

        _dialogue.Close();
        StepRoomEventFrames(1);
        StepRoomEventFrames(29);
        FailIf(
            ralphEvent.Counter != 1 || ralph.Position != new Vector2(0x18, 0x28),
            "Ralph's post-text 30-update wait ended early.");
        StepRoomEventFrames(1);
        FailIf(
            ralph.CurrentAnimationFrame != 0,
            "Ralph did not select animation $01 after the post-text wait.");
        StepRoomEventFrames(2);
        FailIf(
            ralph.Position != new Vector2(0x18, 0x28),
            "Ralph moved during the setspeed/setangle script-command updates.");
        StepRoomEventFrames(1);
        FailIf(
            ralphEvent.Counter != 17 || ralph.Position != new Vector2(0x18, 0x28),
            "Ralph did not install applyspeed counter $11 on its own script update.");

        // Original slot trace: counter2=$06, x=$23, animCounter=$01.
        // On the next visit counter2=$05, x=$24 and animation reloads $10.
        StepRoomEventFrames(11);
        FailIf(
            ralph.Position != new Vector2(0x23, 0x28) ||
            ralph.CurrentAnimationFrame != 0 || ralph.CurrentAnimationCounter != 1 ||
            ralphEvent.Counter != 6,
            $"Ralph's native SPEED_100/animation boundary differs: pos={ralph.Position}, " +
            $"frame={ralph.CurrentAnimationFrame}, animation counter={ralph.CurrentAnimationCounter}, " +
            $"movement counter={ralphEvent.Counter}.");
        StepRoomEventFrames(1);
        FailIf(
            ralph.Position != new Vector2(0x24, 0x28) ||
            ralph.CurrentAnimationFrame != 1 || ralph.CurrentAnimationCounter != 16 ||
            ralphEvent.Counter != 5,
            "Ralph's animation $01 did not reload on its original 16th animation visit.");
        StepRoomEventFrames(3);
        FailIf(
            ralph.Position != new Vector2(0x27, 0x28) || ralphEvent.Counter != 2,
            "Ralph's SPEED_100 movement skipped an update.");
        StepRoomEventFrames(1);
        FailIf(
            ralph.Position != new Vector2(0x28, 0x28) ||
            ralphEvent.Counter != 1,
            "applyspeed $11 did not move Ralph exactly 16 pixels to the portal.");
        StepRoomEventFrames(1);
        FailIf(
            ralphEvent.Counter != 0 || ralphEvent.Flickering ||
            ralph.Position != new Vector2(0x28, 0x28),
            "Ralph's counter2 path did not pause for one update after reaching zero.");
        StepRoomEventFrames(1);
        FailIf(
            ralph.CurrentAnimationFrame != 0 || ralphEvent.Flickering,
            "Ralph did not select portal animation $09.");
        StepRoomEventFrames(2);
        FailIf(
            ralphEvent.Counter != 45 || ralphEvent.Flickering ||
            _sound.LastPlayRequestForValidation() !=
                SoundId.SndMysterySeed ||
            _sound.PlayRequestsFor(SoundId.SndMysterySeed) != 1,
            "Ralph's var3f=$2d and SND_MYSTERY_SEED commands lost their script updates.");
        StepRoomEventFrames(1);
        bool firstFlickerVisibility = (_entities.FrameCounter & 1) != 0;
        FailIf(
            !ralphEvent.Flickering || ralphEvent.Counter != 44 ||
            ralph.CurrentAnimationFrame != 0 || ralph.Visible != firstFlickerVisibility ||
            ralphEvent.Completed,
            "Ralph did not select animation $09 and begin the $2d-frame parity flicker.");
        StepRoomEventFrames(1);
        FailIf(
            ralph.Visible == firstFlickerVisibility || ralphEvent.Counter != 43,
            "Ralph's objectFlickerVisibility b=$01 did not alternate every update.");
        StepRoomEventFrames(42);
        FailIf(
            !ralphEvent.HasState || ralphEvent.Counter != 1 ||
            ralphEvent.Completed || !ralph.Active,
            "Ralph's $2d-frame portal flicker completed one update early.");
        StepRoomEventFrames(1);
        FailIf(
            ralphEvent.HasState || !ralphEvent.Completed || ralph.Active ||
            _player.CutsceneControlled ||
            _sound.ActiveMusic != SoundId.MusOverworld ||
            !_saveData.HasGlobalFlag(AgesGlobalFlag.RalphEnteredPortal),
            "Ralph's departure did not set GLOBALFLAG_RALPH_ENTERED_PORTAL $40 and restore input.");

        LoadValidationRoom(0, 0x39);
        FailIf(_entities.EntityAdapters<NativeEventScriptNpcRoomEntity>().Where(entity => entity.Npc.Record is { Id: 0x37, SubId: 0x0d }).SingleOrDefault() is not { NativeInitializationPending: true },
            "Completed Ralph must still allocate before its state-zero rejection.");
        StepRoomEventFrames(1);
        FailIf(_entities.EntityAdapters<NativeEventScriptNpcRoomEntity>().Where(entity => entity.Npc.Record is { Id: 0x37, SubId: 0x0d }).Any() || ralphEvent.HasState,
            "Ralph's one-shot portal event retriggered after flag $40.");

        CutsceneCommandTraceEntry[] starts = commandTrace.Entries
            .Where(entry => entry.Phase == CutsceneCommandTracePhase.Started)
            .ToArray();
        string[] expectedOpcodes =
        {
            "disableinput", "wait", "showtext", "wait", "setanimation",
            "setspeed", "setangle", "applyspeed", "setanimation",
            "writeobjectbyte", "playsound", "flicker", "setglobalflag",
            "native", "enableinput", "scriptend"
        };
        FailIf(
            starts.Length != expectedOpcodes.Length ||
            starts.Where((entry, index) =>
                entry.Source.Script != "ralphSubid0dScript" ||
                entry.Source.CommandIndex != index ||
                entry.Source.Opcode != expectedOpcodes[index] ||
                entry.Source.SourceLine <= 0).Any(),
            "The importer-generated Ralph command trace lost script labels, " +
            "source lines, command order, or typed opcodes.");
        int flickerCompletionUpdate = commandTrace.Entries.Single(entry =>
            entry.Source.CommandIndex == 11 &&
            entry.Phase == CutsceneCommandTracePhase.Completed).ScriptUpdate;
        FailIf(
            starts[12].ScriptUpdate != flickerCompletionUpdate ||
            starts[13].ScriptUpdate != flickerCompletionUpdate ||
            starts[14].ScriptUpdate != flickerCompletionUpdate ||
            starts[15].ScriptUpdate != flickerCompletionUpdate,
            "Ralph's completion flag, native music restore, enableinput, and " +
            "scriptend did not continue on the final flicker update.");
        FailIf(motion is not null&&(motion.MotionVisits!=16||motion.Visited.Count!=1),
            "Portal Ralph must publish every one of the source's16 applyspeed steps.");
        _roomEvents.CommandTraceSink = null;

        GD.Print("Validated room 0:39 Ralph $37:$0d DIR_RIGHT guard, TX_2a1e, " +
            "40/30 waits, per-command script cadence, animation $01, 16-pixel SPEED_100 " +
            "movement, animation $09, SND_MYSTERY_SEED, $2d-frame flicker, " +
            "same-update completion chain, imported source trace, MUS_OVERWORLD restore, " +
            "and persistent GLOBALFLAG $40.");
    }
}

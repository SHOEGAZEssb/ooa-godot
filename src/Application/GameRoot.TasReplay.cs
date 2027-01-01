namespace Oracles;

public partial class GameRoot
{
    private TasReplayCapture? _tasReplay;
    private TasLivePlaybackRoot? _tasLive;
    private bool _tasCapturePending;
    private bool _tasGameplayPending;
    private readonly Queue<(byte Held, byte Pressed)> _tasDisplayPolls = new();
    private bool? _tasPreviousRenderLoop;
    private int _tasRowsPerHost = 1;

    internal void AttachTasLivePlayback(TasLivePlaybackRoot viewer) => _tasLive = viewer;

    // Run the same capture plan up to the next LCD paint, not one tick per host frame.
    internal bool AdvanceLiveTasFrame(int rowBudget, bool replacePendingPaint = false)
    {
        if (replacePendingPaint)
        {
            // Interactive fast-forward may replace an intermediate paint
            // with a later one, but never changes or omits a capture-plan row.
            if (_tasLive is null || _tasReplay?.CapturePixels != false)
                throw new InvalidOperationException("Only live viewing may replace an intermediate paint.");
            _tasCapturePending = false;
        }
        AdvanceTasReplay(rowBudget);
        return _tasCapturePending;
    }

    private bool TryStartTasReplay()
    {
        const string inputPrefix = "--tas-input=";
        const string outputPrefix = "--tas-output=";
        var args = OS.GetCmdlineUserArgs();
        var input = Array.Find(args, arg => arg.StartsWith(inputPrefix, StringComparison.Ordinal));
        Func<string?>? liveInput = _tasLive?.LiveInput;
        if (input is null && liveInput is null) return false;

        try
        {
            var output = Array.Find(args, arg => arg.StartsWith(outputPrefix, StringComparison.Ordinal));
            if (output is null || output.Length == outputPrefix.Length || input is not null && input.Length == inputPrefix.Length)
                throw new ArgumentException("Supply both --tas-input=FILE and --tas-output=DIRECTORY.");
            bool capturePixels = _tasLive is null && !args.Contains("--tas-state-only");
            // State-only captures can execute multiple original input/continuation
            // rows per host visit. Pixel captures still need each real LCD paint.
            string? batch = System.Environment.GetEnvironmentVariable("ORACLE_TAS_HOST_BATCH");
            if (!capturePixels && _tasLive is null)
            {
                _tasRowsPerHost = 128;
                if (batch is not null &&
                    (!int.TryParse(batch, out _tasRowsPerHost) || _tasRowsPerHost is < 1 or > 256))
                    throw new ArgumentException("ORACLE_TAS_HOST_BATCH must be between 1 and 256.");
            }
            if ((capturePixels || _tasLive is not null) && DisplayServer.GetName() == "headless")
                throw new InvalidOperationException("Pixel replay needs a renderer. Use an offscreen display, not --headless.");

            const string firstFramePrefix = "--tas-capture-start=";
            var firstFrameArg = Array.Find(args, arg => arg.StartsWith(firstFramePrefix, StringComparison.Ordinal));
            int firstFrame = 0;
            if (firstFrameArg is not null &&
                (!int.TryParse(firstFrameArg[firstFramePrefix.Length..], out firstFrame) || firstFrame < 0))
                throw new ArgumentException("Supply a nonnegative --tas-capture-start=FRAME.");
            const string firstSlotPrefix = "--tas-slot-start-update=";
            var firstSlotArg = Array.Find(args, arg => arg.StartsWith(firstSlotPrefix, StringComparison.Ordinal));
            int firstSlotUpdate = 0;
            if (firstSlotArg is not null &&
                (!int.TryParse(firstSlotArg[firstSlotPrefix.Length..], out firstSlotUpdate) || firstSlotUpdate < 0))
                throw new ArgumentException("Supply a nonnegative --tas-slot-start-update=UPDATE.");
            _tasReplay = new(input is null ? "" : input[inputPrefix.Length..], output[outputPrefix.Length..], capturePixels,
                args.Contains("--tas-object-slots"), firstFrame, firstSlotUpdate, _tasLive is not null,
                fullSlotRows: args.Contains("--tas-full-slot-rows"), liveInput: liveInput,
                projectionOnlySlots: args.Contains("--tas-projection-only-slots"));
            _persistSaveData = false;
            _selectedGame = _launchOptions.DirectGame;
            // Pin the movie's game without inheriting direct room/debug launch
            // semantics when the recorded inputs create and open a file.
            _launchOptions = new LaunchOptions([]);
            _sound.SelectContent(new OracleSoundData(AssetRoot));
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
            // The console's hardware bootstrap is outside the port. Both traces
            // begin with the first update of the game's Capcom intro.
            StartFrontend(startAtTitle: false);
            if (_tasReplay.DisplayFrames)
            {
                RenderingServer.FramePostDraw += CaptureTasFrame;
                if (capturePixels && firstFrame > 0)
                {
                    _tasPreviousRenderLoop = RenderingServer.RenderLoopEnabled;
                    RenderingServer.RenderLoopEnabled = false;
                }
            }
        }
        catch (Exception exception)
        {
            FailTasReplay(exception);
        }
        return true;
    }

    private void AdvanceTasReplay(int? rowBudget = null)
    {
        for (int row = 0; row < (rowBudget ?? _tasRowsPerHost) && _tasReplay is not null && !_tasCapturePending; row++)
        {
            bool preparing = _loadingSavedGame || _gameplayPreparation is not null && !GameplayPrepared;
            AdvanceTasReplayRow();
            if (preparing || _loadingSavedGame || _gameplayPreparation is not null && !GameplayPrepared)
                break;
        }
    }

    private void AdvanceTasReplayRow()
    {
        if (_tasCapturePending) return;

        try
        {
            switch (AdvanceTasPlan(_tasReplay!))
            {
                case TasPlanResult.End:
                    FinishTasReplay(0, "Movie finished");
                    return;
                case TasPlanResult.InputRefused:
                    GD.PushError("TAS replay: a new input row arrived while the previous object pass was suspended.");
                    FinishTasReplay(TasReplayCapture.InputAdmissionMismatchExitCode, "Input admission diverged");
                    return;
                case TasPlanResult.Continue:
                    return;
                case TasPlanResult.Paint:
                    break;
                default:
                    throw new InvalidOperationException("Unknown TAS plan result.");
            }
            _tasCapturePending = true;
            _tasLive?.Present(_tasReplay!.PlannedFrames - 1, _tasReplay.UpdateCount);
            if (_tasPreviousRenderLoop.HasValue)
                RenderingServer.RenderLoopEnabled = true;
        }
        catch (Exception exception)
        {
            FailTasReplay(exception);
        }
    }

    internal enum TasPlanResult { Continue, Paint, End, InputRefused }

    /// <summary>Admits one replay row and keeps the published scene intact until the next gameplay entry.</summary>
    internal TasPlanResult AdvanceTasPlan(TasReplayCapture replay)
    {
        if (_loadingSavedGame)
        {
            AdvanceGameplayPreparation();
            return TasPlanResult.Continue;
        }
        bool hasRow = replay.TryReadRow(out bool advance, out bool capture);
        if (hasRow && !advance)
        {
            // without a new thread entry the LCD can repeat the previous OAM
            // through a graphics wait. Keep every continuation with its poll.
            if (_tasGameplayPending) _tasDisplayPolls.Enqueue((replay.Held, replay.Pressed));
            else RunTasDisplayPoll(replay.Held, replay.Pressed);
            return replay.ShouldCaptureImage(capture) ? TasPlanResult.Paint : TasPlanResult.Continue;
        }
        if (_tasGameplayPending)
        {
            _tasGameplayPending = false;
            RunTasUpdate();
            while (_tasDisplayPolls.TryDequeue(out var poll))
                RunTasDisplayPoll(poll.Held, poll.Pressed);
        }
        if (!hasRow) return TasPlanResult.End;
        if (!TryAdmitTasUpdate(replay)) return TasPlanResult.InputRefused;
        TryResetAtPhysicalPoll(replay.Held);
        var state = TasState(includeGameplay: true, includeObjectSlots: replay.CaptureSlotsForNextUpdate,
            encoder: replay);
        replay.RecordUpdate(state);
        _tasLive?.ObserveUpdate(replay.UpdateCount, replay.Held, replay.Pressed, state);

        // bank0 draws the gameplay thread's sprites into wOam for the next VBlank.
        // hold this poll until the next entry even when seeking past this picture.
        if (capture && replay.DisplayFrames && _gameplaySession is { Active: true } && _newGameIntro is null)
            _tasGameplayPending = true;
        else RunTasUpdate();
        return replay.ShouldCaptureImage(capture) ? TasPlanResult.Paint : TasPlanResult.Continue;
    }

    private void RunTasUpdate()
    {
        RunApplicationUpdate(pollReset: false);
        AdvanceGameplayPreparation();
    }

    private void RunTasDisplayPoll(byte held, byte pressed)
    {
        // a foreground graphics refresh has not yet sampled game keys.
        if (_gameplaySession?.ForegroundGraphicsWaiting == true)
            TasReplayCapture.ApplyInput(_applicationInput, held, pressed);
        AdvanceTasDisplayContinuation(held);
        AdvanceGameplayPreparation();
    }

    internal bool TryAdmitTasUpdate(TasReplayCapture replay)
    {
        if (_gameplaySession?.ObjectPassSuspended == true)
        {
            // a pending pass reuses its previous game keys. This row
            // requires a new update; never overwrite or count its input.
            replay.RecordInputAdmissionMismatch(TasState(includeGameplay: true, includeObjectSlots: replay.CaptureObjectSlots));
            return false;
        }
        replay.ApplyInput(_applicationInput);
        return true;
    }

    internal bool AdvanceTasDisplayContinuation(int physicalKeys = 0)
    {
        // a captured LCD paint can occur while graphics DMA has suspended an
        // object pass. Resume it without recording a second main update.
        if (_gameplaySession?.ObjectPassSuspended != true)
        {
            // a poll between thread entries can reset the system during the save.
            // the next logical row still owns the first intro update.
            TryResetAtPhysicalPoll(physicalKeys);
            return false;
        }
        AdvanceApplicationUpdate();
        return true;
    }

    private void CaptureTasFrame()
    {
        if (!_tasCapturePending || _tasReplay is null) return;
        try
        {
            if (_tasReplay.CapturePixels)
            {
                using var image = GetViewport().GetTexture().GetImage();
                _tasReplay.WriteImage(image, TasState());
            }
            else _tasLive?.UpdateVisualSimilarity();
            _tasCapturePending = false;
        }
        catch (Exception exception)
        {
            FailTasReplay(exception);
        }
    }

    private object TasState(bool includeGameplay = false, bool includeObjectSlots = false, TasReplayCapture? encoder = null)
    {
        var replay = encoder ?? _tasReplay;
        var active = _gameplaySession is { Active: true };
        // A room is already mounted before bank1's linkSummonedCutscene
        // hands off to standardGameState. Only the visit uses standard state.
        bool summoning = _arrival is { VisitingRoom: false } ||
            _seasonsGameplay?.SummonedArrivalOwnsUpdate == true;
        // The pregame screen is prepared before the native task takes over
        // and can remain present until the following arrival load.
        bool prologueActive = _newGameIntro is
        {
            GraphicsLoadPending: false,
            CurrentStage: not (Stage.RestartGame or Stage.LoadingArrival or Stage.Complete)
        };
        bool initializingGame = _seasonsGameplay?.Opening?.InitializingGame == true;
        var random = _random.CurrentBytes;
        bool? linkOccupied = _arrival?.LinkObjectAllocated ?? _seasonsGameplay?.SummonedArrivalLinkAllocated
            ?? (active && !initializingGame ? _scene.Player.NativeObjectSlotAllocated : (bool?)null);
        var diagnostics = !includeObjectSlots ? null : _newGameIntro is { GraphicsLoadPending: false } intro
            ? TasObjectSlots.CapturePregame(intro, _selectedGame, replay?.IncludeRawSlots ?? true)
            : active && _newGameIntro is null
                ? TasObjectSlots.Capture(_gameplaySession!, _scene.Player, linkOccupied, replay?.RawSlotCache, replay?.IncludeRawSlots ?? true) : null;
        return new
        {
            frontend = _frontendIntro?.Stage.ToString(),
            frontend_state = _frontendIntro?.State,
            frontend_counter = _frontendIntro?.Counter,
            white_fade_offset = _frontendIntroScreen?.WhiteFadeOffset,
            displayed_white_fade_offset = _frontendIntroScreen?.DisplayedWhiteFadeOffset,
            file_select = _mainMenu is not null,
            menu_page = _mainMenu?.CurrentPage.ToString(),
            menu_cursor = _mainMenu?.Cursor,
            pregame = _newGameIntro is not null,
            prologue_stage = _newGameIntro?.CurrentStage.ToString(),
            prologue_dialogue_open = prologueActive ? _newGameIntroScreen?.Dialogue.IsOpen : null,
            prologue_dialogue_position = prologueActive ? _newGameIntroScreen?.Dialogue.NativeTextboxPosition : null,
            group = active ? (int?)_rooms.ActiveGroup : null,
            room = active ? (int?)_rooms.CurrentRoom.Id : null,
            link_x = active ? (float?)_scene.Player.Position.X : null,
            link_y = active ? (float?)_scene.Player.Position.Y : null,
            hud = active && !prologueActive && _newGameIntro is null
                ? _scene.Hud.CaptureTasState(_scene.StatusStripPresented)
                : Hud.AbsentTasState(),
            text_content = prologueActive
                ? _newGameIntroScreen?.Dialogue.CaptureTasTextContent()
                : active && _newGameIntro is null ? _scene.Dialogue.CaptureTasTextContent() : null,
            object_slots = encoder is not null ? encoder.EncodeObjectSlots(diagnostics?.Slots) : diagnostics?.Slots,
            rng = new { h_rng1 = random.Rng1, h_rng2 = random.Rng2, calls = _random.Calls },
            graphics_residency = active && includeGameplay ? _gameplaySession!.Entities.ObjectGraphics.CaptureResidency() : null,
            link_protection_writer = active && includeObjectSlots ? _scene.Player.CaptureTasProtectionWriter() : null,
            link_motion = active && includeObjectSlots ? new
            {
                normal_owner = _scene.Player.NativePlanarMotionPublished,
                owner_context = _scene.Player.CaptureTasMotionOwnerContext(),
                transition_context = _gameplaySession!.Transitions.IsTransitioning
                    ? _gameplaySession.Transitions.CaptureTasTransitionContext() : null,
                walls_owner = _scene.Player.NativeWallProbePublished,
                visibility_owner = _scene.Player.NativeLinkVisibilityPublished,
                body_visibility = _scene.Player.Visible,
                visibility_register = _gameplaySession!.Rooms.RuntimeState.ReadWramByte(0xd01a),
                menu = _gameplaySession!.Menus.Lifecycle.CurrentPhase.ToString(),
                requested_angle = _gameplaySession.Rooms.RuntimeState.ReadField("wLinkAngle"),
                disabled = _gameplaySession.Rooms.RuntimeState.ReadField("wDisabledObjects"),
                scroll = _gameplaySession.Rooms.RuntimeState.ReadField("wScrollMode"),
                suppression = _gameplaySession.Rooms.RuntimeState.ReadField("wcc95"),
                forced_state = _gameplaySession.Rooms.RuntimeState.ReadField("wLinkForceState"),
                immobilized = _gameplaySession.Rooms.RuntimeState.ReadField("wLinkImmobilized"),
                in_air = _gameplaySession.Rooms.RuntimeState.ReadField("wLinkInAir"),
                swimming = _gameplaySession.Rooms.RuntimeState.ReadField("wLinkSwimmingState"),
                text = _scene.Dialogue.NativeTextActive,
                palette = _gameplaySession.Rooms.RuntimeState.ReadField("wPaletteThread_mode"),
                instrument = _gameplaySession.Rooms.RuntimeState.ReadField("wLinkPlayingInstrument"),
                object_index = _gameplaySession.Rooms.RuntimeState.ReadField("wLinkObjectIndex"),
                menu_disabled = _gameplaySession.Rooms.RuntimeState.ReadField("wMenuDisabled"),
                grab = _gameplaySession.Rooms.RuntimeState.ReadField("wLinkGrabState"),
                slippery = _gameplaySession.Rooms.RuntimeState.ReadField("wIsTileSlippery"),
                turn = _gameplaySession.Rooms.RuntimeState.ReadField("wLinkTurningDisabled"),
                push = _gameplaySession.Rooms.RuntimeState.ReadField("wForceLinkPushAnimation"),
                death = _gameplaySession.Rooms.RuntimeState.ReadField("wLinkDeathTrigger"),
                active_tile_position = _gameplaySession.Rooms.RuntimeState.ReadField("wActiveTilePos"),
                active_tile_index = _gameplaySession.Rooms.RuntimeState.ReadField("wActiveTileIndex"),
                active_tile_type = _gameplaySession.Rooms.RuntimeState.ReadField("wActiveTileType"),
                screen_transition_delay = _gameplaySession.Rooms.RuntimeState.ReadField("wScreenTransitionDelay")
            } : null,
            palette_timing = active && includeGameplay ? new
            {
                arrival_offset = _gameplaySession!.Transitions.NativeArrivalPaletteOffset,
                palette_active = _gameplaySession.Transitions.PaletteFadeActive,
                native_mode = _gameplaySession.Transitions.NativePaletteThreadMode,
                cutscene_index = _gameplaySession.Rooms.RuntimeState.ReadWramByte(NativeCutsceneRequest.IndexAddress),
                cutscene_state = _gameplaySession.Rooms.RuntimeState.ReadField("wCutsceneState")
            } : null,
            gameplay = active && includeGameplay && _newGameIntro is null && !summoning && !initializingGame &&
                !_gameplaySession!.Transitions.NativeRoomLoadPending ? TasGameplayState(_gameplaySession!) : null
        };
    }

    private object TasGameplayState(GameplaySession session)
    {
        var link = _scene.Player;
        var inventory = session.Inventory;
        var memory = inventory.RuntimeState;
        // The Game Boy stores the low and high bytes of each 8.8 coordinate.
        static int FixedCoordinate(float value) => (int)MathF.Round(value * 256) & 0xffff;
        return new
        {
            group = _rooms.ActiveGroup,
            room = session.Transitions.NativeSelectedRoomId,
            x_fixed = FixedCoordinate(link.PrecisePosition.X),
            y_fixed = FixedCoordinate(link.PrecisePosition.Y),
            facing = memory.ReadWramByte(0xd008),
            link_anim_mode = memory.ReadWramByte(0xd030),
            link_anim_graphic = memory.ReadWramByte(0xd031),
            link_anim_counter = memory.ReadWramByte(0xd020),
            health_quarters = inventory.HealthQuarters,
            max_health_quarters = inventory.MaxHealthQuarters,
            rupees = inventory.Rupees,
            equipped_a = inventory.EquippedA,
            equipped_b = inventory.EquippedB,
            sword_level = inventory.SwordLevel,
            dialogue_open = _scene.Dialogue.IsOpen,
            dialogue_position = _scene.Dialogue.NativeTextboxPosition
        };
    }

    private void FailTasReplay(Exception exception)
    {
        GD.PushError($"TAS replay: {exception}");
        FinishTasReplay(1, exception.Message);
    }

    private void FinishTasReplay(int exitCode, string status)
    {
        StopTasReplay();
        if (_tasLive is not null) _tasLive.Finish(exitCode, status);
        else GetTree().Quit(exitCode);
    }

    private void StopTasReplay()
    {
        if (_tasReplay is null) return;
        if (_tasReplay.DisplayFrames) RenderingServer.FramePostDraw -= CaptureTasFrame;
        if (_tasPreviousRenderLoop is bool previous)
        {
            RenderingServer.RenderLoopEnabled = previous;
            _tasPreviousRenderLoop = null;
        }
        _tasGameplayPending = false;
        _tasDisplayPolls.Clear();
        _tasReplay.Dispose();
        _tasReplay = null;
    }
}

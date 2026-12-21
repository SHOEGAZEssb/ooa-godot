
namespace Oracles;

/// <summary>
/// Each <see cref="AdvanceOneOriginalUpdate"/> runs one runIntro step, including shared RNG and sound
/// requests.
/// </summary>
internal sealed class FrontendIntroController
{
    private readonly FrontendIntroDatabase _data;
    private int _bobCounter;
    private bool _bobHigh;
    internal SeasonsIntroRider? Rider { get; private set; }
    internal int RidingScrollX { get; private set; }
    private readonly FrontendIntroScreen _screen;
    private readonly MainMenuScreen _titleScreen;
    private readonly OracleRandom _random;
    private readonly Action _restartSound;
    private readonly Action<int> _playSound;
    private readonly Action _openFileSelect;
    private readonly List<FrontendBirdState> _birds = [];
    private FrontendSequenceValue[] _templeInput = [];
    private int _templeInputIndex;
    private int _templeInputRemaining;
    private bool _templeInputDone;
    private int _fadeUpdate;
    private int _fadeDuration;
    private int _fadeDivisor;
    private bool _fadeToWhite;
    private bool _latchFadeOnVBlank;
    private int _restartStep;
    private int _groundStepCounter;
    private int _spritePaletteCounter;
    private int _castleScrollCounter;
    private int _castleHorseFrameCounter;
    private int _castleHorseTerminalEventsRemaining;
    private int _treeScrollCounter;
    private int _titleSoundCounter;
    private bool? _pendingTitleBlink;
    private int _titleRevealIndex;
    private int _flashCounter;
    private int _triforceCounter;
    private int _triforceSubstate;
    private int _templeLinkSubstate;
    private int _templeLinkCounter;
    private ushort _horseFrontYFixed;
    private ushort _horseFrontXFixed;
    private ushort _horseBirdXFixed;
    private ushort _castleActorXFixed;
    private ushort _cloudOffsetYFixed;
    private bool _cloudsCreated;

    internal FrontendIntroStage Stage { get; private set; }
    internal int State { get; private set; }
    internal int Counter { get; private set; }
    internal byte FrameCounter { get; private set; }
    internal bool InputsEnabled { get; private set; }
    internal bool IsActive { get; private set; } = true;
    internal int HorseScrollY { get; private set; }
    internal int HorseGroundScrollX { get; private set; }
    internal int HorseCloudScrollX { get; private set; }
    internal int HorseMountainScrollX { get; private set; }
    internal int HorseFaceScrollX { get; private set; }
    internal int HorseFaceTopBarLastY { get; private set; }
    internal int HorseFaceBottomBarY { get; private set; }
    internal int HorseFaceSparkleClock { get; private set; }
    internal bool HorseFaceSparkleVisible { get; private set; }
    private (int TopLastY, int BottomY) _pendingHorseBars;
    internal int HorseTopBarRows { get; private set; }
    internal int HorseBottomBarY { get; private set; } = 144;
    internal int HorseSpritePalette { get; private set; }
    internal int HorseAnimationClock { get; private set; }
    internal int HorseFrontY => _horseFrontYFixed >> 8;
    internal int HorseFrontX => _horseFrontXFixed >> 8;
    internal int HorseBirdX => _horseBirdXFixed >> 8;
    internal int HorseBirdAnimationClock { get; private set; }
    internal int CastleScrollX { get; private set; }
    internal int CastleActorY { get; private set; }
    internal int CastleActorX => _castleActorXFixed >> 8;
    internal int CastleHorseAnimation { get; private set; }
    internal int CastleStaticAnimation { get; private set; }
    internal int CastleHorseAnimationFrame { get; private set; }
    internal int CastleHorseTerminalEventsRemaining =>
        _castleHorseTerminalEventsRemaining;
    internal bool CastleHorseAnimationStopped { get; private set; }
    internal int TempleCameraY { get; private set; }
    internal int TempleLinkY { get; private set; }
    internal int TempleLinkZ { get; private set; }
    internal bool TempleOrbVisible { get; private set; }
    internal int TempleOrbClock { get; private set; }
    internal int TempleLinkAnimation { get; private set; }
    internal int TempleLinkAnimationClock { get; private set; }
    internal bool TempleLinkBlinking { get; private set; }
    internal int TempleLinkBlinkFrame => TempleLinkAnimation == 5 &&
        Counter == 1 ? FrameCounter - 1 : FrameCounter;
    internal int TempleAnimationClock { get; private set; }
    internal int TempleBackgroundAnimationGroup { get; private set; }
    internal long TempleBackgroundAnimationTick { get; private set; }
    internal int TriforceMotionClock { get; private set; }
    internal int TempleWaveClock { get; private set; }
    internal int TriforceState { get; private set; }
    internal bool TempleLinkVisible { get; private set; }
    internal bool TempleWaveActive { get; private set; }
    internal bool FlashWhite { get; private set; }
    internal int TreeScrollY { get; private set; }
    internal int TreeMapPhase { get; private set; }
    internal int TreeAnimationClock { get; private set; }
    internal int TitleRevealPixels { get; private set; }
    internal bool TreeBranchesVisible { get; private set; }
    internal bool CloudsVisible { get; private set; }
    internal int CloudOffsetY => _cloudOffsetYFixed >> 8;
    internal IReadOnlyList<FrontendBirdState> Birds => _birds;
    internal int RandomCallsAtConstruction { get; }

    internal FrontendIntroController(
        FrontendIntroScreen screen,
        MainMenuScreen titleScreen,
        OracleRandom random,
        Action restartSound,
        Action<int> playSound,
        Action openFileSelect,
        bool startAtTitle = false)
    {
        _data = screen.Data;
        _screen = screen;
        _titleScreen = titleScreen;
        _random = random;
        _restartSound = restartSound;
        _playSound = playSound;
        _openFileSelect = openFileSelect;
        RandomCallsAtConstruction = random.Calls;
        _screen.Attach(this);
        if (startAtTitle)
        {
            InputsEnabled = true;
            EnterTitle();
        }
        else
        {
            Stage = FrontendIntroStage.Boot;
            ShowIntro();
            SetWhiteFade(1.0f);
        }
    }

    internal void Update(double delta)
    {
        if (!IsActive)
            return;
        // ApplicationFixedUpdateScheduler owns accumulation. This controller
        // deliberately consumes one discrete original update per call.
        _ = delta;
        AdvanceOneOriginalUpdate(Input.IsActionJustPressed("inventory"));
    }

    internal void AdvanceOneOriginalUpdate(bool startPressed = false)
    {
        if (!IsActive)
            return;

        // The palette thread calculates fade colors in WRAM. The next
        // VBlank uploads them to the LCD before the game logic updates.
        if (_screen.DisplayedWhiteFadeOffset != _screen.WhiteFadeOffset)
        {
            _screen.PublishWhiteFade();
            _titleScreen.SetWhiteFade(_screen.DisplayedWhiteFadeOffset / 32.0f);
        }
        // The title sprites generated by the previous update reach OAM on VBlank.
        if (_pendingTitleBlink is { } blink)
        {
            _titleScreen.SetTitleBlink(blink);
            _pendingTitleBlink = null;
        }

        FrameCounter = unchecked((byte)(FrameCounter + 1));
        if (startPressed && InputsEnabled && Stage != FrontendIntroStage.Title)
        {
            EnterTitle();
            RunTitle(startPressed: false);
            QueueRedraw();
            return;
        }

        switch (Stage)
        {
            case FrontendIntroStage.Boot:
                // bank3Cutscenes.s:intro_japaneseOnlyScreen has no US ret:
                // after incrementing wIntroStage it falls into intro_capcomScreen.
                Stage = FrontendIntroStage.Capcom;
                State = 0;
                RunCapcom();
                break;
            case FrontendIntroStage.Capcom:
                RunCapcom();
                break;
            case FrontendIntroStage.Horse:
                RunHorse();
                break;
            case FrontendIntroStage.Temple:
                RunTemple();
                break;
            case FrontendIntroStage.PreTitle:
                RunPreTitle();
                break;
            case FrontendIntroStage.Title:
                RunTitle(startPressed);
                break;
            case FrontendIntroStage.Restart:
                RunRestart();
                break;
            default:
                throw new InvalidOperationException(
                    $"Unsupported frontend stage {Stage}.");
        }
        QueueRedraw();
    }

    private void RunCapcom()
    {
        switch (State)
        {
            case 0:
                _restartSound();
                ShowIntro();
                _screen.Scene = FrontendIntroScene.Capcom;
                Counter = _data.Timing("capcom-hold");
                BeginFade(toWhite: false, latchOnVBlank: true);
                State = 1;
                break;
            case 1:
                AdvanceFade();
                if (--Counter != 0)
                    break;
                BeginFade(toWhite: true, latchOnVBlank: true);
                State = 2;
                break;
            case 2:
                if (!AdvanceFade())
                    break;
                InputsEnabled = true;
                Stage = FrontendIntroStage.Horse;
                State = 0;
                break;
            default:
                throw InvalidState();
        }
    }

    private void RunHorse()
    {
        if (_screen.IsSeasons && State < 7)
        {
            RunSeasonsHorse();
            return;
        }
        HorseAnimationClock++;
        if (HorseFaceSparkleVisible)
            HorseFaceSparkleClock++;
        switch (State)
        {
            case 0:
                _screen.Scene = FrontendIntroScene.HorseFar;
                // the original clears wOamEnd..$d000, including $cbb7.
                FrameCounter = 0;
                HorseAnimationClock = 0;
                Counter = _data.Timing("horse-sunset");
                BeginHorseLetterbox();
                HorseScrollY = 0;
                HorseGroundScrollX = 0;
                HorseCloudScrollX = 0;
                HorseMountainScrollX = 0;
                HorseSpritePalette = 0;
                _horseBirdXFixed = 0xc800;
                HorseBirdAnimationClock = 0;
                _playSound(SoundId.MusIntro1);
                BeginHorseFade();
                State = 1;
                break;
            case 1:
                AdvanceHorseLetterbox();
                AdvanceFade();
                if (--Counter != 0)
                    break;
                _fadeDuration = 0;
                SetWhiteFade(0.0f);
                AdvanceInitialHorseObjects();
                _groundStepCounter = _data.Timing("horse-ground-step");
                State = 2;
                break;
            case 2:
                AdvanceHorseGround();
                _groundStepCounter--;
                if (_groundStepCounter != 0)
                    break;
                _groundStepCounter = _data.Timing("horse-ground-step");
                HorseScrollY++;
                if (HorseScrollY != _data.Timing("horse-ground-target"))
                    break;
                Counter = _data.Timing("horse-pause");
                State = 3;
                break;
            case 3:
                AdvanceHorseGround();
                if (--Counter != 0)
                    break;
                _screen.Scene = FrontendIntroScene.HorseFront;
                HorseAnimationClock = 0;
                Counter = _data.Timing("horse-front");
                _spritePaletteCounter = 60;
                _groundStepCounter = 0x0d;
                _horseFrontYFixed = 0x4c00;
                _horseFrontXFixed = 0x6c00;
                State = 4;
                break;
            case 4:
                AdvanceHorseFront();
                if (--Counter != 0)
                    break;
                _screen.Scene = FrontendIntroScene.HorseFace;
                HorseAnimationClock = 0;
                HorseFaceScrollX = 0;
                FrontendSequenceValue initialFaceBars =
                    _data.Sequence("horse-face-bars")[0];
                HorseFaceTopBarLastY = initialFaceBars.A;
                HorseFaceBottomBarY = initialFaceBars.B;
                HorseFaceSparkleClock = 0;
                HorseFaceSparkleVisible = false;
                ClearHorseLetterbox();
                State = 5;
                break;
            case 5:
                AdvanceHorseFacePan();
                if (HorseFaceScrollX !=
                    _data.Sequence("horse-face-motion")[1].A)
                    break;
                Counter = _data.Timing("horse-face-linger");
                HorseFaceSparkleClock = 0;
                HorseFaceSparkleVisible = true;
                State = 6;
                break;
            case 6:
                if (--Counter != 0)
                    break;
                _screen.Scene = FrontendIntroScene.HorseCloseup;
                HorseScrollY = _data.Timing("horse-closeup-scroll");
                HorseFaceSparkleVisible = false;
                State = 7;
                break;
            case 7:
                HorseScrollY--;
                if (HorseScrollY != 0)
                    break;
                Counter = _data.Timing("horse-closeup-linger");
                State = 8;
                break;
            case 8:
                if (--Counter != 0)
                    break;
                _screen.Scene = FrontendIntroScene.Castle;
                HorseAnimationClock = 0;
                CastleScrollX = 0x20;
                _castleScrollCounter = _data.Timing("castle-scroll");
                Counter = _data.Timing("castle-hold");
                InitializeCastleActors();
                State = 9;
                break;
            case 9:
                if (_castleScrollCounter > 0)
                {
                    _castleScrollCounter--;
                    if (_castleScrollCounter % 5 == 0 && CastleScrollX > 0)
                        CastleScrollX--;
                }
                AdvanceCastleActors();
                if (--Counter != 0)
                    break;
                BeginFade(toWhite: true);
                State = 10;
                break;
            case 10:
                if (!AdvanceFade())
                    break;
                Stage = FrontendIntroStage.Temple;
                State = 0;
                break;
            default:
                throw InvalidState();
        }
    }

    private void BeginHorseLetterbox()
    {
        ClearHorseLetterbox();
        var initial = _data.Sequence("horse-opening-bars")[0];
        _pendingHorseBars = (initial.A, initial.B);
    }

    private void AdvanceHorseLetterbox()
    {
        // The LCD uses the previously published scanline/window values while intro
        // logic moves the shadow registers two lines inward for the next update.
        HorseTopBarRows = _pendingHorseBars.TopLastY + 1;
        HorseBottomBarY = _pendingHorseBars.BottomY;
        var limit = _data.Sequence("horse-opening-bars")[1];
        _pendingHorseBars = (
            Math.Min(limit.A, _pendingHorseBars.TopLastY + 2),
            Math.Max(limit.B, _pendingHorseBars.BottomY - 2));
    }

    private void ClearHorseLetterbox()
    {
        HorseTopBarRows = 0;
        HorseBottomBarY = 144;
    }

    private void RunSeasonsHorse()
    {
        switch (State)
        {
            case 0:
                _screen.Scene = FrontendIntroScene.HorseRiding;
                FrameCounter = 0;
                HorseAnimationClock = 0;
                Rider = new SeasonsIntroRider();
                BeginHorseLetterbox();
                _bobCounter = 0x22;
                _bobHigh = true;
                Counter = _data.Timing("horse-riding");
                _playSound(SoundId.MusIntro1);
                BeginHorseFade();
                State = 1;
                return;
            case 1:
                Rider!.Update();
                AdvanceHorseLetterbox();
                AdvanceFade();
                if (--Counter != 0) return;
                _screen.Scene = FrontendIntroScene.HorseBobbing;
                ClearHorseLetterbox();
                HorseScrollY = 0xf0;
                RidingScrollX = 0;
                SetWhiteFade(0);
                Counter = _data.Timing("horse-bobbing");
                State = 2;
                return;
            case 2:
                if (--Counter == 0)
                {
                    _screen.Scene = FrontendIntroScene.HorseCloseup;
                    HorseScrollY = _data.Timing("horse-closeup-scroll");
                    Rider = null;
                    State = 7;
                    return;
                }
                if (--_bobCounter == 0)
                {
                    _bobHigh = !_bobHigh;
                    _bobCounter = _bobHigh ? 0x22 : 5;
                }
                HorseScrollY = _bobHigh ? 0xf5 : 0xf0;
                RidingScrollX = _bobHigh ? 6 : 0;
                return;
            default:
                throw InvalidState();
        }
    }

    private void InitializeCastleActors()
    {
        FrontendSequenceValue position =
            _data.Sequence("castle-actor-position")[0];
        FrontendSequenceValue[] animations =
            _data.Sequence("castle-animation");
        CastleActorY = position.A;
        _castleActorXFixed = (ushort)(position.B << 8);
        CastleHorseAnimation = animations[0].A;
        CastleStaticAnimation = animations[1].A;
        _castleHorseTerminalEventsRemaining = animations[0].B;
        CastleHorseAnimationFrame = 0;
        CastleHorseAnimationStopped = false;
        FrontendAnimation animation = _data.Animation(
            $"horse-{CastleHorseAnimation}");
        _castleHorseFrameCounter = animation.Frames[0].Duration;
    }

    private void AdvanceCastleActors()
    {
        if (!CastleHorseAnimationStopped)
        {
            FrontendAnimation animation = _data.Animation(
                $"horse-{CastleHorseAnimation}");
            _castleHorseFrameCounter--;
            if (_castleHorseFrameCounter == 0)
            {
                CastleHorseAnimationFrame++;
                if (CastleHorseAnimationFrame >= animation.Frames.Length)
                    CastleHorseAnimationFrame = animation.LoopStart;
                FrontendAnimationFrame frame =
                    animation.Frames[CastleHorseAnimationFrame];
                _castleHorseFrameCounter = frame.Duration;
                if (frame.Parameter != 0)
                {
                    _castleHorseTerminalEventsRemaining--;
                    if (_castleHorseTerminalEventsRemaining == 0)
                    {
                        // @runSubid1 calls interactionSetAnimation $04 and then
                        // stops calling interactionAnimate once substate is set.
                        CastleHorseAnimationFrame = 0;
                        _castleHorseFrameCounter = animation.Frames[0].Duration;
                        CastleHorseAnimationStopped = true;
                    }
                }
            }
        }

        // state 9 decrements wIntro.cbb6 before interactions run. On the
        // update where it reaches zero, both subids stop applying SPEED_20.
        if (_castleScrollCounter == 0)
            return;
        FrontendSequenceValue motion =
            _data.Sequence("castle-actor-motion")[0];
        OracleObjectVelocity velocity =
            OracleObjectSpeedTable.Shared.Get(motion.A, motion.B);
        _castleActorXFixed = unchecked(
            (ushort)(_castleActorXFixed + velocity.XFixed));
    }

    private void AdvanceHorseGround()
    {
        if ((FrameCounter & 1) == 0)
            HorseGroundScrollX = unchecked((byte)(HorseGroundScrollX - 1));
        AdvanceInitialHorseObjects();
    }

    private void AdvanceHorseFacePan()
    {
        FrontendSequenceValue targetBars =
            _data.Sequence("horse-face-bars")[1];
        FrontendSequenceValue motion =
            _data.Sequence("horse-face-motion")[0];
        int scrollTarget = _data.Sequence("horse-face-motion")[1].A;

        // introCinematic_moveBlackBarsOut updates LYC and WINY before state
        // 5 advances only wGfxRegs2.SCX. LYC is the last cleared-map line;
        // WINY is the first line covered by the cleared priority window.
        HorseFaceTopBarLastY = Math.Max(
            targetBars.A,
            HorseFaceTopBarLastY - motion.A);
        HorseFaceBottomBarY = Math.Min(
            targetBars.B,
            HorseFaceBottomBarY + motion.A);
        HorseFaceScrollX = Math.Min(
            scrollTarget,
            HorseFaceScrollX + motion.B);
    }

    private void AdvanceInitialHorseObjects()
    {
        // subid $06 moves only after the slow palette thread is cleared.
        if (_fadeDuration != 0)
            return;
        HorseBirdAnimationClock++;
        OracleObjectVelocity velocity = OracleObjectSpeedTable.Shared.Get(0x0f, 0x1a);
        _horseBirdXFixed = unchecked((ushort)(_horseBirdXFixed + velocity.XFixed));
    }

    private void AdvanceHorseFront()
    {
        if ((FrameCounter & 0x1f) == 0)
            HorseCloudScrollX = unchecked((byte)(HorseCloudScrollX - 1));
        if (--_groundStepCounter == 0)
        {
            _groundStepCounter = 0x0d;
            HorseMountainScrollX = unchecked((byte)(HorseMountainScrollX - 1));
        }
        if (--_spritePaletteCounter == 0)
        {
            _spritePaletteCounter = 60;
            HorseSpritePalette = Math.Min(3, HorseSpritePalette + 1);
        }
        if ((FrameCounter & 3) == 0)
        {
            OracleObjectVelocity velocity = OracleObjectSpeedTable.Shared.Get(0x0a, 0x19);
            _horseFrontYFixed = unchecked((ushort)(_horseFrontYFixed + velocity.YFixed));
            _horseFrontXFixed = unchecked((ushort)(_horseFrontXFixed + velocity.XFixed));
        }
    }

    private void RunTemple()
    {
        TempleAnimationClock++;
        switch (State)
        {
            case 0:
                _screen.Scene = FrontendIntroScene.Temple;
                TempleAnimationClock = 0;
                FrontendSequenceValue backgroundAnimation =
                    _data.Sequence("temple-background-animation")[0];
                TempleBackgroundAnimationGroup = backgroundAnimation.A;
                TempleBackgroundAnimationTick = 0;
                TriforceMotionClock = 0;
                TempleWaveClock = 0;
                TempleCameraY = 0x70;
                TempleLinkY = 0xd0;
                TempleLinkZ = 0;
                TempleOrbVisible = false;
                TempleOrbClock = 0;
                _templeLinkSubstate = _triforceSubstate = 0;
                TempleLinkVisible = true;
                TempleLinkAnimation = 0;
                TempleLinkAnimationClock = 0;
                TempleLinkBlinking = false;
                TempleWaveActive = false;
                TriforceState = 0;
                _templeInput = _data.Sequence("temple-input");
                _templeInputIndex = 0;
                _templeInputRemaining = 0;
                _templeInputDone = false;
                // the initialization update already runs updateSpecialObjects
                // under the active fade. The imported block includes it.
                Counter = _data.Timing("temple-fade-input-block") - 1;
                BeginFade(toWhite: false);
                State = 1;
                break;
            case 1:
                AdvanceFade();
                if (Counter > 0)
                {
                    Counter--;
                    break;
                }
                if (_templeInputDone)
                {
                    UpdateTempleCamera();
                    State = 2;
                    break;
                }
                UpdateTempleCamera();
                AdvanceTempleInput();
                break;
            case 2:
                if (TriforceState != 3)
                    break;
                BeginFade(toWhite: true);
                State = 3;
                break;
            case 3:
                if (!AdvanceFade())
                    break;
                TempleWaveActive = true;
                BeginFade(toWhite: false);
                State = 4;
                break;
            case 4:
                if (!AdvanceFade())
                    break;
                Counter = _data.Timing("temple-wave-hold");
                State = 5;
                break;
            case 5:
                if (--Counter != 0)
                    break;
                _flashCounter = 1;
                FlashWhite = true;
                TempleWaveClock++; // state 5 falls through to state 6's wave update.
                State = 6;
                break;
            case 6:
                AdvanceTempleFlash();
                break;
            case 7:
                TempleLinkBlinking = true;
                if (--Counter != 0)
                {
                    if (Counter == 1) TempleOrbVisible = false;
                    break;
                }
                TempleLinkVisible = false;
                TempleOrbVisible = false;
                TempleLinkBlinking = false;
                Counter = _data.Timing("temple-wait");
                State = 8;
                break;
            case 8:
                if (--Counter != 0)
                    break;
                Counter = _data.Timing("temple-wait");
                State = 9;
                break;
            case 9:
                if (--Counter != 0)
                    break;
                _playSound(SoundId.SndFadeOut);
                BeginFade(toWhite: true);
                State = 10;
                break;
            case 10:
                if (!AdvanceFade())
                    break;
                Stage = FrontendIntroStage.PreTitle;
                State = 0;
                break;
            default:
                throw InvalidState();
        }
        // intro_cinematic dispatches the cutscene, then Link, then interactions.
        // Their counters run while simulated input and palette fades continue.
        AdvanceTempleLink();
        AdvanceTriforceSequence();
        if (TriforceState != 0)
            TriforceMotionClock++;
        if (TempleWaveActive)
            TempleWaveClock++;
        // intro_cinematic calls updateAnimations after the stage handler.
        // State 0 has already performed the direct loadAnimationData call, so
        // its trailing animation update is the first one counted here.
        TempleBackgroundAnimationTick++;
    }

    private void AdvanceTempleInput()
    {
        if (_templeInputRemaining == 0)
        {
            if (_templeInputIndex >= _templeInput.Length)
            {
                _templeInputDone = true;
                return;
            }
            _templeInputRemaining = _templeInput[_templeInputIndex].A;
        }

        bool up = _templeInput[_templeInputIndex].B != 0;
        if (up && _templeLinkSubstate == 0)
        {
            TempleLinkY = unchecked((byte)(TempleLinkY - 1));
            if (TempleLinkY < 0x40 && TriforceState == 0)
            {
                TriforceState = 1;
                _templeLinkSubstate = 1;
                _playSound(SoundId.SndDropEssence);
            }
            else TempleLinkAnimationClock++;
        }
        else if (_templeLinkSubstate == 0)
        {
            // linkCutscene0 resets animation $00 whenever wLinkAngle retains
            // its stopped value with bit 7 set.
            TempleLinkAnimationClock = 0;
        }
        _templeInputRemaining--;
        if (_templeInputRemaining == 0)
        {
            _templeInputIndex++;
            // getSimulatedInput reads the terminator on the next update;
            // the earlier cinematic handler observes that signal afterwards.
        }
    }

    private void UpdateTempleCamera()
    {
        int screenY = unchecked((byte)(TempleLinkY - TempleCameraY - 0x40));
        int next = unchecked((byte)(TempleCameraY + screenY));
        if (next < 0x70)
            TempleCameraY = next;
    }

    private void AdvanceTriforceSequence()
    {
        if (TriforceState != 1) return;
        // center-piece substates in introSpriteTriforceSubid. The first two
        // transitions fall through and decrement the new counter immediately.
        if (_triforceSubstate == 0)
        {
            _triforceCounter = TriforceTiming(0);
            _triforceSubstate = 1;
        }
        if (--_triforceCounter != 0) return;
        switch (_triforceSubstate)
        {
            case 1:
                _triforceSubstate = 2;
                _triforceCounter = TriforceTiming(1) - 1;
                break;
            case 2:
                _triforceSubstate = 3;
                _triforceCounter = TriforceTiming(2);
                break;
            case 3:
                _triforceSubstate = 4;
                _triforceCounter = TriforceTiming(3);
                _playSound(SoundId.SndEnergyThing);
                break;
            case 4:
                _triforceSubstate = 5;
                TriforceState = 2;
                _playSound(SoundId.SndAquamentusHover);
                break;
        }
    }

    private int TriforceTiming(int index) => _data.Sequence("triforce-timing")[index].A;

    private void AdvanceTempleLink()
    {
        if (!TempleLinkVisible) return;
        if (TempleLinkAnimation == 5)
        {
            // the terminal parameter is observed one update after animation
            // reaches it; preserve that update's last OAM visibility.
            if (TempleLinkAnimationClock < _data.Timing("temple-link-fall") - 2)
                TempleLinkAnimationClock++;
            if (TempleOrbVisible) TempleOrbClock++;
            return;
        }
        switch (_templeLinkSubstate)
        {
            case 1:
                if (TriforceState != 2) return;
                _templeLinkSubstate = 2;
                _templeLinkCounter = TriforceTiming(4);
                TempleLinkAnimation = 4;
                TempleLinkAnimationClock = 0;
                return;
            case 2:
                if (--_templeLinkCounter != 0) { TempleLinkAnimationClock++; return; }
                _templeLinkSubstate = 3;
                _templeLinkCounter = TriforceTiming(5);
                return;
            case 3:
                if (--_templeLinkCounter == 0)
                {
                    _templeLinkSubstate = 4;
                    _templeLinkCounter = TriforceTiming(7);
                }
                OscillateTempleLink(0);
                return;
            case 4:
                if (--_templeLinkCounter == 0)
                {
                    TriforceState = 3;
                    _templeLinkSubstate = 5;
                }
                OscillateTempleLink(1);
                return;
            case 5:
                OscillateTempleLink(1);
                return;
        }
    }

    private void OscillateTempleLink(int table)
    {
        if ((FrameCounter & 7) == 0)
            TempleLinkZ = (TempleLinkZ +
                _data.Sequence($"temple-link-z-{table}")[(FrameCounter & 0x38) >> 3].A) & 0xff;
        TempleLinkAnimationClock++;
    }

    private void AdvanceTempleFlash()
    {
        // screenFlashingData@data0: $02,$04,$06,$0c,$0e,$ff.
        _flashCounter++;
        FlashWhite = _flashCounter switch
        {
            <= 2 => true,
            <= 4 => false,
            <= 6 => true,
            <= 12 => false,
            <= 14 => true,
            _ => false
        };
        if (_flashCounter < _data.Timing("temple-flash"))
            return;
        FlashWhite = false;
        _playSound(SoundId.SndFairyCutscene);
        Counter = _data.Timing("temple-link-fall");
        TempleLinkAnimation = 5;
        TempleLinkAnimationClock = -1; // the trailing object dispatch installs frame 0.
        TempleOrbClock = -1;
        TempleOrbVisible = true;
        TempleLinkBlinking = false;
        State = 7;
    }

    private void RunPreTitle()
    {
        TreeAnimationClock++;
        switch (State)
        {
            case 0:
                _screen.Scene = FrontendIntroScene.Tree;
                TreeScrollY = 0x70;
                TreeMapPhase = 0;
                TitleRevealPixels = 0;
                TreeBranchesVisible = true;
                CloudsVisible = false;
                _cloudsCreated = false;
                _cloudOffsetYFixed = 0;
                InitializeBirds();
                _treeScrollCounter = _data.Timing("tree-scroll-step");
                BeginFade(toWhite: false);
                _playSound(SoundId.MusIntro2);
                State = 1;
                break;
            case 1:
                AdvanceFade();
                _treeScrollCounter--;
                if (_treeScrollCounter == 0)
                {
                    _treeScrollCounter = _data.Timing("tree-scroll-step");
                    TreeScrollY = unchecked((byte)(TreeScrollY - 1));
                    if (TreeScrollY == 0)
                        TreeBranchesVisible = false;
                    else if (TreeScrollY == 0xb0)
                        TreeMapPhase = 2;
                    else if (TreeScrollY == 0x10)
                    {
                        TreeMapPhase = 1;
                        _cloudsCreated = true;
                    }
                }
                UpdateBirds();
                UpdateClouds();
                if (TreeScrollY != 0x88)
                    break;
                _titleRevealIndex = 0;
                TitleRevealPixels = _data.Sequence("title-size")[0].A * 2;
                _titleSoundCounter = _data.Timing("title-sound-wait");
                State = 2;
                break;
            case 2:
                UpdateBirds();
                if (_titleSoundCounter > 0 && --_titleSoundCounter == 0)
                    _playSound(SoundId.SndSwordObtained);
                if ((FrameCounter & 1) != 0)
                    break;
                if (_titleRevealIndex < 7)
                {
                    _titleRevealIndex++;
                    TitleRevealPixels =
                        _data.Sequence("title-size")[_titleRevealIndex].A * 2;
                    break;
                }
                if (_titleSoundCounter != 0)
                    break;
                _flashCounter = 0;
                State = 3;
                break;
            case 3:
                UpdateBirds();
                _flashCounter++;
                FlashWhite = _flashCounter is 1 or 2 or 5 or 6 or 9 or 10;
                // flashScreen_body advances past the final $0c threshold
                // before reading its $ff terminator on update $0d.
                if (_flashCounter < 13)
                    break;
                FlashWhite = false;
                EnterTitle();
                RunTitle(startPressed: false);
                break;
            default:
                throw InvalidState();
        }
    }

    private void InitializeBirds()
    {
        _birds.Clear();
        FrontendSequenceValue[] positions = _data.Sequence("bird-position");
        // the spawn loop decrements B before assigning the subid, so the
        // interaction slots—and therefore updates and RNG calls—are 7..0.
        for (int subid = positions.Length - 1; subid >= 0; subid--)
        {
            FrontendSequenceValue record = positions[subid];
            int x = record.B & 0xff;
            int delay = record.B >> 8;
            _birds.Add(new FrontendBirdState(
                subid,
                record.A,
                x,
                delay,
                subid < 4 ? 0x1a : 0x06));
        }
    }

    private void UpdateBirds()
    {
        OracleObjectVelocity left = OracleObjectSpeedTable.Shared.Get(0x32, 0x1a);
        OracleObjectVelocity right = OracleObjectSpeedTable.Shared.Get(0x32, 0x06);
        foreach (FrontendBirdState bird in _birds)
        {
            bird.RawY = unchecked((byte)((bird.YFixed >> 8) - TreeScrollY));
            switch (bird.Substate)
            {
                case 0:
                    if (TreeScrollY == 0x10)
                        bird.Substate = 1;
                    break;
                case 1:
                    bird.Counter1 = unchecked((byte)(bird.Counter1 - 1));
                    if (bird.Counter1 == 0)
                    {
                        bird.Substate = 2;
                        bird.Visible = true;
                    }
                    break;
                case 2:
                    bird.AnimationClock++;
                    if (bird.Counter2 > 0)
                        bird.Counter2--;
                    OracleObjectVelocity velocity = bird.Angle == 0x1a ? left : right;
                    bird.YFixed = unchecked(
                        (ushort)(bird.YFixed + velocity.YFixed));
                    bird.XFixed = unchecked((ushort)(bird.XFixed + velocity.XFixed));
                    if ((bird.XFixed >> 8) < 0xb0)
                        break;
                    if (bird.Counter2 == 0)
                    {
                        bird.Deleted = true;
                        bird.Visible = false;
                        break;
                    }
                    bird.Substate = 1;
                    bird.ResetPosition();
                    bird.Counter1 = (byte)(_random.Next().Value & 0x0f);
                    bird.Visible = false;
                    break;
                default:
                    throw new InvalidOperationException(
                        $"Unsupported intro bird substate {bird.Substate}.");
            }
        }
    }

    private void UpdateClouds()
    {
        if (!_cloudsCreated)
            return;
        if (!CloudsVisible)
        {
            if (TreeScrollY == 0xe0)
                CloudsVisible = true;
            return;
        }
        if (TreeScrollY == 0x88)
            return;
        OracleObjectVelocity velocity =
            OracleObjectSpeedTable.Shared.Get(0x05, ObjectAngle.Down);
        _cloudOffsetYFixed = unchecked(
            (ushort)(_cloudOffsetYFixed + velocity.YFixed));
    }

    private void RunTitle(bool startPressed)
    {
        // intro_titlescreen calls getRandomNumber_noPreserveVars before every
        // state dispatch, including initialization and both fade states.
        _random.Next();
        switch (State)
        {
            case 0:
                _restartSound();
                ShowTitle();
                Counter = _data.Timing("title-idle");
                _titleScreen.SetTitleBlink((Counter & 0x20) == 0);
                _playSound(SoundId.MusTitlescreen);
                State = 1;
                break;
            case 1:
                if (startPressed)
                {
                    _playSound(SoundId.SndSelectItem);
                    _playSound(SoundId.SndCtrlFastFadeOut);
                    BeginFade(toWhite: true, latchOnVBlank: true);
                    State = 3;
                    break;
                }
                Counter--;
                _pendingTitleBlink = (Counter & 0x20) == 0;
                if (Counter != 0)
                    break;
                _playSound(SoundId.SndCtrlFastFadeOut);
                BeginFade(toWhite: true, latchOnVBlank: true);
                State = 2;
                break;
            case 2:
                if (!AdvanceFade())
                    break;
                Stage = FrontendIntroStage.Restart;
                State = 0;
                _restartStep = 0;
                break;
            case 3:
                if (!AdvanceFade())
                    break;
                IsActive = false;
                _openFileSelect();
                break;
            default:
                throw InvalidState();
        }
    }

    private void EnterTitle()
    {
        Stage = FrontendIntroStage.Title;
        State = 0;
        FlashWhite = false;
        _pendingTitleBlink = null;
        SetWhiteFade(0.0f);
        ShowTitle();
    }

    private void RunRestart()
    {
        // intro_titlescreen_state2 -> stage $04, intro_restart -> stage $00,
        // then the clean-US Japanese stage advances to Capcom on the following
        // update. Keep those dispatch boundaries observable.
        if (_restartStep++ == 0)
        {
            Stage = FrontendIntroStage.Boot;
            State = 0;
            ShowIntro();
            SetWhiteFade(1.0f);
        }
    }

    private void BeginHorseFade() =>
        BeginFade(toWhite: false, _data.Timing("horse-fade-divisor"), latchOnVBlank: true);

    private void BeginFade(bool toWhite, int divisor = 1, bool latchOnVBlank = false)
    {
        _fadeToWhite = toWhite;
        _latchFadeOnVBlank = latchOnVBlank;
        _fadeUpdate = 0;
        _fadeDivisor = divisor;
        // delay counter starts at 1, then refills with the divisor. Fade-out
        // stops at offset $20; fade-in stops on underflow after offset $00.
        _fadeDuration = (_data.Timing("palette-fade") - (toWhite ? 1 : 0)) * divisor + 1;
        // the palette thread runs later in this same main-loop update.
        SetWhiteFade(toWhite ? 1.0f / 32.0f : 31.0f / 32.0f, publish: !latchOnVBlank);
    }

    private bool AdvanceFade()
    {
        if (_fadeDuration == 0)
            return true;
        _fadeUpdate = Math.Min(_fadeDuration, _fadeUpdate + 1);
        int step = _fadeUpdate / _fadeDivisor + 1;
        SetWhiteFade((_fadeToWhite ? step : Math.Max(0, 32 - step)) / 32.0f,
            publish: !_latchFadeOnVBlank);
        if (_fadeUpdate != _fadeDuration)
            return false;
        _fadeDuration = 0;
        return true;
    }

    private void SetWhiteFade(float progress, bool publish = true)
    {
        _screen.SetWhiteFade(progress, publish);
        if (publish)
            _titleScreen.SetWhiteFade(progress);
    }

    private void ShowIntro()
    {
        _screen.Visible = true;
        _titleScreen.Visible = false;
    }

    private void ShowTitle()
    {
        _screen.Visible = false;
        _titleScreen.Visible = true;
        _titleScreen.ShowTitle();
    }

    private void QueueRedraw()
    {
        if (_screen.Visible)
            _screen.RedrawFrame();
    }

    private InvalidOperationException InvalidState() =>
        new($"Unsupported frontend {Stage} state {State}.");
}

internal enum FrontendIntroStage
{
    Boot,
    Capcom,
    Horse,
    Temple,
    PreTitle,
    Title,
    Restart
}

internal enum FrontendIntroScene
{
    Capcom,
    HorseRiding,
    HorseBobbing,
    HorseFar,
    HorseFront,
    HorseFace,
    HorseCloseup,
    Castle,
    Temple,
    Tree
}

internal sealed class FrontendBirdState
{
    private readonly int _initialX;
    private readonly int _initialDelay;

    internal int Subid { get; }
    internal int BaseY { get; }
    internal int Angle { get; }
    internal ushort XFixed { get; set; }
    internal ushort YFixed { get; set; }
    internal int RawY { get; set; }
    internal byte Counter1 { get; set; }
    internal byte Counter2 { get; set; } = 45;
    internal int Substate { get; set; }
    internal int AnimationClock { get; set; }
    internal bool Visible { get; set; }
    internal bool Deleted { get; set; }

    internal FrontendBirdState(
        int subid,
        int y,
        int x,
        int appearanceDelay,
        int angle)
    {
        Subid = subid;
        BaseY = y;
        _initialX = x;
        _initialDelay = appearanceDelay;
        Angle = angle;
        ResetPosition();
    }

    internal void ResetPosition()
    {
        XFixed = (ushort)((_initialX << 8) | (XFixed & 0xff));
        YFixed = (ushort)((BaseY << 8) | (YFixed & 0xff));
        Counter1 = (byte)_initialDelay;
    }
}


namespace Oracles;

/// <summary>
/// Runs hardhat worker $58:$02 and stage 0 of the Black Tower explanation in
/// room $1:$86. Room bits $40/$80 select the return and completed phases.
/// </summary>
internal sealed class BlackTowerEntranceEvent :
    RoomCutsceneCommandHost, IRoomEntryEvent, ICutsceneCommandHost, IRoomEventDialogueContext,
    IUpdatesDuringDialogueRoomEvent
{
    public DialogueScreenContext? DialogueScreen => _screen is null ? null :
        _context.DialogueScreens.ClearedLink(0x09, _record.ScreenOffsetY);

    private readonly RoomEventContext _context;
    private readonly BlackTowerEntranceEventDatabase _database = new();
    private readonly BlackTowerEntranceEventDatabaseEventRecord _record;
    private readonly CutsceneCommandRunner _runner;
    private readonly NativePaletteTransitionOwner _palette;
    private NpcCharacter? _guard;
    private BlackTowerExplanationScreen? _screen;
    private BlackTowerEntranceEventStage _stage;
    private Vector2 _guardPrecisePosition;
    private int _storedPackedPosition;
    private int _storedDirection;
    private int _phaseCounter;
    private int _flashCounter;
    private int _simulatedDirectFrames;
    private int _simulatedTailPhase;
    private int _simulatedTailFrames;
    private bool _explanationPending, _aftermathInitialPending;
    private int? _aftermathInitialVisitFrame;

    public BlackTowerEntranceEvent(RoomEventContext context)
    {
        _context = context;
        _record = _database.Record;
        _runner = new CutsceneCommandRunner(this);
        _palette = new(context.Transitions);
    }

    public bool HasState => _stage != BlackTowerEntranceEventStage.Inactive;
    public bool BlocksGameplay => HasState;
    // Only the global explanation replaces cutscene01. The hardhat's
    // opening and return scripts are ordinary room interactions.
    public bool OwnsGameLogic => _explanationPending || _stage is
        BlackTowerEntranceEventStage.ExplanationFadeIn or BlackTowerEntranceEventStage.ExplanationIntroWait or
        BlackTowerEntranceEventStage.ExplanationDialogue or BlackTowerEntranceEventStage.ExplanationPostWait or
        BlackTowerEntranceEventStage.Returning;
    internal BlackTowerEntranceEventStage Stage => _stage;
    internal BlackTowerExplanationScreen? Screen => _screen;
    internal BlackTowerEntranceEventDatabase Database => _database;

    public bool Matches(int group, OracleRoomData room) =>
        group == _record.Group && room.Id == _record.Room &&
        (_context.Rooms.SaveData.ReadWramByte(AgesWramAddress.wEssencesObtained) & _record.EssenceMask) == 0;

    public void Start(OracleRoomData _)
    {
        Cancel();
        _guard = _context.RequireNpc(
            _record.Group, _record.Room, _record.GuardId, _record.GuardSubId,
            "INTERAC_HARDHAT_WORKER");
        var guardSlot = _context.Entities.EntityAdapters<InitialVisitEventOwnedNpcRoomEntity>()
            .Single(actor => ReferenceEquals(actor.Npc, _guard));
        guardSlot.InitialVisit = AdvanceInitialAftermathVisit;
        _guardPrecisePosition = _guard.Position;
        _guard.UpdateDrawPriority(_context.Player, withTerrainEffects: true); // hardhatWorker.s state 0 falls through interactionAnimateAsNpc

        OracleSaveData save = _context.Rooms.SaveData;
        if (save.HasRoomFlag(_record.Group, _record.Room, (byte)_record.CompleteFlag))
            return;
        if (save.HasRoomFlag(_record.Group, _record.Room, (byte)_record.AftermathFlag))
            StartAftermath();
    }

    internal bool TryInteractNpc(NpcCharacter npc)
    {
        if (_guard is null || !ReferenceEquals(npc, _guard) || HasState)
            return false;
        OracleSaveData save = _context.Rooms.SaveData;
        if (save.HasRoomFlag(_record.Group, _record.Room, (byte)_record.CompleteFlag))
            return false;
        if (save.HasRoomFlag(_record.Group, _record.Room, (byte)_record.AftermathFlag))
        {
            StartAftermath();
            return true;
        }

        _stage = BlackTowerEntranceEventStage.FirstScript;
        _runner.Start(_database.First);
        return true;
    }

    public void UpdateFrame()
    {
        switch (_stage)
        {
            case BlackTowerEntranceEventStage.FirstScript:
                if (_explanationPending)
                {
                    _explanationPending = false;
                    BeginExplanation();
                }
                else
                {
                    _runner.AdvanceFrame();
                }
                break;
            case BlackTowerEntranceEventStage.ExplanationFadeIn:
                UpdateExplanationEffects();
                // state1 sees the previous native palette-thread visit;
                // the intro countdown starts only once the thread is idle.
                if (!_context.Transitions.NativePaletteFadeActive)
                {
                    _stage = BlackTowerEntranceEventStage.ExplanationIntroWait;
                    AdvanceExplanationIntroWait();
                }
                break;
            case BlackTowerEntranceEventStage.ExplanationIntroWait:
                UpdateExplanationEffects();
                AdvanceExplanationIntroWait();
                break;
            case BlackTowerEntranceEventStage.ExplanationDialogue:
                UpdateExplanationEffects();
                if (!_context.DialogueOpen)
                {
                    _phaseCounter = _record.PostWait;
                    _stage = BlackTowerEntranceEventStage.ExplanationPostWait;
                }
                break;
            case BlackTowerEntranceEventStage.ExplanationPostWait:
                UpdateExplanationEffects();
                if (--_phaseCounter <= 0)
                    ReturnToRoom();
                break;
            case BlackTowerEntranceEventStage.Aftermath:
                AdvanceSimulatedInput();
                // The first actor visit can precede this tail during arrival.
                // Do not advance it twice in that same logical object pass.
                if (!_aftermathInitialPending && _aftermathInitialVisitFrame != _context.Entities.FrameCounter)
                    _runner.AdvanceFrame();
                _aftermathInitialVisitFrame = null;
                break;
        }
        _palette.Advance();
    }

    public void UpdateDuringDialogueFrame()
    {
        // The global cutscene handler's state2 runs the lightning and OAM
        // effects before checking wTextIsActive. Actor scripts still wait.
        if (_stage == BlackTowerEntranceEventStage.ExplanationDialogue)
            UpdateFrame();
    }

    private void AdvanceExplanationIntroWait()
    {
        if (--_phaseCounter > 0) return;
        // source $01 TEXTBOXFLAG_NOCOLORS and the imported text's $0c:$20
        // positioning directive, resolved by the common textbox interpreter.
        _context.ShowDialogue(_record.ExplanationText, textboxFlags: 1, sourceTextId: _record.ExplanationTextId);
        _stage = BlackTowerEntranceEventStage.ExplanationDialogue;
    }

    public void Cancel()
    {
        _runner.Clear();
        _palette.Cancel();
        bool ownedPresentation = _screen is not null;
        RemoveExplanationScreen();
        if (ownedPresentation && !_context.Transitions.IsTransitioning)
            SetWhiteFade(0.0f);
        _guard = null;
        _stage = BlackTowerEntranceEventStage.Inactive;
        _phaseCounter = 0;
        _flashCounter = 0;
        _simulatedDirectFrames = 0;
        _simulatedTailPhase = 0;
        _simulatedTailFrames = 0;
        _explanationPending = false;
        _aftermathInitialPending = false;
        _aftermathInitialVisitFrame = null;
        ReleaseInputControl();
    }

    private void StartAftermath()
    {
        _context.Player.BeginSimulatedInputControl(this);
        _stage = BlackTowerEntranceEventStage.Aftermath;
        _guardPrecisePosition = _guard!.Position;
        _runner.Start(_database.Aftermath);
        _aftermathInitialPending = true;
        // A direct re-entry to an already visited guard (rather than room
        // state-zero) still uses the normal event script dispatcher.
        var slot = _context.Entities.EntityAdapters<InitialVisitEventOwnedNpcRoomEntity>()
            .Single(actor => ReferenceEquals(actor.Npc, _guard));
        if (!slot.NativeInitializationPending) _aftermathInitialPending = false;
    }

    private void AdvanceInitialAftermathVisit()
    {
        if (!_aftermathInitialPending || _stage != BlackTowerEntranceEventStage.Aftermath) return;
        _aftermathInitialPending = false;
        _aftermathInitialVisitFrame = _context.Entities.FrameCounter;
        // hardhatWorker.s state zero falls through interactionRunScript.
        // Its imported disableinput must execute before checkpalettefadedone.
        _runner.AdvanceFrame();
    }

    private void BeginExplanation()
    {
        if (_screen is not null)
            throw new InvalidOperationException("Black Tower explanation is already active.");
        _context.Entities.ClearFullscreenCutsceneObjects(_context.Rooms, _context.Player);
        _screen = new BlackTowerExplanationScreen(_database);
        _context.InterfaceLayer.AddChild(_screen);
        EventResources.CaptureFullScreenFade(_context.Hud.ZIndex + 1);
        _context.Hud.Visible = false;
        _context.Sound.PlaySound(SoundId.MusDisaster);
        _phaseCounter = _record.IntroWait;
        _flashCounter = 0;
        SetWhiteFade(1.0f);
        _palette.WhiteFade(false);
        _stage = BlackTowerEntranceEventStage.ExplanationFadeIn;
    }

    private void UpdateExplanationEffects()
    {
        if (_flashCounter != 0)
        {
            bool white = _flashCounter is 1 or 2 or 5 or 6 or 9 or 10;
            _screen!.SetFlashWhite(white);
            _flashCounter++;
            if (_flashCounter > 13)
            {
                _flashCounter = 0;
                _screen.SetFlashWhite(false);
            }
            return;
        }
        if ((_context.Entities.RuntimeState.FrameCounter & 0x1f) != 0)
            return;
        if ((_context.Entities.NextRandomValue() & 0x07) != 0)
            return;
        // func_6f0b only arms wTmpcbb9; flashScreen begins next update.
        _flashCounter = 1;
        _context.Sound.PlaySound(SoundId.SndLightning);
    }

    private void ReturnToRoom()
    {
        // func_6733 requests the warp without changing the full-screen
        // register layout. loadingRoom restores the status strip at white.
        RemoveExplanationScreen(restoreHud: false);
        _context.Sound.PlaySound(SoundId.SndCtrlMediumFadeOut);
        Warp warp = new Warp(
            _record.Group,
            _record.Room,
            -1,
            0,
            _record.SourceTransition,
            _record.Group,
            _record.Room,
            _storedPackedPosition,
            0,
            _record.DestinationTransition);
        // showBlackTowerExteriorCutsceneHandler copies $cfd4 to wcc50;
        // warpTransitionC reads that live byte, not the warp parameter nibble.
        _context.Entities.RuntimeState.SetField("wcc50",(byte)_storedDirection);
        // func_6733 installs @warpDest1 with wWarpTransition2=$03. The
        // cutscene starts its white fade before rebuilding the guard in $86.
        _stage = BlackTowerEntranceEventStage.Returning;
        _context.Transitions.ApplyNativeCutsceneWarp(_context.Player, warp);
    }

    private void RemoveExplanationScreen(bool restoreHud = true)
    {
        if (_screen is null)
            return;
        if (_screen.GetParent() == _context.InterfaceLayer)
            _context.InterfaceLayer.RemoveChild(_screen);
        _screen.QueueFree();
        _screen = null;
        if (restoreHud) _context.Hud.Visible = true;
        EventResources.ReleaseFullScreenFade(restoreColor: false);
    }

    private void AdvanceSimulatedInput()
    {
        if (_simulatedDirectFrames > 0)
        {
            _context.Player.AdvanceCutsceneInput(Vector2I.Down);
            _simulatedDirectFrames--;
            if (_simulatedDirectFrames == 0)
            {
                _simulatedTailPhase = 1;
                _simulatedTailFrames = 10;
            }
            return;
        }
        if (_simulatedTailPhase == 1)
        {
            _context.Player.AdvanceCutsceneInput(Vector2I.Zero);
            if (--_simulatedTailFrames <= 0)
            {
                _simulatedTailPhase = 2;
                _simulatedTailFrames = 1;
            }
            return;
        }
        if (_simulatedTailPhase == 2)
        {
            _context.Player.AdvanceCutsceneInput(Vector2I.Up);
            if (--_simulatedTailFrames <= 0)
                _simulatedTailPhase = 0;
        }
    }

    private void SetWhiteFade(float alpha) =>
        _context.Fade.Color = new Color(1, 1, 1, Mathf.Clamp(alpha, 0.0f, 1.0f));

    private static Vector2I CardinalDirection(Vector2 origin, Vector2 target)
    {
        int angle = (OracleObjectMovement.Shared.RelativeAngle(
            origin, target) + 4) & ObjectAngle.CardinalMask;
        return angle switch
        {
            ObjectAngle.Up => Vector2I.Up,
            ObjectAngle.Right => Vector2I.Right,
            ObjectAngle.Down => Vector2I.Down,
            _ => Vector2I.Left
        };
    }

    private static int DirectionIndex(Vector2I direction) =>
        direction == Vector2I.Up ? 0 :
        direction == Vector2I.Right ? 1 :
        direction == Vector2I.Down ? 2 : 3;

    public override RoomEventContext Context => _context;
    public override void SetGlobalFlag(int flag) =>
        throw UnsupportedCommand($"set global flag ${flag:x2}");
    bool ICutsceneCommandHost.HasActorBinding(CutsceneActorId actor) =>
        actor.Value == "Guard";

    bool ICutsceneCommandHost.GateOpen(string gate) =>
        gate == "palette-fade-done"
            ? !_context.Transitions.IsTransitioning
            : throw UnsupportedCommand($"read gate '{gate}'");
    void ICutsceneCommandHost.ShowText(int textId, string message)
    {
        if (textId is not (0x1003 or 0x1006))
            throw UnsupportedCommand($"show TX_{textId:x4}");
        _context.ShowDialogue(message);
    }

    void ICutsceneCommandHost.SetActorMovementAnimation(
        string actor, int angle, string encodedAnimation)
    {
        RequireGuard(actor).SetScriptAnimation(encodedAnimation);
    }

    void ICutsceneCommandHost.MoveActorAtSpeed(string actor, int speed, int angle)
    {
        RequireGuard(actor).Position =
            NativeObjectMovement.ApplySpeed(
                _context.Entities.RuntimeState, ref _guardPrecisePosition, speed, angle);
    }

    void ICutsceneCommandHost.SetActorVisible(string actor, bool visible) =>
        RequireGuard(actor).SetScriptVisible(visible);

    void ICutsceneCommandHost.WriteObjectByte(
        string actor, int address, int value)
    {
        if (address != 0x38 || value is not (0 or 1))
            throw UnsupportedCommand($"write {actor}.${address:x2}=${value:x2}");
        NpcCharacter guard = RequireGuard(actor);
        if (value == 1)
        {
            guard.SetDialogue(guard.TextId, guard.Message, canFace: false);
        }
        else
        {
            guard.SetDialogue(guard.TextId, guard.Message, canFace: true);
            guard.SetFacingDirection(CardinalDirection(
                guard.Position, _context.Player.Position));
        }
    }

    void ICutsceneCommandHost.WriteMemory(string binding, int value)
    {
        switch (binding)
        {
            case "CutsceneStage" when value == 0:
                return;
            case "CutsceneTrigger" when value == 0x08:
                // the global cutscene handler runs before updateAllObjects;
                // this interaction write is therefore observed next update.
                _explanationPending = true;
                return;
            case "SimulatedInput" when value == 0:
                _simulatedDirectFrames = 0;
                _simulatedTailPhase = 0;
                _simulatedTailFrames = 0;
                _context.Player.EndCutsceneControl(this);
                return;
            default:
                throw UnsupportedCommand($"write '{binding}'=${value:x2}");
        }
    }

    void ICutsceneCommandHost.OrRoomFlag(int flag)
    {
        if (flag is not (OracleSaveData.RoomFlag40 or OracleSaveData.RoomFlag80))
            throw UnsupportedCommand($"OR room flag ${flag:x2}");
        _context.Rooms.SaveData.SetRoomFlag(
            _record.Group, _record.Room, (byte)flag);
    }

    void ICutsceneCommandHost.RunNativeHandler(string handler)
    {
        switch (handler)
        {
            case "StoreLink":
                _storedPackedPosition = _context.Rooms.CurrentRoom.GetPackedPosition(
                    _context.Player.Position);
                _storedDirection = DirectionIndex(_context.Player.FacingVector);
                break;
            case "TurnToFaceLink":
                _guard!.SetFacingDirection(CardinalDirection(
                    _guard.Position, _context.Player.Position));
                break;
            case "MoveLinkAway":
                if (DirectionIndex(CardinalDirection(
                    _guard!.Position, _context.Player.Position)) == 1)
                {
                    _simulatedDirectFrames = unchecked((byte)(
                        0x48 - Mathf.FloorToInt(_context.Player.Position.Y)));
                    if (_simulatedDirectFrames == 0)
                    {
                        _simulatedTailPhase = 1;
                        _simulatedTailFrames = 10;
                    }
                }
                break;
            default:
                throw UnsupportedCommand($"run native handler '{handler}'");
        }
    }

    void ICutsceneCommandHost.ScriptEnded()
    {
        if (_stage == BlackTowerEntranceEventStage.Aftermath)
            _stage = BlackTowerEntranceEventStage.Inactive;
        else if (_stage == BlackTowerEntranceEventStage.FirstScript && !_explanationPending)
            _stage = BlackTowerEntranceEventStage.Inactive;
    }

    private NpcCharacter RequireGuard(string actor)
    {
        if (actor != "Guard" || _guard is null)
            throw UnsupportedCommand($"resolve actor '{actor}'");
        return _guard;
    }

}

internal enum BlackTowerEntranceEventStage
{
    Inactive,
    FirstScript,
    ExplanationFadeIn,
    ExplanationIntroWait,
    ExplanationDialogue,
    ExplanationPostWait,
    Returning,
    Aftermath
}

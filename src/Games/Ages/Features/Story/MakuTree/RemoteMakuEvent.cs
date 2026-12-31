
namespace Oracles;

/// <summary>Hosts $8a scripts and native $62 confetti. Each placement owns its entry predicate and lifecycle.</summary>
internal abstract class RemoteMakuEvent :
    RoomCutsceneCommandHost,
    IRoomEvent,
    ICutsceneCommandHost,
    IUpdatesDuringDialogueRoomEvent
{
    private readonly RemoteMakuEventDatabase _database;
    private CutsceneCommandRunner _runner;
    private bool _physicalScript;
    private RemoteMakuEventStage _stage;
    private RemoteMakuConfettiEffect? _confetti;
    private int _textboxFlags;
    private int _dontUpdateStatusBar;
    internal Action? SpawnTunnelGoron {get;set;}

    protected RemoteMakuEvent(
        RoomEventContext context,
        RemoteMakuEventDatabase database)
    {
        Context = context;
        _database = database;
        _runner = new CutsceneCommandRunner(this);
    }

    public override RoomEventContext Context { get; }
    public bool HasState => _stage != RemoteMakuEventStage.Inactive;
    public bool BlocksGameplay => _stage == RemoteMakuEventStage.Running;
    public virtual bool OwnsUpdatesOf(IRoomEvent other) => false;
    internal RemoteMakuEventStage Stage => _stage;
    internal int CommandInstruction => _runner.Instruction;
    internal int CommandCounter => _runner.Counter;
    internal int? NativeWaitCursor
    {
        get
        {
            if (!_physicalScript || !_runner.Active) return null;
            // scriptCmd_checkPaletteFadeDone clears carry even at completion,
            // advancing HL by one and yielding before the next opcode. The
            // collapsed black-fade branch's first source opcode is the
            // jumpifobjectbyteeq, not the era-selected spawninteraction.
            if (_runner.CurrentCommandUpdates == 0 && _runner.Instruction > 0 &&
                _runner.CurrentCommand is CutsceneNativeYieldCommand { Handler: "SpawnPresentConfetti" or "SpawnPastConfetti" or "ResetMusic" } &&
                _database.Commands[_runner.Instruction - 1] is CutsceneNativeBlockingCommand { Handler: "FadeOutBlack" or "FadeInWhite" } &&
                _database.WaitCursor(_runner.Instruction - 1) is int paletteOpcode)
                return paletteOpcode + 1;
            if (_database.WaitCursor(_runner.Instruction) is not int cursor) return null;
            // Each imported wait is a single opcode byte. setmusic and
            // spawninteraction yield with the pointer at that opcode;
            // the following interactionRunScript visit enters the delay
            // and then publishes its continuation.
            if (_runner.CurrentCommand is CutsceneWaitCommand)
                return _runner.CurrentCommandUpdates == 0 ? cursor - 1 :
                    _runner.Counter > 0 ? cursor : null;
            // The imported resetmusic/orroomflag continuations are
            // published on the actual yield before the next opcode executes.
            if (_runner.CurrentCommand is CutsceneOrRoomFlagCommand or CutsceneNativeCommand { Handler: "IncMakuTreeState" })
                return _runner.CurrentCommandUpdates == 0 ? cursor : null;
            return _runner.CurrentCommandUpdates > 0 &&
                _runner.CurrentCommand is CutsceneNativeBlockingCommand { Handler: "FadeOutBlack" or "FadeInWhite" }
                ? cursor : null;
        }
    }
    internal int TextboxFlags => _textboxFlags;
    internal int DontUpdateStatusBar => _dontUpdateStatusBar;
    internal RemoteMakuConfettiEffect? Confetti => _confetti;
    internal RemoteMakuEventRecord Record => _database.Record;

    protected bool MatchesEssenceRoom(int group, OracleRoomData room)
    {
        RemoteMakuEventRecord record = _database.Record;
        OracleSaveData save = Context.Rooms.SaveData;
        return group == record.Group &&
            room.Id == record.Room &&
            (save.ReadWramByte(AgesWramAddress.wEssencesObtained) & record.EssenceMask) != 0 &&
            !save.HasRoomFlag(
                record.Group,
                record.Room,
                (byte)record.RoomFlag);
    }

    protected void Begin(NativeInteractionState? state = null)
    {
        // A newly allocated interaction can start while a different
        // cutscene still owns the return fade. Only clean up our own prior run.
        if (HasState) Cancel();
        _textboxFlags = 0;
        _dontUpdateStatusBar = 0;
        _physicalScript = state is not null;
        _runner = new(this, state);
        _stage = RemoteMakuEventStage.Running;
        _runner.Start(_database.Commands);
    }

    public void UpdateFrame()
    {
        if (!HasState)
            return;

        if (_stage == RemoteMakuEventStage.Running && !_physicalScript)
            _runner.AdvanceFrame();
        UpdateConfetti();

        if (_stage == RemoteMakuEventStage.Tail &&
            (_confetti is null || _confetti.Finished))
        {
            RemoveConfetti();
            _stage = RemoteMakuEventStage.Inactive;
        }
    }

    internal bool AdvancePlacedScript()
    {
        if (!_physicalScript || _stage != RemoteMakuEventStage.Running)
            return false;
        _runner.AdvanceFrame();
        return _stage == RemoteMakuEventStage.Running;
    }

    public void UpdateDuringDialogueFrame() => UpdateConfetti();

    private void UpdateConfetti()
    {
        if (_confetti is null)
            return;
        // keep $62 motion in room coordinates; only its presentation crosses
        // into the physical screen canvas, including the 16-pixel HUD strip.
        _confetti.Position = Context.Transitions.WorldToScreen(Vector2.Zero);
        _confetti.UpdateFrame();
    }

    public virtual void Cancel()
    {
        _runner.Clear();
        _physicalScript = false;
        ReleaseInputControl();
        Context.Hud.ShowStatusBar();
        Context.RoomView.ClearBackgroundFade();
        RestoreFadePresentation();
        RemoveConfetti();
        _textboxFlags = 0;
        _dontUpdateStatusBar = 0;
        _stage = RemoteMakuEventStage.Inactive;
    }

    private void SpawnConfetti(RemoteMakuConfettiKind kind)
    {
        if (_database.Record.ConfettiKind != kind)
            throw UnsupportedCommand($"spawn {kind} confetti");
        RemoveConfetti();
        Vector2 cameraOrigin = -Context.Transitions.WorldToGameplayScreen(Vector2.Zero);
        _confetti = new RemoteMakuConfettiEffect
        {
            Name = kind == RemoteMakuConfettiKind.Past
                ? "RemoteMakuPastConfetti"
                : "RemoteMakuPresentConfetti",
            ZIndex = Context.Hud.ZIndex + 1,
            Position = Context.Transitions.WorldToScreen(Vector2.Zero)
        };
        _confetti.Initialize(_database, Context.Sound, cameraOrigin, Context.Entities);
        // the script writes wDontUpdateStatusBar=$77: hideStatusBar_body
        // clears the HUD's BG priority attributes as well as its tiles, so
        // the $62 OBJ sprites and $84 sparkle trails can cross the HUD strip.
        Context.InterfaceLayer.AddChild(_confetti);
    }

    private void RemoveConfetti()
    {
        if (_confetti is null)
            return;
        _confetti.Cancel();
        Node? parent = _confetti.GetParent();
        parent?.RemoveChild(_confetti);
        _confetti.QueueFree();
        _confetti = null;
    }

    private void RestoreFadePresentation()
    {
        Context.Fade.Color = new Color(1, 1, 1, 0);
        EventResources.ReleaseFullScreenFade(restoreColor: false);
    }

    private bool UpdatePaletteFade(
        string handler,
        int commandUpdate,
        int frames)
    {
        int steps = Math.Min(
            32,
            (commandUpdate + 1) / _database.Record.FadeDelay);
        float progress = steps / 32.0f;
        switch (handler)
        {
            case "FadeOutBlack":
                Context.RoomView.SetBackgroundFade(Colors.Black, progress);
                Context.Hud.SetHiddenStatusBarFade(Colors.Black, progress);
                break;
            case "FadeInWhite":
                EventResources.CaptureFullScreenFade(Context.Hud.ZIndex + 2);
                Context.Fade.Color = new Color(1, 1, 1, 1.0f - progress);
                break;
            default:
                throw UnsupportedCommand($"update native handler '{handler}'");
        }

        if (commandUpdate + 1 < frames)
            return false;
        if (handler == "FadeInWhite")
            RestoreFadePresentation();
        return true;
    }

    bool ICutsceneCommandHost.HasActorBinding(CutsceneActorId actor) => false;

    void ICutsceneCommandHost.ShowText(int textId, string message)
    {
        RemoteMakuEventRecord record = _database.Record;
        int expectedText = Context.Rooms.SaveData.IsLinkedGame
            ? record.LinkedTextId
            : record.StandardTextId;
        if (textId != expectedText)
            throw UnsupportedCommand($"show text TX_{textId:x4}");
        int mapText = Context.Rooms.SaveData.IsLinkedGame
            ? record.LinkedMapText
            : record.StandardMapText;
        if (record.SubId == 1)
            Context.Rooms.SaveData.SetMakuMapTextPast(mapText);
        else
            Context.Rooms.SaveData.SetMakuMapTextPresent(mapText);
        Context.ShowDialogue(message, textboxFlags: _textboxFlags, sourceTextId: textId);
    }

    void ICutsceneCommandHost.WriteMemory(string binding, int value)
    {
        switch (binding)
        {
            case "TextboxFlags":
                _textboxFlags = value;
                break;
            case "DontUpdateStatusBar":
                _dontUpdateStatusBar = value;
                break;
            default:
                throw UnsupportedCommand($"write '{binding}'=${value:x2}");
        }
    }

    void ICutsceneCommandHost.SetMusic(int music)
    {
        RemoteMakuEventRecord record = _database.Record;
        if (music != record.Music)
            throw UnsupportedCommand($"set music ${music:x2}");
        Context.Sound.PlaySound(music);
    }

    void ICutsceneCommandHost.OrRoomFlag(int flag)
    {
        RemoteMakuEventRecord record = _database.Record;
        if (flag != record.RoomFlag)
            throw UnsupportedCommand($"set room flag ${flag:x2}");
        Context.Rooms.SaveData.SetRoomFlag(
            record.Group,
            record.Room,
            (byte)flag);
    }

    void ICutsceneCommandHost.RunNativeHandler(string handler)
    {
        RemoteMakuEventRecord record = _database.Record;
        switch (handler)
        {
            case "SpawnTunnelGoron":
                if(SpawnTunnelGoron is null) throw UnsupportedCommand("missing $66:$03 handoff");
                SpawnTunnelGoron(); RelinquishInputControl(); break;
            case "HideHud":
                Context.Hud.HideStatusBar();
                break;
            case "SpawnPresentConfetti":
                SpawnConfetti(RemoteMakuConfettiKind.Present);
                break;
            case "SpawnPastConfetti":
                SpawnConfetti(RemoteMakuConfettiKind.Past);
                break;
            case "ShowHud":
                Context.Hud.ShowStatusBar();
                break;
            case "ClearFadingPalettes":
                Context.RoomView.ClearBackgroundFade();
                break;
            case "InitUnderwaterWaves":
                if (record.Var03 != 0x09) throw UnsupportedCommand("restore underwater waves outside $8a/v$09");
                Context.RoomView.SuspendUnderwaterWave(false);
                Context.RoomView.UpdateUnderwaterWave(Context.Rooms.CurrentRoom, Context.Entities.FrameCounter);
                break;
            case "ResetMusic":
                Context.Sound.PlayRoomMusic(record.Group, record.Room);
                break;
            case "IncMakuTreeState":
                Context.Rooms.SaveData.SetMakuTreeState(Math.Min(
                    0xff,
                    Context.Rooms.SaveData.MakuTreeState + 1));
                break;
            default:
                throw UnsupportedCommand($"run native handler '{handler}'");
        }
    }

    bool ICutsceneCommandHost.UpdateNativeHandler(
        string handler,
        CutsceneActorId? actor,
        int commandUpdate,
        int frames,
        string payload)
    {
        if (actor is not null || !string.IsNullOrEmpty(payload))
            throw UnsupportedCommand($"update native handler '{handler}' payload");
        return UpdatePaletteFade(handler, commandUpdate, frames);
    }

    void ICutsceneCommandHost.ScriptEnded()
    {
        _stage = _confetti is { Finished: false }
            ? RemoteMakuEventStage.Tail
            : RemoteMakuEventStage.Inactive;
        if (_stage == RemoteMakuEventStage.Inactive)
            RemoveConfetti();
    }

}

internal enum RemoteMakuEventStage
{
    Inactive,
    Running,
    Tail
}

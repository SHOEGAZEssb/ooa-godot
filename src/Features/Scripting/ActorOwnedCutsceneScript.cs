namespace Oracles;

/// <summary>An independent actor's imported script, sharing room services without ending its parent scene.</summary>
internal sealed class ActorOwnedCutsceneScript : CutsceneCommandHost
{
    private readonly ICutsceneCommandHost _roomHost;
    private readonly string _actorName;
    private readonly IReadOnlyList<CutsceneCommand> _commands;
    private readonly CutsceneCommandRunner _runner;
    private readonly Action<NpcCharacter> _scriptEnded;
    private NpcCharacter? _actor;

    internal ActorOwnedCutsceneScript(ICutsceneCommandHost roomHost, string actorName,
        IReadOnlyList<CutsceneCommand> commands, Action<NpcCharacter>? scriptEnded = null)
    {
        _roomHost = roomHost;
        _actorName = actorName;
        _commands = commands;
        _scriptEnded = scriptEnded ?? (static actor => actor.SetActive(false));
        _runner = new(this);
    }

    internal bool Active => _runner.Active;
    internal int Counter1 => _runner.NativeCounter1;
    internal void Start(NpcCharacter actor)
    {
        if (_runner.Active) throw new InvalidOperationException($"Actor '{_actorName}' already owns an active script.");
        _actor = actor;
        _runner.Start(_commands);
    }

    internal void AdvanceFrame() => _runner.AdvanceFrame();
    internal void Clear()
    {
        _runner.Clear();
        _actor = null;
    }

    public override bool DialogueOpen => _roomHost.DialogueOpen;
    public override bool ScriptExecutionBlocked => _roomHost.ScriptExecutionBlocked;
    public override int FrameCounter => _roomHost.FrameCounter;
    public override ICutsceneCommandTraceSink? TraceSink => _roomHost.TraceSink;
    public override bool HasActorBinding(CutsceneActorId actor) => actor.Value == _actorName;
    public override void SetActorAnimation(string actor, int animation, string encodedAnimation)
    {
        if (actor != _actorName || _actor is null) throw UnsupportedCommand($"animate actor '{actor}'");
        _roomHost.SetActorAnimation(actor, animation, encodedAnimation);
    }
    public override void ShowText(int textId, string message, int? textboxPosition) =>
        _roomHost.ShowText(textId, message, textboxPosition);
    public override void WriteMemory(string binding, int value) => _roomHost.WriteMemory(binding, value);
    public override void ScriptEnded()
    {
        if (_actor is not null) _scriptEnded(_actor);
        _actor = null;
    }
}

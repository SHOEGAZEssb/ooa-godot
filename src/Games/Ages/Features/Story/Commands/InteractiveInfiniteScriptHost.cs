
namespace Oracles;

/// <summary>
/// Common lifecycle for a single-actor interactionRunScript that returns to
/// checkabutton forever. The concrete event retains every script-specific
/// predicate, dialogue, reward, animation validation, and native operation.
/// </summary>
internal abstract class InteractiveInfiniteScriptHost<TActor> :
    RoomCutsceneCommandHost, IRoomEvent, ICutsceneCommandHost
    where TActor : NpcCharacter
{
    private readonly RoomEventContext _context;
    private readonly ScriptActorBinding<TActor> _binding;
    private CutsceneCommandRunner _runner;
    private readonly CutsceneActorId _actorId;
    private bool _retainOutgoingNativeActor;

    protected InteractiveInfiniteScriptHost(
        RoomEventContext context,
        string actorName)
    {
        _context = context;
        _binding = new(actorName);
        _actorId = new(actorName);
        _runner = new CutsceneCommandRunner(this);
    }

    public bool HasState => _runner.Active;
    public bool RetainsOutgoingState => _retainOutgoingNativeActor && _binding.Actor is { IsRetired: false } actor &&
        Context.Entities.OutgoingEntities<TActor>().Contains(actor);
    public virtual bool BlocksGameplay => InputControlHeld;
    public override RoomEventContext Context => _context;
    protected TActor? ScriptActor => _binding.Actor;
    protected string ScriptActorName => _actorId.Value;
    protected bool PendingActorButton => _binding.ButtonPending;
    protected int ScriptActorSpeed => _runner.ActorSpeed(_actorId);
    internal int CurrentCommandIndex =>
        _runner.CurrentCommand?.Source.CommandIndex ?? -1;
    internal int Counter => _runner.Counter;
    internal int NativeCounter1 => _runner.NativeCounter1;
    internal bool ButtonSensitive => _binding.ButtonSensitive;

    public abstract void UpdateFrame();

    public virtual bool TryInteractNpc(NpcCharacter npc) =>
        _runner.Active && !InputControlHeld && _binding.QueueButton(npc);

    public void Cancel()
    {
        ReleaseInputControl();
        if (_binding.Actor is { } actor)
        {
            actor.Retired -= OnPhysicalActorRetired;
            ReleaseScriptActor(actor);
            actor.SetAnimationRate(1.0f);
        }

        _retainOutgoingNativeActor = false;
        _binding.Clear();
        _runner.Clear();
        ResetEventState();
    }

    public sealed override bool HasActorBinding(CutsceneActorId actor) =>
        _binding.Matches(actor);

    public sealed override bool TryConsumeActorButton(CutsceneActorId actor)
    {
        _ = RequireScriptActor(actor.Value);
        return _binding.ConsumeButton();
    }

    public sealed override void SetActorButtonSensitive(string actor)
    {
        _ = RequireScriptActor(actor);
        _binding.EnableButton();
    }

    public sealed override void SetActorVisible(string actor, bool visible) =>
        RequireScriptActor(actor).SetScriptVisible(visible);

    protected void StartInfiniteScript(
        TActor actor,
        IReadOnlyList<CutsceneCommand> commands,
        int initialScriptUpdates = 0,
        int firstCommand = 0,
        bool bindNativeState = false,
        bool retainOutgoingNativeActor = false)
    {
        if (_binding.Actor is { } previous) previous.Retired -= OnPhysicalActorRetired;
        _retainOutgoingNativeActor = retainOutgoingNativeActor;
        if (retainOutgoingNativeActor && !bindNativeState)
            throw new ArgumentException("Retained physical script lifetime requires native state.");
        if (retainOutgoingNativeActor) actor.Retired += OnPhysicalActorRetired;
        _runner.Clear();
        if (bindNativeState)
            _runner = new CutsceneCommandRunner(this, actor.NativeState ??
                throw new InvalidOperationException("The interaction script requires a physical native slot."));
        _binding.Bind(actor);
        ReleaseInputControl();
        _runner.Start(commands, firstCommand);

        for (int update = 0; update < initialScriptUpdates; update++)
            _runner.AdvanceFrame();
    }

    private void OnPhysicalActorRetired(NpcCharacter actor)
    {
        if (ReferenceEquals(_binding.Actor, actor)) Cancel();
    }

    protected void AdvanceInfiniteScript() => _runner.AdvanceFrame();
    protected void WaitForNativeCounter(int frames) => _runner.WaitForNativeCounter(frames);

    /// <summary>
    /// Registers the actor when native state-0 code installs A-button
    /// sensitivity before entering the imported script stream.
    /// </summary>
    protected void SetInitialActorButtonSensitive() => _binding.EnableButton();

    protected void ClearPendingActorButton() => _binding.ClearPendingButton();

    protected TActor RequireScriptActor(string actor) => _binding.Require(actor);

    protected virtual void ResetEventState()
    {
    }

    protected virtual void ReleaseScriptActor(TActor actor)
    {
    }
}

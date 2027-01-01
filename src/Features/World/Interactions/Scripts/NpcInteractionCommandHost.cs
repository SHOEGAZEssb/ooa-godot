
namespace Oracles;

/// <summary>
/// Common lifecycle for an entity-backed infinite interactionRunScript lane.
/// The owning host supplies only its source-specific dialogue, native helpers,
/// and reward handoffs.
/// </summary>
internal class NpcInteractionCommandHost : CutsceneCommandHost
{
    private readonly ScriptActorBinding<NpcCharacter> _binding;
    private readonly CutsceneCommandRunner _runner;
    private NpcInteractionTarget? _interactionTarget;
    private Player? _player;
    private readonly NativeScriptInputControl _input;
    private bool InputControlHeld => _input.LinkDisabled;
    private ICutsceneCommandTraceSink? _traceSink;
    private readonly NativeNpcRoomEntity? _native;
    private readonly RoomSession? _rooms;
    private DialogueBox? _dialogue;
    private int? _shownText;

    internal virtual bool TryInteract(NpcInteractionTarget target, Player player, DialogueBox dialogue) =>
        TryInteract(target, player);

    protected NpcInteractionCommandHost(NativeNpcRoomEntity owner, RoomSession rooms,
        RoomEntityManager entities, DialogueBox dialogue, IReadOnlyList<CutsceneCommand> commands)
        : this("Self", rooms, entities, dialogue, commands)
    { _native = owner; _runner = new(this, owner.Npc.NativeState); BindObject(owner.Npc); }

    // Local native dialogue lanes only need the dialogue box when Link
    // selects them; the physical slot exists even in standalone room fixtures.
    protected NpcInteractionCommandHost(NativeNpcRoomEntity owner, RoomEntityManager entities,
        IReadOnlyList<CutsceneCommand> commands, string actorName = "Self")
        : this(actorName, entities, commands)
    { _native = owner; _runner = new(this, owner.Npc.NativeState); BindObject(owner.Npc); }

    internal NpcInteractionCommandHost(
        string actorName,
        RoomSession rooms,
        RoomEntityManager entities,
        DialogueBox dialogue,
        IReadOnlyList<CutsceneCommand> commands)
        : this(actorName, entities, commands)
    {
        _rooms = rooms;
        _dialogue = dialogue;
    }

    protected NpcInteractionCommandHost(string actorName, RoomEntityManager entities, IReadOnlyList<CutsceneCommand> commands)
    {
        _binding = new(actorName);
        Entities = entities;
        _input = new(entities.RuntimeState);
        Commands = commands;
        _runner = new CutsceneCommandRunner(this);
    }

    public override OracleRandom ScriptRandom => Entities.Random;
    protected override (RoomSession Rooms, RoomEntityManager Entities) ScriptTileRoom => (Rooms, Entities);
    protected override (RoomEntityManager Entities, Player Link) ScriptRewardRoom => (Entities, ScriptPlayer);
    protected RoomSession Rooms => _rooms ?? throw UnsupportedCommand("read room session");
    protected string AssetRoot => Rooms.AssetRoot;
    protected RoomEntityManager Entities { get; }
    protected NativeScriptInputControl InputControl => _input;
    protected DialogueBox Dialogue
    {
        get => _dialogue ?? throw UnsupportedCommand("access dialogue before selection");
        set => _dialogue = value;
    }
    protected IReadOnlyList<CutsceneCommand> Commands { get; }
    protected NpcCharacter ScriptActor => _binding.Actor ??
        throw new InvalidOperationException($"{GetType().Name} has no active actor.");
    protected Player ScriptPlayer => _player ??
        throw new InvalidOperationException(
            $"{GetType().Name} has no active Link binding.");

    public bool HasState => _runner.Active;
    public bool BlocksGameplay => InputControlHeld;
    public override bool DialogueOpen => _dialogue?.IsOpen == true;
    public override bool ScriptExecutionBlocked =>
        DialogueOpen && !Dialogue.AllowsNativeScriptCommands || _player?.IsDying == true;
    public override bool IsLinkedGame => Rooms.SaveData.IsLinkedGame;
    public override int? ObtainedTradeItem => ScriptPlayer.Inventory.ObtainedTradeItem;

    // Both scriptHelper.s routines load C themselves. giveTreasure records the
    // obtained bit and credits the entire grant toward Gasha maturity.
    protected bool TryGiveChildHeartReward(string helper)
    {
        int quarters = helper switch
        {
            "scriptHelp.child_giveOneHeart" => 4,
            "scriptHelp.child_giveHeartRefill" => 0x40,
            _ => 0
        };
        if (quarters == 0) return false;
        ScriptPlayer.Inventory.GiveTreasure(TreasureId.HeartRefill, quarters);
        return true;
    }

    public override int FrameCounter => Entities.FrameCounter;
    public override ICutsceneCommandTraceSink? TraceSink => _traceSink;
    protected CutsceneCommand? CurrentCommand => _runner.CurrentCommand;
    internal int CurrentCommandIndex =>
        _runner.CurrentCommand?.Source.CommandIndex ?? -1;
    internal int Counter => _runner.Counter;
    internal int NativeCounter1 => _runner.NativeCounter1;
    internal bool InputDisabled => InputControlHeld;
    internal bool CanSelect => !_binding.ButtonSelected;
    internal void AdvanceObjectUpdate(Player player) => AdvanceObject(player);
    protected int ActorMovementCounter(CutsceneActorId actor) => _runner.MovementCounter(actor);
    protected int ActorAngle(CutsceneActorId actor) => _runner.ActorAngle(actor);
    protected bool ObjectButtonPending => _binding.ButtonPending;
    protected void ClearObjectButton() => _binding.ClearPendingButton();
    protected void SetNativeObjectButton(bool pressed) => _binding.SetNativeButton(pressed);
    protected void SetNativeActorSpeed(CutsceneActorId actor,int speed)=>_runner.SetNativeActorSpeed(actor,speed);
    protected void ReplaceObjectScript(IReadOnlyList<CutsceneCommand> commands) => _runner.Start(commands);
    protected void RelinquishInputControl() => _input.Relinquish();
    internal void SetTraceSink(ICutsceneCommandTraceSink? traceSink) =>
        _traceSink = traceSink;

    public virtual bool TryInteract(
        NpcInteractionTarget target,
        Player player)
    {
        if (_native is { } native)
            return MatchesAndPrepare(target.Npc) && (native.TryNativeTalk(target) || QueueObjectInteraction(target, player));
        NpcCharacter npc = target.Npc;
        if (!MatchesAndPrepare(npc))
            return false;

        if (_runner.Active && !ReferenceEquals(_binding.Actor, npc))
            Cancel();
        if (!_runner.Active)
            Start(target, player);
        if (InputControlHeld || !_binding.QueueButton(npc))
        {
            return false;
        }

        _player = player;
        // Link's A-button probe and interactionRunScript belong to the same
        // original update. Consume the queued press at that boundary.
        _runner.AdvanceFrame();
        return true;
    }

    public void AdvanceFrame()
    {
        if (!_runner.Active || ScriptExecutionBlocked)
            return;

        BeforeAdvanceFrame();
        _runner.AdvanceFrame();
    }

    public void Cancel()
    {
        ResetHostState();
        _input.Cancel();
        _interactionTarget?.Cancel();
        _binding.Clear();
        _interactionTarget = null;
        _player = null;
        _runner.Clear();
    }

    public override bool HasActorBinding(CutsceneActorId actor) =>
        _binding.Matches(actor);

    public override byte ReadWramByte(ushort address) => Entities.RuntimeState.ReadWramByte(address);

    public override bool GateOpen(string gate)
    {
        if (gate != "TouchGround" || _native is null) return base.GateOpen(gate);
        // $d0 checks Link's own grounded bytes, then subtracts the actor's height
        // from the controlled body's height. The positive edge is exclusive.
        const int heightRadius = 7, height = 0x4f;
        var memory = Entities.RuntimeState;
        return memory.ReadField("wLinkInAir") == 0 && ScriptPlayer.ScriptedZHigh == 0 &&
            memory.ReadField("wLinkDeathTrigger") == 0 && !ScriptPlayer.IsDying &&
            RoomEntityManager.ObjectCollisionZOverlaps(ScriptPlayer.EnemyContactZ, _native.ReadByte(height), heightRadius) &&
            ScriptPlayer.CheckScriptCollisionIgnoringHeight(ScriptActor.ObjectCollisionBounds);
    }

    protected override Player NativeButtonProtectionPlayer => ScriptPlayer;
    public override bool TryConsumeActorButton(CutsceneActorId actor)
    {
        RequireActor(actor.Value);
        return _binding.ConsumeButton();
    }

    public override void InitializeActorCollisionRadii(string actor)
    {
        var npc = RequireActor(actor);
        npc.InitializeCollisionRadii(Entities.RuntimeState.Game);
        npc.NativeState?.Publish(NativeInteractionObservation.CollisionRadii);
    }

    public override void SetActorCollisionRadii(
        string actor,
        int radiusY,
        int radiusX)
    {
        var npc = RequireActor(actor);
        npc.SetCollisionRadii(radiusY, radiusX);
        npc.NativeState?.Publish(NativeInteractionObservation.CollisionRadii);
    }

    public override bool TryRegisterActorButton(string actor, bool replace)
        => _binding.TryRegisterButton(actor, replace);

    public override void SetActorButtonSensitive(string actor)
    {
        var npc = RequireActor(actor);
        _binding.EnableButton();
        npc.NativeState?.Publish(NativeInteractionObservation.Button);
    }

    public override void SetInputEnabled(bool enabled)
    {
        _input.SetEnabled(ScriptPlayer, enabled);
        if (enabled) EndTalkLifecycle();
    }

    public override void SetDisabledObjects(int value)
    {
        if ((uint)value > 0xff) throw UnsupportedCommand($"disabled-object mask ${value:x2}");
        _input.SetDisabledObjects((byte)value);
    }

    public override void SetMenuEnabled(bool enabled) => _input.SetMenuEnabled(ScriptPlayer, enabled);

    public override bool TextOptionEquals(int value)
    {
        if (!Dialogue.TryTakeChoiceResult(out int choice))
        {
            throw new InvalidOperationException(
                $"{GetType().Name} has no completed text choice to compare " +
                $"with ${value:x2}.");
        }
        OnTextOptionConsumed(choice);
        return choice == value;
    }

    protected virtual bool MatchesAndPrepare(NpcCharacter npc) => _native is { } owner && ReferenceEquals(npc, owner.Npc);
    public override bool RoomFlagSet(int flag) => (Rooms.SaveData.GetRoomFlags(Rooms.ActiveGroup, Rooms.CurrentRoom.Id) & flag) != 0;
    public override void SetGlobalFlag(int flag) => Rooms.SaveData.SetGlobalFlag(flag);
    public override void ShowText(int textId, string message)
        => ShowNpcText(textId, message, 0, null);
    protected void ShowNpcText(int textId, string message, int flags, int? position, int initialChoice = 0)
    {
        _shownText = textId;
        float y = Entities.WorldToScreen(ScriptPlayer.Position).Y;
        if (message.Contains("\\opt(", StringComparison.Ordinal))
            Dialogue.ShowGameplayChoiceMessage(message, y, initialChoice, position, flags, sourceTextId: textId);
        else Dialogue.ShowGameplayMessageWithFlags(message, y, flags, textPosition: position, sourceTextId: textId);
    }
    public override void ShowLoadedText() => ShowText(ScriptActor.TextId, _native?.Text(ScriptActor.TextId) ?? ScriptActor.Message);
    public override void SetActorAnimation(string actor, int animation, string encodedAnimation) =>
        (_native ?? throw UnsupportedCommand("set native NPC animation")).SetAnimation(animation);
    public override void SetActorCoordinates(string actor, int y, int x)
    {
        var owner = _native ?? throw UnsupportedCommand("set native NPC coordinates");
        owner.WriteByte(0x4b, y); owner.WriteByte(0x4d, x);
    }
    public override void WriteObjectByte(string actor, int address, int value) =>
        (_native ?? throw UnsupportedCommand("write native NPC byte")).WriteByte(address, value);
    public override void MoveActorAtSpeed(string actor, int speed, int angle) =>
        (_native ?? throw UnsupportedCommand("move native NPC")).Move(speed, angle);
    public override void ScriptEnded() => (_native ?? throw UnsupportedCommand("delete native NPC")).Delete();
    public override void SetActorTextId(string actor, int textId, string message)
    {
        _binding.SetText(actor, textId, message);
        RequireActor(actor).NativeState?.Publish(NativeInteractionObservation.TextId);
    }

    // $97 transfers to the generic conversation with the retained text ID.
    // The checked value is the actor's authoritative text, used by $9d.
    public override void EnterGenericNpc(string actor) =>
        RequireActor(actor).NativeState?.Publish(NativeInteractionObservation.TextId);

    protected virtual void BeforeAdvanceFrame()
    {
        if (!DialogueOpen) _shownText = null;
    }

    protected virtual void OnTextOptionConsumed(int choice)
    {
    }

    protected virtual void ResetHostState()
    {
        if (_shownText is int id && Dialogue.IsOpen && Dialogue.SourceTextId == id) Dialogue.Close();
        _shownText = null;
    }

    protected NpcCharacter RequireActor(string actor) => _binding.Require(actor);

    // entity-owned lanes bind at room loading and advance only in their object
    // slot. The other conversation hosts retain their immediate talk boundary.
    internal void BindObject(NpcCharacter npc, int firstCommand = 0)
    {
        Cancel();
        _binding.Bind(npc);
        _runner.Start(Commands, firstCommand);
    }

    internal bool QueueObjectInteraction(NpcInteractionTarget target, Player player)
    {
        if (!_runner.Active || InputControlHeld || !_binding.QueueButton(target.Npc))
            return false;
        _interactionTarget = target;
        _player = player;
        target.Begin();
        return true;
    }

    protected void AdvanceObject(Player player)
    {
        if (!_runner.Active) return;
        _player = player;
        if (ScriptExecutionBlocked) return;
        AdvanceFrame();
    }

    protected void ShowDialogue(string message, bool choice, int initialChoice = 0)
    {
        float linkY = Entities.WorldToScreen(ScriptPlayer.Position).Y;
        if (choice)
        {
            Dialogue.ShowGameplayChoiceMessage(
                message,
                linkY,
                initialChoice,
                ScriptActor.TextPosition);
        }
        else
        {
            Dialogue.ShowGameplayMessage(
                message,
                linkY,
                ScriptActor.TextPosition);
        }
    }

    private void Start(NpcInteractionTarget target, Player player)
    {
        NpcCharacter npc = target.Npc;
        _binding.Bind(npc);
        _interactionTarget = target;
        _player = player;
        target.Begin();
        _runner.Start(Commands);
        // run initialization through the first checkabutton exactly once.
        _runner.AdvanceFrame();
    }

    private void EndTalkLifecycle()
    {
        _interactionTarget?.End();
    }
}

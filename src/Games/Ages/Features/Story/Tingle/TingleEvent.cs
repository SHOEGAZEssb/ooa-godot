namespace Oracles;

/// <summary>Host for the imported tingleScript. The physical $c8 slot dispatches the interpreter.</summary>
internal sealed class TingleEvent : RoomCutsceneCommandHost, IRoomEvent
{
    private readonly TingleDatabase _database = new();
    private TingleRoomEntity? _actor;
    private CutsceneCommandRunner? _runner;
    private TimedSparkleRoomEntity? _upgradeGlow;
    private bool _buttonPending;
    private int _secretGeneration;
    private bool _secretPending;
    private string? _returnSecret;

    internal Func<int, Action<bool>, bool>? OpenSecretMenu { get; set; }
    public override RoomEventContext Context { get; }
    internal TingleEvent(RoomEventContext context) => Context = context;

    // An idle checkabutton loop is a retained native script, not a blocking
    // room-event lease. The interpreter, not a second stage machine, owns it.
    public bool HasState => _buttonPending || _runner is { Active: true } &&
        NextSourceLine is not (8988 or 8991 or 9054 or 9088);
    public bool BlocksGameplay => HasState && (InputControlHeld || Context.DialogueOpen || _secretPending);
    public bool RequiresRoomEventUpdate => false;
    void IRoomEvent.UpdateFrame() { }
    public override bool ScriptExecutionBlocked => base.ScriptExecutionBlocked || _secretPending;
    internal TingleRoomEntity? Actor => _actor;
    internal int Counter => _runner?.NativeCounter1 ?? 0;
    internal int NextSourceLine => _runner?.CurrentCommand?.Source.SourceLine ?? -1;
    internal int NativeScriptCursor => _runner is { Active: true } runner
        ? _database.ScriptCursor(runner.Instruction +
            (runner.CurrentCommand is CutsceneWaitCommand && runner.CurrentCommandUpdates != 0 ? 1 : 0))
        : 0;

    // Semantic names retained for diagnostics/fixtures. All are projections
    // of the current imported instruction, native counter and text state.
    internal TingleEventStage Stage => !HasState ? TingleEventStage.Inactive : _secretPending
        ? TingleEventStage.SecretEntry : NextSourceLine switch
        {
            8993 or 9035 => TingleEventStage.ItemChecked,
            9022 when Counter != 0 => TingleEventStage.PostChartWait,
            9027 => TingleEventStage.RickyDepartureState,
            9018 => TingleEventStage.ChartReward,
            9084 => TingleEventStage.UpgradeReward,
            9082 when Counter != 0 => TingleEventStage.UpgradeGlowWait,
            9107 when Counter != 0 => TingleEventStage.SecretWait,
            _ when Context.DialogueOpen => Context.Dialogue.SourceTextId switch
            {
                0x1e00 or 0x1e01 => TingleEventStage.FriendPrompt,
                0x1e02 => TingleEventStage.FriendAcceptedText,
                0x1e04 when NextSourceLine == 9021 => TingleEventStage.PostChartText,
                0x1e05 => TingleEventStage.KoolooText,
                0x1e06 => TingleEventStage.SatchelPrompt,
                0x1e07 or 0x1e0e => TingleEventStage.UpgradeAcceptedText,
                0x1e09 => TingleEventStage.PostgamePrompt,
                0x1e0c => TingleEventStage.UpgradeAnnouncement,
                0x1e03 or 0x1e04 or 0x1e08 or 0x1e0a or 0x1e0d or 0x1e0f => TingleEventStage.EndText,
                _ => TingleEventStage.Script
            },
            _ => TingleEventStage.Script
        };

    internal void OnRoomLoaded(int group, OracleRoomData room)
    {
        Cancel();
        _actor?.BindScript(null);
        _actor = null;
        if (group != _database.Record.Group || room.Id != _database.Record.Room) return;
        _actor = Context.Entities.Entities<TingleRoomEntity>().SingleOrDefault();
        _actor?.BindScript(this); // a refused placement cannot execute its script.
    }

    internal void InitializeActor(TingleRoomEntity actor)
    {
        if (!ReferenceEquals(actor, _actor)) return;
        actor.NativeScriptState[0x46] = 0;
        actor.NativeScriptState[0x47] = 0;
        _runner = new CutsceneCommandRunner(this, actor.NativeScriptState);
        _runner.Start(_database.Commands);
        PublishCursor();
    }

    internal bool TryInteractNpc(NpcCharacter npc)
    {
        if (HasState || _actor is not { Grounded: true } actor || !ReferenceEquals(npc, actor.Npc))
            return false;
        _buttonPending = true;
        actor.SetInteractionEnabled(false);
        return true;
    }

    internal void UpdateActor(TingleRoomEntity actor)
    {
        if (!ReferenceEquals(actor, _actor)) return;
        if (_runner is null) InitializeActor(actor);
        _runner!.AdvanceFrame();
        PublishCursor();
        actor.SetInteractionEnabled(!HasState);
    }

    private void PublishCursor()
    {
        if (_runner is not { Active: true } runner || _actor is null) return;
        var native = _actor.NativeScriptState;
        native.SetWord(0x58, NativeScriptCursor);
        if (runner.ActiveSingleReturnInstruction is int instruction)
            native.SetWord(0x75, _database.ScriptCursor(instruction));
    }

    public void Cancel()
    {
        _secretGeneration++;
        _secretPending = false;
        _buttonPending = false;
        _returnSecret = null;
        if (GodotObject.IsInstanceValid(_upgradeGlow)) _upgradeGlow!.Cancel();
        _upgradeGlow = null;
        EventResources.ScriptInput.Cancel();
        _runner?.Clear();
        _runner = null;
        if (GodotObject.IsInstanceValid(_actor)) _actor!.SetInteractionEnabled(true);
    }

    public override bool HasActorBinding(CutsceneActorId actor) => actor.Value == "Tingle";
    public override bool TryConsumeActorButton(CutsceneActorId actor)
    {
        if (!HasActorBinding(actor)) throw UnsupportedCommand($"consume button for {actor}");
        if (!_buttonPending) return false;
        _buttonPending = false;
        return true;
    }

    public override int ReadMemory(string binding)
    {
        if (binding.StartsWith("Global:", StringComparison.Ordinal))
            return Context.Rooms.SaveData.HasGlobalFlag(int.Parse(binding.AsSpan(7))) ? 1 : 0;
        if (binding.StartsWith("Treasure:", StringComparison.Ordinal))
            return Context.Inventory.HasTreasure(Convert.ToInt32(binding[9..], 16)) ? 1 : 0;
        return binding switch
        {
            "Interaction.var3d" => RequireActor().NativeScriptState[0x7d],
            "wSelectedTextOption" => EventResources.RequireDialogueChoice("Tingle prompt closed without a choice."),
            "wTextInputResult" => Context.Entities.RuntimeState.ReadField("wTextInputResult"),
            _ => throw UnsupportedCommand($"read memory '{binding}'")
        };
    }

    public override void WriteMemory(string binding, int value)
    {
        var memory = Context.Entities.RuntimeState;
        switch (binding)
        {
            case "w1Companion.var03": memory.SetWramByte(0xd103, (byte)value); break;
            case "w1Companion.state":
                memory.SpecialObjectSlotState = (byte)value;
                EventResources.ScriptInput.Relinquish(); // departure owns the surviving mask.
                break;
            default: throw UnsupportedCommand($"write memory '{binding}'");
        }
    }

    public override void WriteObjectByte(string actor, int address, int value)
    {
        if (actor != "Tingle" || address != 0x7f)
            throw UnsupportedCommand($"write object byte {actor}:${address:x2}");
        RequireActor().NativeScriptState[address] = value;
    }

    public override void SetActorAnimation(string actor, int animation, string encodedAnimation)
    {
        if (actor != "Tingle" || animation != 3 || encodedAnimation != "native")
            throw UnsupportedCommand($"set Tingle animation ${animation:x2}");
        RequireActor().ApplyKoolooAnimation();
    }

    public override void ShowText(int textId, string message)
    {
        if (textId is 0x1e00 or 0x1e01 or 0x1e06 or 0x1e09)
            Context.ShowChoiceDialogue(message, textboxFlags: textId == 0x1e09 ? 0 : DialogueBox.NonExitableFlag,
                sourceTextId: textId);
        else
        {
            if (textId == 0x1e0f)
                message = message.Replace("\\secret1", _returnSecret ?? throw UnsupportedCommand("display a return secret before generating it"), StringComparison.Ordinal);
            Context.ShowDialogue(message, sourceTextId: textId);
        }
    }

    public override void RunNativeHandler(string handler)
    {
        switch (handler)
        {
            case "tingle_createGlowAroundLink":
                _upgradeGlow = (TimedSparkleRoomEntity?)Context.Entities.TryCreateInteraction(
                    new TimedSparkleSpawn(Context.Player.Position.Floor(),
                        _database.Record.UpgradeGlowWait, _database.UpgradeGlowVisual));
                return;
            case "refillSeedSatchel":
                Context.Inventory.RefillSeedSatchel();
                return;
        }
        if (handler.StartsWith("AskSecret:", StringComparison.Ordinal))
        {
            int index = Convert.ToInt32(handler[10..], 16);
            _secretPending = true;
            Context.Entities.RuntimeState.SetField("wTextInputResult", 1);
            int generation = _secretGeneration;
            if (OpenSecretMenu is null || !OpenSecretMenu(index, valid =>
            {
                if (generation != _secretGeneration) return;
                Context.Entities.RuntimeState.SetField("wTextInputResult", (byte)(valid ? 0 : 1));
                _secretPending = false;
            })) throw UnsupportedCommand($"open Tingle secret menu ${index:x2}");
            return;
        }
        if (handler.StartsWith("GenerateSecret:", StringComparison.Ordinal))
        {
            int index = Convert.ToInt32(handler[15..], 16);
            _returnSecret = LinkedGameNpcDatabase.For(AgesGameContent.AssetRoot).GenerateSecret(index, Context.Rooms.SaveData);
            return;
        }
        throw UnsupportedCommand($"run '{handler}'");
    }

    private TingleRoomEntity RequireActor() => _actor ?? throw UnsupportedCommand("access retired Tingle");

    // Validation may stage a source address without manufacturing a parallel
    // stage/counter state machine. Production always starts at the entry.
    internal CutsceneCommandRunner Runner => _runner ?? throw new InvalidOperationException("Tingle has no running script.");
}

internal enum TingleEventStage
{
    Inactive, Script, ItemChecked, FriendPrompt, FriendAcceptedText, ChartReward, PostChartText,
    EndText, KoolooText, PostChartWait, RickyDepartureState, SatchelPrompt, UpgradeAcceptedText,
    UpgradeAnnouncement, UpgradeGlowWait, UpgradeReward, PostgamePrompt, SecretEntry, SecretWait
}

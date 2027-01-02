
namespace Oracles;

/// <summary>Runs imported commands in one update until a handler yields or ends the script.</summary>
internal sealed class CutsceneCommandRunner(ICutsceneCommandHost host, NativeInteractionState? nativeState = null)
{
    private IReadOnlyList<CutsceneCommand> _commands = Array.Empty<CutsceneCommand>();
    private readonly Dictionary<(CutsceneActorId Actor, int Address), int> _objectBytes = new();
    private readonly Dictionary<CutsceneActorId, int> _speeds = new();
    private readonly Dictionary<CutsceneActorId, int> _angles = new();
    private readonly Stack<int> _returns = new();
    private CutsceneActorId? _genericNpcActor;
    private int _instruction;
    private int _commandUpdates;
    private int _scriptUpdates;
    private int _nextInstruction = -1;
    private CutsceneActorId? _jumpActor;
    private Vector2 _startPosition;
    private Vector2 _startPosition2;
    private int _zFixed;
    private int _speedZ;
    private bool _nativeCounterPending;
    private int _nativeCounter1;

    public bool Active { get; private set; }
    private int _counter;
    private int NativeCounterAddress => CurrentCommand is CutsceneWaitCommand ? 0x46 :
        CurrentCommand is CutsceneMoveCommand or CutsceneApplySpeedCommand ? 0x47 : 0;
    public int Counter
    {
        get => nativeState is not null && NativeCounterAddress != 0 ? nativeState[NativeCounterAddress] : _counter;
        private set { if (nativeState is not null && NativeCounterAddress != 0) nativeState[NativeCounterAddress] = value; else _counter = value; }
    }
    // native handlers and waits share counter1. Active motion owns counter2.
    internal int NativeCounter1
    {
        get => nativeState?[0x46] ?? (UsesCommandCounter1 ? Counter : _nativeCounter1);
        set
        {
            if (value is < 0 or > 0xff) throw new ArgumentOutOfRangeException(nameof(value));
            if (nativeState is not null) nativeState[0x46] = value;
            else if (UsesCommandCounter1) SetCounter(value);
            else _nativeCounter1 = value;
        }
    }
    private bool UsesCommandCounter1 => _nativeCounterPending ||
        _commandUpdates > 0 && CurrentCommand is CutsceneWaitCommand;
    public int ZFixed => _zFixed;
    public int CurrentCommandUpdates => _commandUpdates;
    public int Instruction => _instruction;
    // Expose an outstanding one-level call only; the native interpreter
    // stores a single return word and leaves stale bytes after returning.
    internal int? ActiveSingleReturnInstruction => Active && _returns.Count == 1 ? _returns.Peek() : null;
    public CutsceneCommand? CurrentCommand =>
        Active && _instruction < _commands.Count ? _commands[_instruction] : null;

    public int ActorSpeed(CutsceneActorId actor) =>
        nativeState?[0x50] ?? (_speeds.TryGetValue(actor, out int speed) ? speed : 0);
    internal int ActorObjectByte(CutsceneActorId actor, int address) =>
        nativeState?[address] ?? _objectBytes.GetValueOrDefault((actor, address));

    internal void SetNativeActorSpeed(CutsceneActorId actor,int speed)
    {
        if(speed is <0 or >0xff)throw new ArgumentOutOfRangeException(nameof(speed));
        if (nativeState is not null) nativeState[0x50] = speed;
        else _speeds[actor] = speed;
    }
    internal int ActorAngle(CutsceneActorId actor) =>
        nativeState?[0x49] ?? (_angles.TryGetValue(actor, out int angle) ? angle : 0);

    internal void SetNativeActorAngle(CutsceneActorId actor, int angle)
    { if (nativeState is not null) nativeState[0x49] = angle; else _angles[actor] = angle & 0xff; }

    // on the final movement update the runner has already advanced, so native tails must see zero.
    public int MovementCounter(CutsceneActorId actor) =>
        _commandUpdates > 0 && (CurrentCommand switch
        {
            CutsceneMoveCommand move => move.ActorId == actor,
            CutsceneApplySpeedCommand move => move.ActorId == actor,
            _ => false
        }) ? Counter : 0;

    /// <summary>Set initial speed and angle immediately after <see cref="Start"/>.</summary>
    public void SetInitialMotionRegisters(CutsceneActorId actor, int speed, int angle)
    {
        if (!Active || _scriptUpdates != 0)
        {
            throw new InvalidOperationException(
                "Initial cutscene motion registers must be set before the first script update.");
        }
        SetNativeActorSpeed(actor, speed);
        SetNativeActorAngle(actor, angle);
    }

    /// <summary>Resets both native counters on replacement, as in bank0.interactionSetScript.</summary>
    public void Start(
        IReadOnlyList<CutsceneCommand> commands,
        int firstCommand = 0)
    {
        if (commands.Count == 0)
            throw new InvalidOperationException("A cutscene command stream cannot be empty.");
        if (firstCommand < 0 || firstCommand >= commands.Count)
        {
            throw new ArgumentOutOfRangeException(
                nameof(firstCommand),
                firstCommand,
                "The first cutscene command must be inside the command stream.");
        }
        for (int index = 0; index < commands.Count; index++)
        {
            if (commands[index].Source.CommandIndex != index)
            {
                throw new InvalidOperationException(
                    $"Cutscene command index mismatch at row {index}: " +
                    $"{commands[index].Source}.");
            }
            int target = commands[index] switch
            {
                CutsceneMemoryBranchCommand branch => branch.TargetCommand,
                CutsceneObjectByteBranchCommand branch => branch.TargetCommand,
                CutsceneMemoryBranchYieldOnMissCommand branch =>
                    branch.TargetCommand,
                CutsceneRoomFlagBranchCommand branch => branch.TargetCommand,
                CutsceneTradeItemBranchCommand branch => branch.TargetCommand,
                CutsceneTextOptionBranchCommand branch => branch.TargetCommand,
                CutsceneBranchCommand branch => branch.TargetCommand,
                CutsceneBranchYieldCommand branch => branch.TargetCommand,
                CutsceneCallCommand call => call.TargetCommand,
                _ => -1
            };
            if (commands[index] is CutsceneObjectByteBranchCommand or CutsceneMemoryBranchCommand or
                    CutsceneMemoryBranchYieldOnMissCommand or
                    CutsceneRoomFlagBranchCommand or
                    CutsceneTradeItemBranchCommand or
                    CutsceneTextOptionBranchCommand or
                    CutsceneBranchCommand or CutsceneBranchYieldCommand or CutsceneCallCommand &&
                (target < 0 || target >= commands.Count))
            {
                throw new InvalidOperationException(
                    $"Cutscene branch target {target} is outside the command stream at " +
                    $"{commands[index].Source}.");
            }
            if (commands[index] is CutsceneMemoryJumpTableCommand jumpTable)
            {
                foreach (int jumpTarget in jumpTable.TargetCommands)
                {
                    if (jumpTarget < 0 || jumpTarget >= commands.Count)
                    {
                        throw new InvalidOperationException(
                            $"Cutscene jump-table target {jumpTarget} is outside the " +
                            $"command stream at {commands[index].Source}.");
                    }
                }
            }

            foreach (CutsceneActorId actor in CutsceneCommandSchema.Actors(
                commands[index]))
            {
                host.SetActiveCommandSource(commands[index].Source);
                if (!host.HasActorBinding(actor))
                {
                    throw new InvalidOperationException(
                        $"Cutscene actor binding '{actor}' is not registered at " +
                        $"{commands[index].Source}.");
                }
            }
        }

        _genericNpcActor = null;
        _commands = commands;
        _objectBytes.Clear();
        _speeds.Clear();
        _angles.Clear();
        _returns.Clear();
        _instruction = firstCommand;
        _commandUpdates = 0;
        _scriptUpdates = 0;
        _nextInstruction = -1;
        _jumpActor = null;
        _zFixed = 0;
        _speedZ = 0;
        _startPosition = Vector2.Zero;
        _startPosition2 = Vector2.Zero;
        if (nativeState is not null) { nativeState[0x46] = 0; nativeState[0x47] = 0; }
        Counter = 0;
        _nativeCounterPending = false;
        _nativeCounter1 = 0;
        Active = true;
    }

    /// <summary>
    /// Blocked hosts freeze counters. Block retries this command, while Yield resumes at the selected next
    /// instruction.
    /// </summary>
    public void AdvanceFrame()
    {
        if (!Active || host.ScriptExecutionBlocked)
            return;

        if (nativeState is not null)
        {
            // interactionRunScript tests counter1 before counter2, including simultaneous
            // writes from asm15 and a delay. Movement commands consume their own counter2.
            if (!_nativeCounterPending && NativeCounter1 != 0 && --NativeCounter1 != 0) return;
            const int counter2 = 0x47, speed = 0x50, angle = 0x49;
            if (nativeState[counter2] != 0 && (_commandUpdates == 0 || NativeCounterAddress != counter2))
            {
                if (--nativeState[counter2] != 0)
                    host.MoveActorAtSpeed("Self", nativeState[speed], nativeState[angle]);
                return;
            }
        }
        else if (_nativeCounter1 != 0 && --_nativeCounter1 != 0) return;

        if (_nativeCounterPending)
        {
            if (Counter != 0) SetCounter(Counter - 1);
            if (Counter != 0) return;
            _nativeCounterPending = false;
        }

        _scriptUpdates++;
        int dispatches = 0;
        while (Active)
        {
            if (_instruction >= _commands.Count)
            {
                throw new InvalidOperationException(
                    "Cutscene command stream reached EOF without scriptend.");
            }
            if (++dispatches > _commands.Count + 1)
            {
                throw new InvalidOperationException(
                    $"Cutscene command dispatch did not yield near {_commands[_instruction].Source}.");
            }

            CutsceneCommand command = _commands[_instruction];
            host.SetActiveCommandSource(command.Source);
            if (_commandUpdates == 0)
                Trace(command, CutsceneCommandTracePhase.Started);
            _nextInstruction = -1;
            CommandResult result = Execute(command);
            CutsceneCommandSchema.ValidateResult(command, result);
            Trace(command, result == CommandResult.Block
                ? CutsceneCommandTracePhase.Updated
                : CutsceneCommandTracePhase.Completed);

            if (result == CommandResult.Block)
            {
                _commandUpdates++;
                return;
            }

            _instruction = _nextInstruction >= 0
                ? _nextInstruction
                : _instruction + 1;
            _commandUpdates = 0;
            if (result == CommandResult.Yield || result == CommandResult.End)
                return;
        }
    }

    public void Clear()
    {
        _commands = Array.Empty<CutsceneCommand>();
        _objectBytes.Clear();
        _speeds.Clear();
        _angles.Clear();
        _returns.Clear();
        _instruction = 0;
        _commandUpdates = 0;
        _scriptUpdates = 0;
        _nextInstruction = -1;
        _jumpActor = null;
        _zFixed = 0;
        _speedZ = 0;
        _startPosition = Vector2.Zero;
        _startPosition2 = Vector2.Zero;
        Counter = 0;
        _nativeCounterPending = false;
        _nativeCounter1 = 0;
        Active = false;
        host.SetActiveCommandSource(null);
    }

    // native helpers may write counter1 before yielding. Only eligible, text-free updates count down.
    internal void WaitForNativeCounter(int frames)
    {
        if (frames <= 0) throw new ArgumentOutOfRangeException(nameof(frames));
        SetCounter(frames);
        _nativeCounterPending = true;
    }

    private CommandResult Execute(CutsceneCommand command)
    {
        switch (command)
        {
            case CutsceneSetTextIdCommand text:
                host.SetActorTextId(text.Actor, text.TextId, text.Message);
                return CommandResult.Continue; // scripting.s:scriptCmd_setTextID ends with SCF.

            case CutsceneDisableInputCommand:
                host.SetInputEnabled(enabled: false);
                return CommandResult.Continue;

            case CutsceneDisableMenuCommand:
                host.SetMenuEnabled(enabled: false);
                return CommandResult.Continue;

            case CutsceneEnableMenuCommand:
                host.SetMenuEnabled(enabled: true);
                return CommandResult.Continue;

            case CutsceneSetDisabledObjectsCommand disabledObjects:
                host.SetDisabledObjects(disabledObjects.Value);
                return CommandResult.Yield;

            case CutsceneSetDisabledObjectsContinueCommand disabledObjects:
                host.SetDisabledObjects(disabledObjects.Value);
                return CommandResult.Continue;

            case CutsceneSetCounterCommand counter:
                SetCounter(counter.Frames);
                return CommandResult.Continue;

            case CutsceneWaitPreloadedCounterCommand preloaded:
                if (Counter <= 0)
                {
                    throw new InvalidOperationException(
                        $"{preloaded.Source} cannot decrement an empty preloaded counter.");
                }
                SetCounter(Counter - 1);
                return Counter == 0 ? CommandResult.Continue : CommandResult.Block;

            case CutsceneWaitCommand wait:
                if (_commandUpdates == 0)
                {
                    SetCounter(wait.Frames);
                    return CommandResult.Block;
                }
                if (Counter != 0) SetCounter(Counter - 1);
                return Counter == 0 ? CommandResult.Continue : CommandResult.Block;

            case CutsceneWaitFramesCommand wait:
                if (_commandUpdates == 0)
                    SetCounter(wait.Frames);
                SetCounter(Counter - 1);
                return Counter == 0 ? CommandResult.Yield : CommandResult.Block;

            case CutsceneShowTextCommand text:
                host.ShowText(
                    text.TextId,
                    text.Message,
                    text.TextboxPosition);
                Observe(command, "Dialogue", value: text.TextId);
                return CommandResult.Yield;

            case CutsceneEnterGenericNpcCommand transfer:
                // the shared ROM routine retains the calling interaction in D.
                host.EnterGenericNpc(transfer.Actor);
                _genericNpcActor = transfer.ActorId;
                _commands = CutsceneCommandCatalog.Load(CutsceneCommandCatalog.GenericNpcPath);
                _nextInstruction = 0;
                return CommandResult.Yield;

            case CutsceneShowLoadedTextCommand:
                host.ShowLoadedText();
                Observe(command, "Dialogue:Loaded");
                return CommandResult.Yield;

            case CutsceneCheckTextCommand:
                // scripting.s:scriptCmd_waitForText advances without carry,
                // so the first text-free update still yields.
                return host.DialogueOpen
                    ? CommandResult.Block
                    : CommandResult.Yield;

            case CutsceneDialogueCommand text:
                if (_commandUpdates == 0)
                {
                    host.ShowText(text.TextId, text.Message);
                    Observe(command, "Dialogue", value: text.TextId);
                    return CommandResult.Block;
                }
                return CommandResult.Yield;

            case CutsceneShowTextVariantsCommand text:
                host.ShowText(
                    host.IsLinkedGame ? text.LinkedTextId : text.StandardTextId,
                    host.IsLinkedGame ? text.LinkedMessage : text.StandardMessage);
                // _scriptCmd_asmRetFunc sets carry; unlike opcode $9f,
                // ASM text helpers keep dispatching (e.g. preload wait1).
                return text is CutsceneShowTextVariantsContinueCommand ? CommandResult.Continue : CommandResult.Yield;

            case CutsceneGateCommand gate:
                return host.GateOpen(gate.Gate)
                    ? CommandResult.Yield
                    : CommandResult.Block;
            case CutsceneGateContinueCommand gate:
                return host.GateOpen(gate.Gate) ? CommandResult.Continue : CommandResult.Block;

            case CutsceneCheckRupeeDisplayCommand:
                return host.GateOpen("RupeeDisplayUpdated")
                    ? CommandResult.Continue
                    : CommandResult.Block;

            case CutsceneCheckFlagSetCommand gate:
                return (host.ReadWramByte(gate.Flag.Address) & gate.Flag.Mask) != 0
                    ? CommandResult.Continue
                    : CommandResult.Block;

            case CutsceneMemoryGateCommand gate:
                return host.MemoryEquals(gate.Binding, gate.Value)
                    ? CommandResult.Yield
                    : CommandResult.Block;

            case CutsceneMemoryBranchCommand branch:
                if (host.MemoryEquals(branch.Binding, branch.Value))
                    _nextInstruction = branch.TargetCommand;
                return branch is CutsceneMemoryBranchYieldCommand ? CommandResult.Yield : CommandResult.Continue;

            case CutsceneMemoryBranchYieldOnMissCommand branch:
                if (host.MemoryEquals(branch.Binding, branch.Value))
                {
                    _nextInstruction = branch.TargetCommand;
                    return CommandResult.Continue;
                }
                return CommandResult.Yield;

            case CutsceneMemoryJumpTableCommand jumpTable:
                int jumpIndex = host.ReadMemory(jumpTable.Binding);
                if (jumpIndex < 0 || jumpIndex >= jumpTable.TargetCommands.Count)
                {
                    throw new InvalidOperationException(
                        $"{jumpTable.Source} read out-of-range jump-table index " +
                        $"${jumpIndex:x2} from '{jumpTable.Binding}'.");
                }
                _nextInstruction = jumpTable.TargetCommands[jumpIndex];
                return jumpTable is CutsceneMemoryJumpTableYieldCommand
                    ? CommandResult.Yield : CommandResult.Continue;

            case CutsceneStopIfRoomFlagCommand stop:
                if (!host.RoomFlagSet(stop.Flag)) return CommandResult.Continue;
                host.ScriptEnded();
                Active = false;
                return CommandResult.End;

            case CutsceneRoomFlagBranchCommand branch:
                if (host.RoomFlagSet(branch.Flag))
                    _nextInstruction = branch.TargetCommand;
                return CommandResult.Continue;

            case CutsceneTradeItemBranchCommand branch:
                int? heldItem = host.ObtainedTradeItem;
                if (heldItem == branch.Value)
                    _nextInstruction = branch.TargetCommand;
                // $c8 compares the operand against the held item. Only an unsigned
                // borrow carries into the next command. A taken jump clears carry.
                return heldItem > branch.Value ? CommandResult.Continue : CommandResult.Yield;

            case CutsceneTextOptionBranchCommand branch:
                if (host.TextOptionEquals(branch.Value))
                    _nextInstruction = branch.TargetCommand;
                return CommandResult.Continue;

            case CutsceneBranchCommand branch:
                _nextInstruction = branch.TargetCommand;
                return CommandResult.Continue;

            case CutsceneBranchYieldCommand branch:
                // Ages scriptCmd_jump relocates an in-buffer target, leaving
                // carry clear; interactionRunScript resumes next update.
                _nextInstruction = branch.TargetCommand;
                return CommandResult.Yield;

            case CutsceneCallCommand call:
                _returns.Push(_instruction + 1);
                _nextInstruction = call.TargetCommand;
                return CommandResult.Yield;

            case CutsceneReturnCommand returned:
                if (!_returns.TryPop(out int returnInstruction))
                {
                    throw new InvalidOperationException(
                        $"Cutscene return stack is empty at {returned.Source}.");
                }
                _nextInstruction = returnInstruction;
                return CommandResult.Yield;

            case CutsceneSetAnimationCommand animation:
                host.SetActorAnimation(
                    animation.Actor, animation.Animation, animation.EncodedAnimation);
                Observe(command, "ActorAnimation", animation.ActorId, animation.Animation);
                return CommandResult.Yield;

            case CutsceneSetAnimationContinueCommand animation:
                host.SetActorAnimation(
                    animation.Actor, animation.Animation, animation.EncodedAnimation);
                Observe(command, "ActorAnimation", animation.ActorId, animation.Animation);
                return CommandResult.Continue;

            case CutsceneSetCollisionRadiiCommand collision:
                host.SetActorCollisionRadii(
                    collision.Actor, collision.RadiusY, collision.RadiusX);
                return CommandResult.Yield;

            case CutsceneMakeAButtonSensitiveCommand button:
                return host.TryRegisterActorButton(button.Actor, replace: false) ? CommandResult.Continue : CommandResult.Block;

            case CutsceneInitCollisionsCommand collisions:
                string owner = _genericNpcActor?.Value ?? collisions.Actor;
                host.InitializeActorCollisionRadii(owner);
                return host.TryRegisterActorButton(owner, replace: true) ? CommandResult.Continue : CommandResult.Block;

            case CutsceneCheckAButtonCommand button:
                if (!host.TryConsumeActorButton(_genericNpcActor ?? button.ActorId))
                    return CommandResult.Block;
                // scriptCmd_checkAButton clears the actor latch, writes the
                // active Link object's protection, then advances the script.
                host.OnNativeActorButtonConsumed();
                return CommandResult.Continue;

            case CutsceneSetSpeedCommand speed:
                SetNativeActorSpeed(speed.ActorId, speed.Speed);
                return CommandResult.Yield;

            case CutsceneSetAngleCommand angle:
                SetNativeActorAngle(angle.ActorId, angle.Angle);
                return CommandResult.Yield;

            case CutsceneSetAngleAndAnimationCommand turn:
                // scriptCmd_setAngleAndExtra sets both fields before returning carry.
                SetNativeActorAngle(turn.ActorId, turn.Angle);
                int direction = ((turn.Angle + 4) & 0x18) >> 3;
                host.SetActorAnimation(turn.Actor, direction, turn.EncodedAnimation);
                Observe(command, "ActorAnimation", turn.ActorId, direction);
                return CommandResult.Continue;

            case CutsceneSetCoordinatesCommand coordinates:
                host.SetActorCoordinates(coordinates.Actor, coordinates.Y, coordinates.X);
                return CommandResult.Yield;

            case CutsceneApplySpeedCommand movement:
                if (_commandUpdates == 0)
                {
                    RequireRegister(_speeds, movement.Actor, "speed", movement.Source);
                    RequireRegister(_angles, movement.Actor, "angle", movement.Source);
                    SetCounter(movement.Counter);
                    return CommandResult.Block;
                }
                SetCounter(Counter - 1);
                if (Counter != 0)
                {
                    host.MoveActorAtSpeed(
                        movement.Actor,
                        ActorSpeed(movement.ActorId),
                        ActorAngle(movement.ActorId));
                    return CommandResult.Block;
                }
                return CommandResult.Yield;

            case CutsceneMoveCommand movement:
                if (_commandUpdates == 0)
                {
                    RequireRegister(_speeds, movement.Actor, "speed", movement.Source);
                    SetNativeActorAngle(movement.ActorId, movement.Angle);
                    host.SetActorMovementAnimation(
                        movement.Actor, movement.Angle, movement.EncodedAnimation);
                    SetCounter(movement.Counter);
                    return CommandResult.Block;
                }
                SetCounter(Counter - 1);
                if (Counter != 0)
                {
                    host.MoveActorAtSpeed(
                        movement.Actor,
                        ActorSpeed(movement.ActorId),
                        movement.Angle);
                    return CommandResult.Block;
                }
                return CommandResult.Yield;

            case CutsceneJumpCommand jump:
                // callscript itself returns without running the destination.
                if (_commandUpdates == 0)
                    return CommandResult.Block;
                if (_commandUpdates == 1)
                {
                    _jumpActor = jump.Actor;
                    _zFixed = 0;
                    _speedZ = jump.InitialSpeedZ;
                    host.PlaySound(jump.Sound);
                }
                else if (_jumpActor != jump.Actor)
                {
                    throw new InvalidOperationException(
                        $"{jump.Source} changed jump actors while airborne.");
                }

                bool landed = OracleObjectMath.UpdateSpeedZ(
                    ref _zFixed, ref _speedZ, jump.Gravity);
                host.SetActorZ(jump.Actor, _zFixed);
                if (!landed)
                    return CommandResult.Block;

                _jumpActor = null;
                return CommandResult.Yield;

            case CutsceneGetRandomBitsCommand random:
                // scriptCmd_getRandomBits ($93) ends with AND, clearing carry even for a zero result.
                int bits = host.ScriptRandom.Next().Value & random.Mask;
                if (nativeState is null) _objectBytes[(random.Actor, random.Address)] = bits;
                host.WriteObjectByte(random.Actor, random.Address, bits);
                return CommandResult.Yield;

            case CutsceneAddObjectByteCommand add:
                // scriptCmd_addinteractionByte ends with SCF; the result
                // wraps to one byte without installing a wait counter.
                int sum = (ActorObjectByte(add.ActorId, add.Address) + add.Value) & 0xff;
                if (nativeState is null) _objectBytes[(add.ActorId, add.Address)] = sum;
                host.WriteObjectByte(add.Actor, add.Address, sum);
                return CommandResult.Continue;

            case CutsceneObjectByteBranchCommand branch:
                if (ActorObjectByte(branch.ActorId, branch.Address) == branch.Value)
                    _nextInstruction = branch.TargetCommand;
                return CommandResult.Continue;

            case CutsceneWriteObjectByteCommand write:
                if (nativeState is null) _objectBytes[(write.Actor, write.Address)] = write.Value;
                host.WriteObjectByte(write.Actor, write.Address, write.Value);
                SetCounter(write.Value);
                return CommandResult.Yield;

            case CutsceneWriteMemoryCommand write:
                host.WriteMemory(write.Binding, write.Value);
                Observe(command, $"Memory:{write.Binding}", value: write.Value);
                return CommandResult.Continue;

            case CutsceneSpawnItemCommand item:
                host.SpawnItem(item);
                Observe(command, "SpawnItem", value: item.TreasureId);
                return CommandResult.Yield;

            case CutsceneGiveItemCommand item:
                if (host.TrySpawnScriptTreasure(item))
                {
                    if (nativeState is null) WaitForNativeCounter(CutsceneGiveItemCommand.SuccessDelay);
                    else NativeCounter1 = CutsceneGiveItemCommand.SuccessDelay;
                    Observe(command, "Treasure", value: item.TreasureId);
                }
                return CommandResult.Yield;

            case CutscenePlaySoundCommand sound:
                host.PlaySound(sound.Sound);
                Observe(command, "Sound", value: sound.Sound);
                return CommandResult.Yield;

            // asm15 returns through _scriptCmd_asmRetFunc with carry set.
            case CutscenePlaySoundContinueCommand sound:
                host.PlaySound(sound.Sound);
                Observe(command, "Sound", value: sound.Sound);
                return CommandResult.Continue;

            case CutsceneSetMusicCommand music:
                host.SetMusic(music.Music);
                Observe(command, "Music", value: music.Music);
                return CommandResult.Yield;

            case CutsceneFlickerCommand flicker:
                (CutsceneActorId Actor, int Address) key =
                    (flicker.Actor, flicker.CounterAddress);
                int value = nativeState?[flicker.CounterAddress] ?? 0;
                if (nativeState is null && !_objectBytes.TryGetValue(key, out value))
                {
                    throw new InvalidOperationException(
                        $"{flicker.Source} reads unset object byte ${flicker.CounterAddress:x2} " +
                        $"for actor '{flicker.Actor}'.");
                }
                host.SetActorVisible(
                    flicker.Actor,
                    (host.FrameCounter & flicker.FrameMask) != 0);
                value--;
                if (nativeState is not null) nativeState[flicker.CounterAddress] = value;
                else _objectBytes[key] = value;
                SetCounter(value);
                return value == 0 ? CommandResult.Continue : CommandResult.Block;

            case CutsceneTranslateCommand movement:
                if (_commandUpdates == 0)
                {
                    _startPosition = host.GetActorPosition(movement.Actor);
                    if (movement.Animation >= 0 && movement.SetAnimationOnStart)
                    {
                        host.SetActorAnimation(
                            movement.Actor, movement.Animation, string.Empty);
                    }
                }
                int elapsed = _commandUpdates + 1;
                host.SetActorPosition(
                    movement.Actor,
                    _startPosition + movement.Delta * elapsed / movement.Frames,
                    movement.Delta,
                    movement.Delta / movement.Frames);
                Observe(
                    command,
                    "ActorPosition",
                    movement.ActorId,
                    position: host.GetActorPosition(movement.ActorId));
                if (elapsed < movement.Frames)
                    return CommandResult.Block;
                host.CompleteActorTranslation(movement.ActorId);
                Observe(command, "ActorTranslationCompleted", movement.ActorId);
                return CommandResult.Yield;

            case CutsceneParallelTranslateCommand movement:
                if (_commandUpdates == 0)
                {
                    _startPosition = host.GetActorPosition(movement.Actor);
                    _startPosition2 = host.GetActorPosition(movement.Actor2);
                }
                int parallelElapsed = _commandUpdates + 1;
                UpdateTranslatedActor(
                    movement.Actor,
                    _startPosition,
                    movement.Delta,
                    movement.Frames,
                    parallelElapsed);
                UpdateTranslatedActor(
                    movement.Actor2,
                    _startPosition2,
                    movement.Delta2,
                    movement.Frames2,
                    parallelElapsed);
                Observe(
                    command,
                    "ActorPosition",
                    movement.ActorId,
                    position: host.GetActorPosition(movement.ActorId));
                Observe(
                    command,
                    "ActorPosition",
                    movement.Actor2Id,
                    position: host.GetActorPosition(movement.Actor2Id));
                return parallelElapsed >= Math.Max(movement.Frames, movement.Frames2)
                    ? CommandResult.Yield
                    : CommandResult.Block;

            case CutsceneDeleteActorCommand deleted:
                host.DeleteActor(deleted.Actor);
                Active = false;
                return CommandResult.End;

            case CutsceneSetGlobalFlagCommand flag:
                host.SetGlobalFlag(flag.Flag);
                Observe(command, "GlobalFlag", value: flag.Flag);
                return CommandResult.Continue;

            case CutsceneSetTileAtCommand tile:
                return SetTile(command, tile.Position, tile.Tile);

            case CutsceneSetTileHereCommand tile:
                return SetTile(command, host.ScriptTilePosition, tile.Tile);

            case CutsceneOrRoomFlagCommand flag:
                host.OrRoomFlag(flag.Flag);
                Observe(command, "RoomFlag", value: flag.Flag);
                // scriptCmd_orRoomFlags returns with carry clear, so
                // interactionRunScript saves the pointer and yields here.
                return CommandResult.Yield;

            case CutsceneOrRoomFlagContinueCommand flag:
                host.OrRoomFlag(flag.Flag);
                Observe(command, "RoomFlag", value: flag.Flag);
                return CommandResult.Continue;

            case CutsceneNativeCommand native:
                host.RunNativeHandler(native.Handler);
                Observe(command, $"Native:{native.Handler}");
                return CommandResult.Continue;

            case CutsceneNativeYieldCommand native:
                host.RunNativeHandler(native.Handler);
                Observe(command, $"Native:{native.Handler}");
                return CommandResult.Yield;

            case CutsceneNativeBlockingCommand native:
                bool nativeComplete = host.UpdateNativeHandler(
                    native.Handler,
                    native.Actor,
                    _commandUpdates,
                    native.Frames,
                    native.Payload);
                Observe(
                    command,
                    $"Native:{native.Handler}",
                    native.Actor,
                    _commandUpdates + 1);
                return nativeComplete ? CommandResult.Yield : CommandResult.Block;

            case CutsceneEnableInputCommand:
                host.SetInputEnabled(enabled: true);
                return CommandResult.Continue;

            case CutsceneEndCommand:
                host.ScriptEnded();
                Active = false;
                return CommandResult.End;

            default:
                throw new InvalidOperationException(
                    $"Unsupported cutscene command {command.GetType().Name} at {command.Source}.");
        }
    }

    private CommandResult SetTile(CutsceneCommand command, byte position, byte tile)
    {
        // scriptCmd_setTileHere ($e8) joins $e7 after objectGetShortPosition. Both set carry on refusal.
        bool accepted = host.TrySetScriptTile(position, tile);
        Observe(command, accepted ? "SetTile" : "TileQueueFull", value: tile);
        return CommandResult.Continue;
    }

    private void SetCounter(int value)
    {
        if (value < 0)
            throw new InvalidOperationException("Cutscene command counter underflowed.");
        Counter = value;
    }

    private void RequireRegister(
        IReadOnlyDictionary<CutsceneActorId, int> registers,
        CutsceneActorId actor,
        string register,
        CutsceneCommandSource source)
    {
        if (nativeState is null && !registers.ContainsKey(actor))
        {
            throw new InvalidOperationException(
                $"{source} uses actor '{actor}' before setting its {register}.");
        }
    }

    private void UpdateTranslatedActor(
        CutsceneActorId actor,
        Vector2 start,
        Vector2 delta,
        int frames,
        int elapsed)
    {
        int clamped = Math.Min(elapsed, frames);
        host.SetActorPosition(
            actor,
            start + delta * clamped / frames,
            delta,
            elapsed <= frames ? delta / frames : Vector2.Zero);
        if (elapsed == frames)
            host.CompleteActorTranslation(actor);
    }

    private void Trace(CutsceneCommand command, CutsceneCommandTracePhase phase) =>
        host.TraceSink?.Record(new CutsceneCommandTraceEntry(
            _scriptUpdates,
            command.Source,
            phase,
            Counter,
            phase == CutsceneCommandTracePhase.Completed &&
                command is CutsceneObjectByteBranchCommand or CutsceneMemoryBranchCommand or
                    CutsceneMemoryBranchYieldOnMissCommand or
                    CutsceneMemoryJumpTableCommand or
                    CutsceneTradeItemBranchCommand or CutsceneBranchCommand or CutsceneBranchYieldCommand or
                    CutsceneCallCommand or CutsceneReturnCommand
                ? _nextInstruction >= 0 ? _nextInstruction : _instruction + 1
                : -1));

    private void Observe(
        CutsceneCommand command,
        string observation,
        CutsceneActorId? actor = null,
        int value = 0,
        Vector2 position = default) =>
        host.TraceSink?.RecordObservation(new CutsceneObservationTraceEntry(
            host.FrameCounter,
            command.Source.Script,
            observation,
            actor,
            value,
            position));
}

internal enum CutsceneCommandTracePhase
{
    Started,
    Updated,
    Completed
}

internal readonly record struct CutsceneCommandTraceEntry(
    int ScriptUpdate,
    CutsceneCommandSource Source,
    CutsceneCommandTracePhase Phase,
    int Counter,
    int NextCommandIndex);

internal enum CommandResult
{
    Block,
    Yield,
    Continue,
    End
}

internal readonly record struct CutsceneObservationTraceEntry(
    int Frame,
    string Event,
    string Observation,
    CutsceneActorId? Actor,
    int Value,
    Vector2 Position);

internal abstract record CutsceneCommand(CutsceneCommandSource Source);

internal readonly record struct CutsceneCommandSource(
    string Script,
    string Label,
    int CommandIndex,
    int SourceLine,
    string Opcode)
{
    public override string ToString() =>
        $"{Script}:{Label}[{CommandIndex}] line {SourceLine} ({Opcode})";
}

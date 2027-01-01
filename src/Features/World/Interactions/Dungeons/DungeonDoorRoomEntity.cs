
namespace Oracles;

/// <summary>
/// Shutters $1e:$04-$0b/$10-$17 read wActiveTriggers or the live enemy count. With incomplete enemy data,
/// keep the entry open for retreat without solving the room.
/// </summary>
internal sealed partial class DungeonDoorRoomEntity : DungeonMechanicRoomEntity,
    IFixedRoomEntity, IRoomEntityLifetime, IBossShutterState,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
    IAlwaysUpdateDuringScreenTransitionRoomEntity, INativeInteractionCounter2RoomEntity, INativeInteractionRoomEntity
{

    private readonly DungeonMechanicDatabaseRecord _record;
    private readonly OracleRoomData _room;
    private readonly DungeonPuzzleDatabase _data;
    private readonly Func<int> _roomEnemyCount;
    private readonly Func<int, bool> _triggerActive;
    private readonly Func<Vector2, Vector2> _worldToScreen;
    private readonly Func<long> _animationTick;
    private readonly Action<int> _playSound;
    private readonly Func<byte,byte,bool> _setTile;
    private readonly bool _enteredThroughThisDoor;
    private readonly bool _controlledByTrigger;
    private readonly bool _closeAfterEntry;
    private readonly bool _controlledByTorches;
    private readonly Func<int> _torchesLit;
    private readonly Action _flipEntryScratch;
    private readonly bool _enemyCompletionSupported;
    private readonly Action<bool>? _shutterSignal;
    private readonly Func<bool> _textActive;
    private readonly Func<IRoomEntity, bool> _isOutgoing;
    private readonly Func<bool> _paletteFadeActive;
    private DoorState _state;
    private int _counter;
    private int _angle;
    private int _speed;
    private Vector2 _precisePosition;
    private readonly OracleRuntimeState _movementMemory;
    private NativeInteractionState? _slot;
    // Enemy- and trigger-controlled shutters run through the common imported
    // command interpreter; the physical door animation still owns states 2/3.
    private CutsceneCommandRunner? _shutterScript;
    private Player? _shutterScriptPlayer;
    private Vector2I? _shutterRadii;
    private bool UsesShutterScript => _controlledByTrigger || _closeAfterEntry || _record.SubId is >= 8 and <= 0x0b && _enemyCompletionSupported;
    public bool NativeInitializationPending => !Finished && _state == DoorState.Initialize;

    public void BindNativeInteractionSlot(int slot)
    {
        _slot = new(_movementMemory, slot);
        // Parser allocation publishes $01; the door controller never sets bit7.
        _slot[0x40] = 1;
    }

    public void ReleaseNativeInteractionSlot()
    {
        if (!Finished) _slot?.Clear();
        _slot = null;
    }

    private void Finish()
    {
        // interactionDelete returns the physical page before the next
        // handler's allocation. Avoid clearing a successor on later retirement.
        if (Finished) return;
        _slot?.Clear();
        _counter2Alias = 0; // interactionDelete clears the physical script counter.
        Finished = true;
    }
    private byte _counter2Alias;
    internal byte Counter2Alias
    {
        get => UsesShutterScript && _slot is not null ? (byte)_slot[0x47] : _counter2Alias;
        private set
        {
            _counter2Alias = value;
            if (UsesShutterScript && _slot is not null) _slot[0x47] = value;
        }
    }
    public void WriteCounter2Alias(int value) => Counter2Alias = unchecked((byte)value);

    internal int SubId => _record.SubId;
    // doorController.s states 0/1/2/3 are allocation, script, opening and
    // closing. The managed script-step enum preserves the native owner.
    internal int NativeState => _state switch
    {
        DoorState.Initialize => 0,
        DoorState.ReadyToOpen or DoorState.OpeningInterleaved => 2,
        DoorState.ReadyToClose or DoorState.ClosingInterleaved => 3,
        _ => 1
    };
    internal int NativeSubstate => _state is DoorState.OpeningInterleaved or DoorState.ClosingInterleaved ? 1 : 0;
    internal int NativeCounter => NativeState == 1 && _shutterScript is { } script ? script.NativeCounter1 : _counter;
    internal int? NativeScriptCursor => _shutterScript is { Active: true } script
        ? _data.ShutterCursor(script.Instruction +
            (script.CurrentCommand is CutsceneWaitCommand && script.CurrentCommandUpdates != 0 ? 1 : 0)) : null;
    internal int? NativeScriptReturn => _shutterScript?.ActiveSingleReturnInstruction is int instruction
        ? _data.ShutterCursor(instruction) : null;
    internal int NativeAngle => _angle;
    internal int NativeSpeed => _speed;
    private Vector2I DoorCollisionRadii => _shutterRadii ??
        new(_data.DoorRadiusX(_record.SubId), _data.DoorRadiusY(_record.SubId));
    // setcollisionradii is the first admitted script command for every
    // shutter but subid0, which simply opens the tile and has no collision.
    internal Vector2I? NativeDoorCollisionRadii => UsesShutterScript ? _shutterRadii :
        _record.SubId != 0 && _state is not (DoorState.Initialize or DoorState.SetRadii) ? DoorCollisionRadii : null;
    // The trigger script uses the state-zero mask of the placed X parameter.
    // Other controller scripts never consume var3d; leave those bytes unscored.
    private int TriggerBit => _record.Parameter & 0x07;
    internal int? NativeTriggerMask => _controlledByTrigger && NativeState != 0 ? 1 << TriggerBit : null;
    internal Vector2 NativePosition => _precisePosition;

    internal int PackedPosition => _record.PackedPosition;
    internal bool EnteredThroughThisDoor => _enteredThroughThisDoor;
    internal bool EnemyCompletionSupported => _enemyCompletionSupported;
    // the native boss gate counts open shutters, not script commands left
    // to execute on an already closed, initialized non-entry shutter.
    public bool BossIntroReady => _record.SubId < 0x08 ||
        _room.IsSolid(Position) && _state != DoorState.Initialize;
    public bool Finished { get; private set; }
    public bool UpdatesDuringDialogue => _state == DoorState.Initialize;
    public bool UpdatesDuringRoomEntityFreeze => _state == DoorState.Initialize;

    internal DungeonDoorRoomEntity(
        OracleRuntimeState memory,
        DungeonMechanicDatabaseRecord record,
        OracleRoomData room,
        DungeonPuzzleDatabase data,
        Func<int> roomEnemyCount,
        Func<int, bool> triggerActive,
        Func<Vector2, Vector2> worldToScreen,
        Func<long> animationTick,
        Action<int> playSound,
        EnemyPlacementContext placementContext,
        bool enemyCompletionSupported,
        Func<byte,byte,bool> setTile,
        Action<bool>? shutterSignal = null,
        Func<bool>? textActive = null,
        Func<IRoomEntity, bool>? isOutgoing = null,
        Func<bool>? paletteFadeActive = null,
        Func<int>? torchesLit = null,
        Action? flipEntryScratch = null)
        : base(record, $"DungeonDoor_{record.SubId:x2}_{record.Order}", NativeObjectPool.Interaction)
    {
        _movementMemory = memory;
        if (record.Id != InteractionId.DoorController || record.SubId is not (0 or >= 0x04 and <= 0x0b or >= 0x10 and <= 0x17))
            throw new ArgumentOutOfRangeException(nameof(record));
        _record = record;
        if (record.SubId == 0) _angle = data.DoorAngle(record.SubId);
        _room = room;
        _data = data;
        _roomEnemyCount = roomEnemyCount;
        _triggerActive = triggerActive;
        _worldToScreen = worldToScreen;
        _animationTick = animationTick;
        _playSound = playSound;
        _setTile = setTile;
        _enteredThroughThisDoor = DungeonShutterEntry.Matches(
            placementContext,record.PackedPosition,(data.DoorAngle(record.SubId)>>1)&3);
        _controlledByTrigger = record.SubId is >= 4 and <= 0x07;
        _closeAfterEntry = record.SubId is >= 0x10 and <= 0x13;
        _controlledByTorches = record.SubId >= 0x14;
        _torchesLit = torchesLit ?? (_controlledByTorches
            ? throw new ArgumentException($"INTERAC$1e:${record.SubId:x2} requires its room's torch owner.",nameof(torchesLit))
            : () => 0);
        _flipEntryScratch = flipEntryScratch ?? (_closeAfterEntry
            ? throw new ArgumentException($"INTERAC$1e:${record.SubId:x2} requires shared wTmpcfc0 ownership.",nameof(flipEntryScratch))
            : () => { });
        _enemyCompletionSupported = _controlledByTrigger || enemyCompletionSupported;
        _shutterSignal = shutterSignal;
        _textActive = textActive ?? (() => false);
        _isOutgoing = isOutgoing ?? (_ => false);
        _paletteFadeActive = paletteFadeActive ?? (() => false);

        // The layout loader already restored the original tiles and applied
        // replaceShutterForLinkEntering before parsing this interaction.
        // State zero must preserve those tiles, including already-open doors.
        _precisePosition = Position;
    }

    public void UpdateDuringScreenTransition(RoomEntityFrame frame)
    {
        // scroll mode$08 dispatches only state0 (this object has no bit$80).
        // enabled$02 deletion precedes returnIfScrollMode01Unset. Incoming
        // state0 returns there; initialized outgoing objects await bulk clear.
        if (_state == DoorState.Initialize && _isOutgoing(this)) Finish();
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        // doorController.s runs during the latch ($01), but pauses every
        // state while the Switch Hook lifts, swaps and lowers ($02).
        if ((_movementMemory.ReadField("wScrollMode") & 1) == 0 || frame.SwitchHookState == 2) return;
        // native state2 checks wPaletteThread_mode before either substate.
        // Closing (state3) and script execution have no palette-thread gate.
        if (_state is DoorState.ReadyToOpen or DoorState.OpeningInterleaved &&
            _paletteFadeActive()) return;
        if (_state == DoorState.Initialize)
        {
            Counter2Alias = 0; // interactionSetScript clears both script counters.
            if (_room.GetTerrainInfo(Position).Collision == 0) _shutterSignal?.Invoke(true);
            if (UsesShutterScript)
            {
                _shutterScript = new(new ShutterScriptHost(this), _slot);
                _shutterScript.Start(_data.ShutterCommands, _data.ShutterEntry(SubId));
                _state = DoorState.RunImportedScript; // native script dispatch state 1
            }
            else _state = _record.SubId == 0 ? DoorState.SelectOpening : DoorState.SetRadii;
        }
        if (_shutterScript is not null && NativeState == 1)
        {
            AdvanceShutterScript(frame.Player);
            return;
        }
        // updateInteractions admits state0 even under text/disable masks.
        // interactionRunScript then checks death/text before any command.
        // Native animation states2/3 do not use that script gate.
        if (ScriptPaused(frame.Player) && _state is not (DoorState.ReadyToOpen or
            DoorState.OpeningInterleaved or DoorState.ReadyToClose or DoorState.ClosingInterleaved)) return;
        if (_state is not (DoorState.ReadyToOpen or DoorState.OpeningInterleaved or
            DoorState.ReadyToClose or DoorState.ClosingInterleaved or DoorState.SolveDelay or DoorState.TorchDelay) &&
            WaitForCounter2()) return;
        switch (_state)
        {
            case DoorState.SetRadii:
                // State0 falls through to the script's setcollisionradii.
                // Each subsequent command yields unless it returns carry.
                _state = DoorState.SetAngle;
                return;

            case DoorState.SetAngle:
                _angle = _data.DoorAngle(_record.SubId);
                _state = _controlledByTorches ? DoorState.SetSpeed : DoorState.InitialBranch;
                return;

            case DoorState.SetSpeed:
                _speed = _data.DoorTorchCount(_record.SubId);
                _state = DoorState.InitialBranch;
                return;

            case DoorState.InitialBranch:
                _state = _closeAfterEntry || _controlledByTorches ? DoorState.WaitingForLinkClear
                    : _enemyCompletionSupported && _roomEnemyCount() == 0
                        ? DoorState.SelectOpening : DoorState.CallLinkWait;
                return;

            case DoorState.CallLinkWait:
                _state = DoorState.WaitingForLinkClear;
                return;

            case DoorState.WaitingForLinkClear:
                if (OverlapsLink(frame.Player))
                    return;
                _state = DoorState.UpdateRespawn;
                return;

            case DoorState.UpdateRespawn:
                frame.Player.MoveLocalRespawnOffShutter(
                    _room, PackedPosition,(_data.DoorAngle(_record.SubId)>>1)&3);
                // asm15 continues to retscript, which yields to the caller.
                _state = _closeAfterEntry || _controlledByTorches ? DoorState.SelectClosing : DoorState.CheckEnemiesBeforeClose;
                return;

            case DoorState.CheckEnemiesBeforeClose:
                // without the room's complete enemy stream, closing the only
                // crossed route would strand Link behind a puzzle that cannot
                // be solved. Retain that one substituted floor tile for safe
                // backtracking; all non-entry shutters remain closed.
                if (!_enemyCompletionSupported)
                {
                    _state = DoorState.WaitingForEnemies;
                    return;
                }
                // the script checks the enemy count only after Link clears the
                // doorway. If it reached zero while the entry shutter was
                // already open, there is nothing left to close or solve.
                if (_roomEnemyCount() == 0)
                {
                    _state = DoorState.ScriptEnd;
                    return;
                }
                _state = DoorState.SelectClosing;
                return;

            case DoorState.ScriptEnd:
                Finish();
                return;

            case DoorState.FlipEntryScratch:
                _flipEntryScratch();
                _state = DoorState.ScriptEnd;
                return;

            case DoorState.WatchingTorches:
                DecideTorchAction();
                return;

            case DoorState.BeginTorchDelay:
                _counter = _data.DoorTorchWait;
                _state = DoorState.TorchDelay;
                return;

            case DoorState.TorchDelay:
                if (_counter != 0 && --_counter != 0) return;
                if (WaitForCounter2()) return;
                _playSound(_data.SolveSound);
                _state = DoorState.SelectOpening;
                return;

            case DoorState.SelectClosing:
                _state = DoorState.ReadyToClose;
                return;

            case DoorState.SelectOpening:
                _state = DoorState.ReadyToOpen;
                return;

            case DoorState.ReadyToClose:
                // doorController state3/substate0 explicitly accepts
                // TILEINDEX_SOMARIA_BLOCK ($da) before testing collision.
                if (_room.GetMetatile(Position) != 0xda && _room.IsSolid(Position))
                {
                    ResumeScriptAfterAnimation(opening: false, frame.Player);
                    return;
                }
                PlayDoorSoundIfVisible();
                int closingTile = _data.ClosedTile(_record.SubId);
                _room.SetInterleavedMetatile(
                    Position, (byte)_data.OpenTile, (byte)closingTile,
                    closingTile & 0x03, _animationTick());
                _counter = _data.DoorFrameWait;
                _state = DoorState.ClosingInterleaved;
                return;

            case DoorState.ClosingInterleaved:
                _counter--;
                if (_counter != 0)
                    return;
                if (_room.GetPackedPosition(frame.Player.Position) == PackedPosition)
                    frame.Player.RequestForcedRespawn();
                _shutterSignal?.Invoke(false);
                _setTile((byte)PackedPosition,(byte)_data.ClosedTile(_record.SubId));
                PlayDoorSoundIfVisible();
                ResumeScriptAfterAnimation(opening: false, frame.Player);
                return;

            case DoorState.WaitingForEnemies:
                if (!_enemyCompletionSupported || _roomEnemyCount() != 0)
                    return;
                _state = DoorState.PlayEnemySolve;
                return;

            case DoorState.PlayEnemySolve:
                _playSound(_data.SolveSound);
                _state = DoorState.BeginSolveDelay;
                return;

            case DoorState.BeginSolveDelay:
                _counter = _data.SolveWait;
                _state = DoorState.SolveDelay;
                return;

            case DoorState.SolveDelay:
                // interactionRunScript ticks counter1 first, then counter2
                // on the same update that counter1 reaches zero.
                if (_counter != 0 && --_counter != 0) return;
                if (WaitForCounter2()) return;
                _state = DoorState.ReadyToOpen;
                return;

            case DoorState.ReadyToOpen:
                if (!_room.IsSolid(Position))
                {
                    ResumeScriptAfterAnimation(opening: true, frame.Player);
                    return;
                }
                PlayDoorSoundIfVisible();
                int closedTile = _data.ClosedTile(_record.SubId);
                _room.SetInterleavedMetatile(
                    Position, (byte)_data.OpenTile, (byte)closedTile,
                    closedTile & 0x03, _animationTick());
                _counter = _data.DoorFrameWait;
                _state = DoorState.OpeningInterleaved;
                return;

            case DoorState.OpeningInterleaved:
                _counter--;
                if (_counter != 0)
                    return;
                _shutterSignal?.Invoke(true);
                // doorController.s @setTileAndPlaySound still resumes its
                // script and plays the cue when the shared queue rejects it.
                _setTile((byte)PackedPosition,(byte)_data.OpenTile);
                PlayDoorSoundIfVisible();
                ResumeScriptAfterAnimation(opening: true, frame.Player);
                return;

            default:
                throw new InvalidOperationException(
                    $"Dungeon door ${_record.SubId:x2} at ${PackedPosition:x2} " +
                    $"entered state {_state}.");
        }
    }

    private bool ScriptPaused(Player player) => player.IsDying || _textActive();

    private bool WaitForCounter2()
    {
        if (Counter2Alias == 0) return false;
        // the source returns even on 1->0, moving only when still nonzero.
        Counter2Alias--;
        if (Counter2Alias != 0)
            Position = NativeObjectMovement.ApplySpeed(_movementMemory, ref _precisePosition, _speed, _angle);
        return true;
    }

    private void ResumeScriptAfterAnimation(bool opening, Player player)
    {
        if (_shutterScript is not null)
        {
            _state = DoorState.RunImportedScript;
            AdvanceShutterScript(player);
            return;
        }
        // @gotoState1 immediately runs the saved script pointer. Trigger
        // scriptjump + asm15 continue through the jump table in this update;
        // enemy scripts execute checknoenemies or scriptend instead.
        _state = _closeAfterEntry ? DoorState.FlipEntryScratch
            : _controlledByTorches && !opening ? DoorState.WatchingTorches
            : opening ? DoorState.ScriptEnd : DoorState.WaitingForEnemies;
        if (ScriptPaused(player) || WaitForCounter2()) return;
        if (_closeAfterEntry)
        {
            _flipEntryScratch();
            _state = DoorState.ScriptEnd;
        }
        else if (_controlledByTorches && !opening) DecideTorchAction();
        else if (opening) Finish();
        else _state = _enemyCompletionSupported && _roomEnemyCount() == 0
            ? DoorState.PlayEnemySolve : DoorState.WaitingForEnemies;
    }

    private void AdvanceShutterScript(Player player)
    {
        if (ScriptPaused(player)) return;
        var script = _shutterScript ?? throw new InvalidOperationException("Door shutter script is not initialized.");
        // Unbound direct fixtures still use the same interpreter. When bound,
        // its native counter2 path consumes the physical interaction alias.
        if (_slot is null && Counter2Alias != 0)
        {
            if (script.NativeCounter1 != 0 && --script.NativeCounter1 != 0) return;
            if (WaitForCounter2()) return;
        }
        _shutterScriptPlayer = player;
        try
        {
            script.AdvanceFrame();
            if (!Finished) _angle = script.ActorAngle("Self");
        }
        finally { _shutterScriptPlayer = null; }
    }

    private sealed class ShutterScriptHost(DungeonDoorRoomEntity owner) : CutsceneCommandHost
    {
        private Player Link => owner._shutterScriptPlayer ??
            throw new InvalidOperationException("Door shutter script requires the current Link owner.");
        public override bool HasActorBinding(CutsceneActorId actor) => actor.Value == "Self";
        public override bool DialogueOpen => owner.ScriptPaused(Link);
        public override bool GateOpen(string gate) => gate switch
        {
            "NoEnemies" => owner._roomEnemyCount() == 0,
            "ClearIgnoringHeight" => !owner.OverlapsLink(Link),
            _ => throw UnsupportedCommand($"read door shutter gate '{gate}'")
        };
        public override int ReadMemory(string binding) => binding switch
        {
            "EnemyCount" => owner._roomEnemyCount(),
            "DoorDecision" => owner._movementMemory.ReadField("wTmpcfc0", 1),
            _ => throw UnsupportedCommand($"read door shutter binding '{binding}'")
        };
        public override void SetActorCollisionRadii(string actor, int radiusY, int radiusX)
        {
            if (actor != "Self") throw UnsupportedCommand($"set door shutter radii for '{actor}'");
            owner._shutterRadii = new(radiusX, radiusY);
        }
        public override void MoveActorAtSpeed(string actor, int speed, int angle)
        {
            if (actor != "Self") throw UnsupportedCommand($"move door shutter '{actor}'");
            owner.Position = NativeObjectMovement.ApplySpeed(owner._movementMemory, ref owner._precisePosition, speed, angle);
        }
        public override void PlaySound(int sound) => owner._playSound(sound);
        public override void RunNativeHandler(string handler)
        {
            switch (handler)
            {
                case "UpdateRespawn":
                    Link.MoveLocalRespawnOffShutter(owner._room, owner.PackedPosition, (owner._angle >> 1) & 3);
                    break;
                case "DecideTriggerAction":
                    owner.UpdateTriggerDecision();
                    break;
                case "State:02":
                case "State:ff": // incstate from the current script dispatch state (1).
                    owner._state = DoorState.ReadyToOpen;
                    break;
                case "State:03":
                    owner._state = DoorState.ReadyToClose;
                    break;
                case "FlipEntryScratch":
                    owner._flipEntryScratch();
                    break;
                default: throw UnsupportedCommand($"execute door shutter handler '{handler}'");
            }
        }
        public override void ScriptEnded() => owner.Finish();
    }

    private void PlayDoorSoundIfVisible()
    {
        if (OracleObjectMath.IsInsideOriginalScreenBoundary(
            _worldToScreen(Position)))
        {
            _playSound(_data.DoorSound);
        }
    }

    // scriptHelp.doorController_decideActionBasedOnTriggers publishes
    // the shared scratch byte consumed immediately by the original jump table.
    internal void UpdateTriggerDecision()
    {
        int decision = _triggerActive(TriggerBit)
            ? (_room.GetMetatile(Position) == _data.ClosedTile(_record.SubId) ? 1 : 0)
            : (_room.GetTerrainInfo(Position).Collision == 0 ? 2 : 0);
        _movementMemory.SetField("wTmpcfc0", (byte)decision, 1);
    }

    private void DecideTorchAction()
    {
        // source helper compares equality, including surplus lit torches.
        if (_torchesLit() == _speed) _state = DoorState.BeginTorchDelay;
    }

    private bool OverlapsLink(Player player)
    {
        var radii = DoorCollisionRadii;
        int radiusY = radii.Y;
        int radiusX = radii.X;
        // commonScripts sets the same directional radii for trigger and
        // door shutters. checknotcollidedwithlink_ignorez uses byte XY,
        // includes the negative radius edge, and deliberately ignores Z.
        return RoomEntityManager.ObjectCollisionXYOverlaps(
            new Rect2(Position-new Vector2(radiusX,radiusY),new Vector2(radiusX*2,radiusY*2)),
            new Rect2(player.Position-Vector2.One*NpcCharacter.LinkCollisionRadius,
                Vector2.One*(NpcCharacter.LinkCollisionRadius*2)));
    }

}

internal enum DoorState
{
    Initialize,
    RunImportedScript,
    SetRadii,
    SetAngle,
    InitialBranch,
    CallLinkWait,
    WaitingForLinkClear,
    UpdateRespawn,
    CheckEnemiesBeforeClose,
    ScriptEnd,
    SelectClosing,
    SelectOpening,
    ReadyToClose,
    ClosingInterleaved,
    WaitingForEnemies,
    PlayEnemySolve,
    BeginSolveDelay,
    SolveDelay,
    ReadyToOpen,
    OpeningInterleaved,
    SetSpeed,
    FlipEntryScratch,
    WatchingTorches,
    BeginTorchDelay,
    TorchDelay
}

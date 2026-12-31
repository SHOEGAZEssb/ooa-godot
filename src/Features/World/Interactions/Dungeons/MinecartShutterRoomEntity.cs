
namespace Oracles;

/// <summary>
/// For shutters $7c-$7f, subID $00 opens ahead of the cart. The layout's $0c-$0f script closes once after
/// it passes.
/// </summary>
internal sealed partial class MinecartShutterRoomEntity : Node2D,
    IRoomEntity, IFixedRoomEntity, IRoomEntityLifetime,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    private readonly OracleRoomData _room;
    private readonly DungeonPuzzleDatabase _data;
    private readonly Func<Vector2, Vector2> _worldToScreen;
    private readonly Func<long> _animationTick;
    private readonly Action<int> _playSound;
    private readonly int _closedTile;
    private readonly int _openTile;
    private readonly bool _oneShotOpener;
    private readonly Func<byte,byte,bool> _setTile;
    private readonly Func<bool> _paletteFadeActive;
    private readonly Func<bool> _textActive;
    private readonly Action<bool>? _shutterSignal;
    private MinecartShutterState _state;
    private int _counter;
    private CutsceneCommandRunner? _script;
    private readonly OracleRuntimeState? _scriptMemory;
    private Player? _scriptPlayer;
    private int _decision;
    private bool _angleWritten;
    private (int Y, int X)? _scriptRadii;


    public Node2D Node => this;
    public bool Finished { get; private set; }
    internal int PackedPosition { get; }
    internal MinecartShutterState State => _state != MinecartShutterState.RunOpenerScript ? _state :
        _script?.CurrentCommand switch
        {
            CutsceneSetCollisionRadiiCommand => MinecartShutterState.SetCollisionRadii,
            CutsceneSetAngleCommand => MinecartShutterState.InitializeAngle,
            CutsceneBranchCommand or CutsceneBranchYieldCommand => MinecartShutterState.SelectTrack,
            CutsceneCallCommand => MinecartShutterState.CallClearanceCheck,
            CutsceneGateCommand => MinecartShutterState.WaitingForCartClear,
            CutsceneNativeCommand { Handler: "UpdateRespawn" } => MinecartShutterState.UpdateRespawn,
            CutsceneNativeCommand { Handler: "CheckMinecartCollision" } => MinecartShutterState.WaitingForCartCollision,
            CutsceneNativeYieldCommand { Handler: "State:03" } => MinecartShutterState.SetCloseState,
            CutsceneNativeYieldCommand when !_oneShotOpener => MinecartShutterState.PendingOpen,
            CutsceneEndCommand => MinecartShutterState.ScriptEnd,
            _ => MinecartShutterState.RunOpenerScript
        };
    internal int NativeSubId => _oneShotOpener ? 0 : _closedTile - 0x70;
    internal int NativeState => _state switch
    {
        MinecartShutterState.Initialize => 0,
        MinecartShutterState.ReadyToOpen or MinecartShutterState.OpeningInterleaved => 2,
        MinecartShutterState.ReadyToClose or MinecartShutterState.ClosingInterleaved => 3,
        _ => 1
    };
    internal int NativeSubstate => _state is MinecartShutterState.OpeningInterleaved or
        MinecartShutterState.ClosingInterleaved ? 1 : 0;
    internal int NativeCounter => _counter;
    internal int? NativeAngle => _oneShotOpener ? (_closedTile - 0x70) * 2 :
        _angleWritten ? _script!.ActorAngle("Self") : null;
    internal (int Y, int X)? NativeRadii => _scriptRadii;
    internal int? NativeScriptCursor => _script is { Active: true } script ? _data.ShutterCursor(script.Instruction) : null;
    internal int? NativeScriptReturn => _script?.ActiveSingleReturnInstruction is int instruction ? _data.ShutterCursor(instruction) : null;


    public bool UpdatesDuringDialogue => _state == MinecartShutterState.Initialize;
    public bool UpdatesDuringRoomEntityFreeze => _state == MinecartShutterState.Initialize;

    internal MinecartShutterRoomEntity(
        int packedPosition,
        int closedTile,
        bool oneShotOpener,
        OracleRoomData room,
        DungeonPuzzleDatabase data,
        Func<Vector2, Vector2> worldToScreen,
        Func<long> animationTick,
        Action<int> playSound,
        Func<byte,byte,bool> setTile,
        Action<bool>? shutterSignal = null,
        Func<bool>? paletteFadeActive = null,
        Func<bool>? textActive = null, OracleRuntimeState? scriptMemory = null)
    {
        if (closedTile is < DungeonShutterEntry.FirstMinecartShutterTile or
            > DungeonShutterEntry.LastMinecartShutterTile)
        {
            throw new ArgumentOutOfRangeException(nameof(closedTile));
        }
        PackedPosition = packedPosition;
        _closedTile = closedTile;
        _openTile = DungeonShutterEntry.MinecartOpenTile(closedTile);
        _oneShotOpener = oneShotOpener;
        _room = room;
        _data = data;
        _worldToScreen = worldToScreen;
        _animationTick = animationTick;
        _playSound = playSound;
        _setTile = setTile;
        _paletteFadeActive = paletteFadeActive ?? (() => false);
        _textActive = textActive ?? (() => false);
        _shutterSignal = shutterSignal;
        _scriptMemory = scriptMemory;
        Position = PointFor(packedPosition);
        Name = oneShotOpener
            ? $"MinecartShutterOpener_{packedPosition:x2}"
            : $"MinecartShutter_{closedTile:x2}_{packedPosition:x2}";
        _state = MinecartShutterState.Initialize;
    }

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns)
    {
        // these gates precede the shared INTERAC$1e state dispatcher.
        // Palette mode holds state2 only; closing remains eligible.
        if (frame.SwitchHookState == 2 ||
            _state is MinecartShutterState.ReadyToOpen or MinecartShutterState.OpeningInterleaved && _paletteFadeActive())
            return;
        if (_state == MinecartShutterState.Initialize)
        {
            if (!_oneShotOpener && _room.GetTerrainInfo(Position).Collision == 0)
                _shutterSignal?.Invoke(true);
            _state = MinecartShutterState.RunOpenerScript;
            _script = new(new ScriptHost(this));
            _script.Start(_data.ShutterCommands, _data.MinecartShutterEntry(NativeSubId));
            if (_oneShotOpener) _script.SetNativeActorAngle("Self", (_closedTile - 0x70) * 2);
        }
        // interactionRunScript pauses commands under death/text after
        // state0 initialization. Native animation states2/3 remain separate.
        if ((_textActive() || frame.Player.IsDying) && _state is not (
            MinecartShutterState.ReadyToOpen or MinecartShutterState.OpeningInterleaved or
            MinecartShutterState.ReadyToClose or MinecartShutterState.ClosingInterleaved)) return;
        switch (_state)
        {
            case MinecartShutterState.RunOpenerScript:
                AdvanceScript(frame.Player);
                return;

            case MinecartShutterState.ReadyToOpen:
                if (!_room.IsSolid(Position))
                {
                    CompleteOpeningWithoutAnimation(frame.Player);
                    return;
                }
                BeginInterleave(opening: true);
                _state = MinecartShutterState.OpeningInterleaved;
                return;

            case MinecartShutterState.OpeningInterleaved:
                if (--_counter != 0)
                    return;
                if (!_oneShotOpener) _shutterSignal?.Invoke(true);
                _setTile((byte)PackedPosition,checked((byte)_openTile));
                PlayDoorSoundIfVisible();
                CompleteOpeningWithoutAnimation(frame.Player);
                return;

            case MinecartShutterState.ReadyToClose:
                // the shared native state3 accepts ITEM$18's solid tile$da
                // before collision, allowing the shutter to displace it.
                if (_room.GetMetatile(Position) != 0xda && _room.IsSolid(Position))
                {
                    CompleteScriptEnd(frame.Player);
                    return;
                }
                BeginInterleave(opening: false);
                _state = MinecartShutterState.ClosingInterleaved;
                return;

            case MinecartShutterState.ClosingInterleaved:
                if (--_counter != 0)
                    return;
                if (_room.GetPackedPosition(frame.Player.Position) ==
                    PackedPosition)
                {
                    frame.Player.RequestForcedRespawn();
                }
                _shutterSignal?.Invoke(false);
                _setTile((byte)PackedPosition,checked((byte)_closedTile));
                PlayDoorSoundIfVisible();
                // setstate $03 leaves scriptend next. The terminal handler
                // resumes it immediately and deletes this layout controller.
                CompleteScriptEnd(frame.Player);
                return;

            default:
                throw new InvalidOperationException(
                    $"Minecart shutter ${_closedTile:x2} at " +
                    $"${PackedPosition:x2} entered state {_state}.");
        }
    }

    public void SetTransitionDrawOffset(Vector2 offset) { }

    private void BeginInterleave(bool opening)
    {
        PlayDoorSoundIfVisible();
        _room.SetInterleavedMetatile(
            Position,
            checked((byte)_openTile),
            checked((byte)_closedTile),
            _closedTile & 0x03,
            _animationTick());
        _counter = _data.DoorFrameWait;
    }

    private void CompleteOpeningWithoutAnimation(Player player)
    {
        CompleteScriptEnd(player);
    }

    private void CompleteScriptEnd(Player player)
    {
        // @gotoState1 immediately resumes the saved script pointer. Death
        // can hold scriptend after the tile/cue/shutter side effects finish.
        _state = MinecartShutterState.RunOpenerScript;
        if (!_textActive() && !player.IsDying) AdvanceScript(player);
    }

    private void AdvanceScript(Player player)
    {
        var script = _script ?? throw new InvalidOperationException("Minecart shutter script not initialized.");
        bool angle = script.CurrentCommand is CutsceneSetAngleCommand;
        _scriptPlayer = player;
        try
        {
            script.AdvanceFrame();
            if (angle) _angleWritten = true;
        }
        finally { _scriptPlayer = null; }
    }

    private void SetDecision(int decision)
    {
        _decision = decision;
        _scriptMemory?.SetField("wTmpcfc0", (byte)decision, 1);
    }

    private sealed class ScriptHost(MinecartShutterRoomEntity owner) : CutsceneCommandHost
    {
        private Player Link => owner._scriptPlayer ?? throw new InvalidOperationException("Minecart shutter needs its current Link owner.");
        public override bool HasActorBinding(CutsceneActorId actor) => actor.Value == "Self";
        public override bool DialogueOpen => owner._textActive() || Link.IsDying;
        public override bool GateOpen(string gate) => gate == "ClearIgnoringHeight" ? !owner.OverlapsLink(Link) :
            throw UnsupportedCommand($"read minecart shutter gate '{gate}'");
        public override int ReadMemory(string binding) => binding == "DoorDecision"
            ? owner._scriptMemory?.ReadField("wTmpcfc0", 1) ?? owner._decision
            : throw UnsupportedCommand($"read minecart shutter binding '{binding}'");
        public override void SetActorCollisionRadii(string actor,int radiusY,int radiusX)
        {
            if (actor != "Self") throw UnsupportedCommand($"set minecart shutter radii for '{actor}'");
            owner._scriptRadii = (radiusY, radiusX);
        }
        public override void RunNativeHandler(string handler)
        {
            switch (handler)
            {
                case "CheckMinecartTrack": owner.SetDecision(owner.IsOpenTrack() ? 1 : 0); break;
                case "CheckMinecartCollision": owner.SetDecision(owner.OverlapsRidingCart(Link) ? 1 : 0); break;
                case "UpdateRespawn": Link.MoveLocalRespawnOffShutter(owner._room, owner.PackedPosition, (owner._script!.ActorAngle("Self") >> 1) & 3); break;
                case "State:ff": case "State:02": owner._state = MinecartShutterState.ReadyToOpen; break;
                case "State:03": owner._state = MinecartShutterState.ReadyToClose; break;
                default: throw UnsupportedCommand($"execute minecart shutter handler '{handler}'");
            }
        }
        public override void ScriptEnded() => owner.Finished = true;
    }

    private bool IsOpenTrack() => _room.GetMetatile(Position) is 0x5d or 0x5e;

    // checknotcollidedwithlink_ignorez selects the actual Link or mounted
    // physical object, including the normal Link radius when not mounted.
    private bool OverlapsLink(Player player)
    {
        if (player.MinecartRideActive) return OverlapsRidingCart(player);
        (int radiusY, int radiusX) = ContactRadii;
        return RoomEntityManager.ObjectCollisionXYOverlaps(
            new Rect2(Position-new Vector2(radiusX,radiusY), new Vector2(radiusX*2,radiusY*2)),
            new Rect2(player.Position-Vector2.One*NpcCharacter.LinkCollisionRadius,
                Vector2.One*(NpcCharacter.LinkCollisionRadius*2)));
    }

    private bool OverlapsRidingCart(Player player)
    {
        if (!player.MinecartRideActive)
            return false;
        Vector2 delta = OracleObjectMath.ToPixelPosition(
            player.MinecartMainObjectPosition) - Position;
        (int radiusY, int radiusX) = ContactRadii;
        // w1Companion retains zero collision radii when INTERAC_MINECART
        // writes the special-object slot, so only the controller radii enter
        // objectCheckCollidedWithLink_ignoreZ here.
        return (((int)delta.Y + radiusY) & 0xff) < radiusY * 2 &&
            (((int)delta.X + radiusX) & 0xff) < radiusX * 2;
    }

    private (int Y, int X) ContactRadii => _scriptRadii ??
        throw new InvalidOperationException("Minecart shutter radii used before their source command.");

    private void PlayDoorSoundIfVisible()
    {
        if (OracleObjectMath.IsInsideOriginalScreenBoundary(
            _worldToScreen(Position)))
        {
            _playSound(_data.DoorSound);
        }
    }

    private static Vector2 PointFor(int packedPosition) => new(
        (packedPosition & 0x0f) * OracleRoomData.MetatileSize + 8,
        (packedPosition >> 4) * OracleRoomData.MetatileSize + 8);
}

internal enum MinecartShutterState
{
    Initialize,
    InitializeAngle,
    SelectTrack,
    WaitingForCartCollision,
    PendingOpen,
    CallClearanceCheck,
    WaitingForCartClear,
    UpdateRespawn,
    SetCloseState,
    ReadyToOpen,
    OpeningInterleaved,
    ReadyToClose,
    ClosingInterleaved,
    RunOpenerScript,
    SetCollisionRadii,
    ScriptEnd
}

internal sealed record MinecartShutterOpenSpawn(
    int PackedPosition,
    int ClosedTile) : RoomEntitySpawn(UpdateThisFrame: true);


namespace Oracles;

/// <summary>INTERAC_LEVER $61, shared upward/downward bracelet lever.</summary>
internal sealed partial class LeverRoomEntity : NpcCharacter,
    IRoomEntity, IFixedRoomEntity,
    IBraceletPullInteractableRoomEntity, IUpdatesDuringDialogueRoomEntity,
    IUpdatesDuringRoomEntityFreeze, IScreenTransitionPreloadRoomEntity, INativeObjectGraphicsInitialization
{
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    private readonly LeverState _state;
    private readonly LeverBehavior _constants;
    private readonly Action<int> _playSound;
    private readonly int _baseY;
    private readonly int _sign;
    private Vector2 _precisePosition;
    private bool _grabbed;
    private bool _pullRequested;
    private bool _movedSincePause;
    private bool _releasedThisUpdate;
    private bool _retracting, _grabEntryPending;
    private int _motionAngle, _motionSpeed;
    private readonly Func<LeverRoomEntity,LeverChildAllocation>? _createConnection;
    private bool _connectionCreated;
    private bool _initialized;

    public Node2D Node => this;
    internal bool Grabbed => _grabbed;
    internal int PullDistance => _state.PullDistance;
    internal int BaseY => _baseY;
    internal int DirectionSign => _sign;
    internal bool NativeInitialized => _initialized;
    // The four source states are the actual allocation/grab/retract owners.
    internal int NativeLeverState => !_initialized ? 0 : _grabbed || _releasedThisUpdate ? 2 : _retracting ? 3 : 1;
    // checkGrabbableObjects sets the retention bit when it enters state2.
    // The original release visit clears it only when state3 begins.
    internal bool NativeGrabRetained => _grabbed || _releasedThisUpdate;
    internal int? NativeLeverSubstate => _grabbed ? _grabEntryPending ? 0 : 1 : null;
    // A pending release can be substate 2 or scripted drop substate 3
    // (the latter publishes angle $ff); the retract visit owns its next angle.
    internal int? NativeLeverAngle => NativeLeverState is 2 or 3 && !_grabEntryPending &&
        !_releasedThisUpdate ? _motionAngle : null;
    internal int? NativeLeverSpeed => NativeLeverAngle.HasValue ? _motionSpeed : null;
    // The allocated page starts with a cleared latch and substate0
    // writes only motion. The actual sound gate survives releases and
    // subsequent grabs until substate1 clears or increments it.
    internal int? NativeLeverPullLatch => _initialized && _grabbed && !_grabEntryPending
        ? (_movedSincePause ? 1 : 0) : null;
    internal int NativeSubid => _initialized ? Record.SubId & 1 : Record.SubId;
    internal Vector2 NativePrecisePosition => _precisePosition;
    internal int NativePullLength => _constants.LeverLength;
    internal int NativePullAddress => _state.NativeAddress;
    internal int NativeLinkYOffset => _constants.LinkYOffset & 255;
    internal Vector2I NativeLeverRadii => new(_constants.LeverRadiusX,_constants.LeverRadiusY);
    public byte? PendingGraphicsHeader => !_initialized
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(Record.Id, Record.SubId) : null;
    public bool GraphicsOnlyOnRoomArrival => false;
    public bool UpdatesDuringDialogue => !_initialized;
    public bool UpdatesDuringRoomEntityFreeze => !_initialized;

    internal LeverRoomEntity(
        NpcRecord record,
        LeverState state,
        LeverBehavior constants,
        Action<int> playSound, Func<LeverRoomEntity,LeverChildAllocation>? createConnection = null)
    {
        AssetRoot = AgesGameContent.AssetRoot;
        _state = state;
        _constants = constants;
        _playSound = playSound;
        _createConnection = createConnection;
        _initialized = createConnection is null;
        _baseY = record.Y;
        _sign = (record.SubId & 1) == 0 ? 1 : -1;
        _precisePosition = new Vector2(record.X, record.Y);
        Name = "Lever";
        ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex;
        Initialize(record, AgesGameContent.AssetRoot);
        SetCollisionRadii(constants.LeverRadiusY, constants.LeverRadiusX);
        if (_initialized) SetFixedDrawPriority(ObjectDrawPriority.FixedLowPriorityZIndex);
    }

    public bool TryBeginBraceletPull(Player player)
    {
        if (!_initialized || _grabbed || player.IsCarryingObject || player.CutsceneControlled ||
            player.FacingVector != (_sign > 0 ? Vector2I.Up : Vector2I.Down))
        {
            return false;
        }

        int angle = OracleObjectMovement.Shared.RelativeAngle(
            Position, player.Position);
        int direction = ((angle + 0x14) & ObjectAngle.CardinalMask) switch
        {
            0x00 => 0,
            0x08 => 1,
            0x10 => 2,
            _ => 3
        };
        if (direction != (_sign > 0 ? 0 : 2))
            return false;

        Vector2 point = player.Position +
            (Vector2)player.FacingVector * 6.0f;
        Vector2 delta = Position - point;
        if (Mathf.Abs(delta.Y) >=
                _constants.LeverRadiusY + NpcCharacter.LinkCollisionRadius ||
            Mathf.Abs(delta.X) >=
                _constants.LeverRadiusX + NpcCharacter.LinkCollisionRadius)
        {
            return false;
        }

        _grabbed = true;
        _grabEntryPending = true;
        _retracting = false;
        _pullRequested = false;
        _releasedThisUpdate = false;
        _precisePosition = new Vector2(Position.X, Position.Y);
        player.SetScriptedPosition(new Vector2(
            Position.X + player.PrecisePosition.X - Mathf.Floor(player.PrecisePosition.X),
            Position.Y + _constants.LinkYOffset));
        player.SetBraceletActionPose(BraceletActionPose.Pull);
        return true;
    }

    public bool UpdateBraceletPull(
        Player player,
        Vector2 movementInput,
        bool assignedButtonHeld)
    {
        if (!_grabbed)
            return false;
        if (!assignedButtonHeld)
        {
            CancelBraceletPull(player);
            return false;
        }

        _pullRequested = movementInput.Dot(Vector2.Down * _sign) > 0.5f;
        player.SetBraceletActionPose(_pullRequested
            ? BraceletActionPose.PullStrain
            : BraceletActionPose.Pull);
        return true;
    }

    public void CancelBraceletPull(Player player)
    {
        if (!_grabbed)
            return;
        _grabbed = false;
        _pullRequested = false;
        _releasedThisUpdate = true;
        player.ClearBraceletActionPose();
    }

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns)
    {
        _ = spawns;
        if (!_initialized) { InitializeConnection(); return; }
        if (_grabbed)
        {
            if (_grabEntryPending)
            {
                // @substate0 initializes the speed and angle, without
                // consuming the old pull-sound latch or moving the lever.
                _grabEntryPending = false;
                SetMotion(pulling: true);
                _pullRequested = false;
                return;
            }
            if (_pullRequested)
                Pull(frame.Player);
            else
            {
                _movedSincePause = false;
            }
            _pullRequested = false;
            return;
        }

        if (_releasedThisUpdate)
        {
            // @substate2/3 select state3 and change motion; the actual
            // retracting displacement is on the next admitted visit.
            _releasedThisUpdate = false;
            _grabEntryPending = false;
            _retracting = true;
            SetMotion(pulling: false);
            return;
        }

        if (_retracting)
            Retract();

        // lever.s uses objectPushLinkAwayOnCollision, with byte half-open
        // overlap and SPEED_100 velocity, rather than a solid room blocker.
        Player player = frame.Player;
        player.ApplyObjectPushOnOverlap(Position, ObjectCollisionBounds, frame.LinkTarget);
    }

    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) =>
        SetTransitionDrawOffset(offset);

    private void InitializeConnection()
    {
        AssetRoot = AgesGameContent.AssetRoot;
        if (!_connectionCreated)
        {
            var result = _createConnection!(this);
            if (result == LeverChildAllocation.Full) return;
            _connectionCreated = true;
            // the ROM exchanges the two objects' roles when the free slot is
            // earlier. Its new parent has var03=1 and initializes next pass.
            if (result == LeverChildAllocation.EarlierSlot) return;
        }
        _initialized = true;
        // lever.s state0 ends with objectSetVisible83. Publish through the
        // renderer's native visibility owner before its first draw; setting
        // Node.Visible alone leaves _Draw empty and can cache that empty draw.
        SetFixedDrawPriority(ObjectDrawPriority.FixedLowPriorityZIndex);
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (!_initialized) InitializeConnection();
        return _initialized ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    private void SetMotion(bool pulling)
    {
        _motionSpeed = _constants.PullSpeed;
        _motionAngle = (_sign > 0) == pulling ? ObjectAngle.Down : ObjectAngle.Up;
    }

    private void Pull(Player player)
    {
        int currentOffset =
            (Mathf.FloorToInt(Position.Y) - _baseY) * _sign;
        if (currentOffset >= _constants.LeverLength)
            return;

        int oldDistance = _state.PullDistance;
        player.AdvanceInteractionVelocity(_motionSpeed, _motionAngle);
        Vector2 linkPrecise = player.PrecisePosition;

        int leverY = Mathf.FloorToInt(linkPrecise.Y) -
            _constants.LinkYOffset;
        leverY = _sign > 0 ? Math.Min(_baseY + _constants.LeverLength, leverY)
            : Math.Max(_baseY - _constants.LeverLength, leverY);
        float fraction = _precisePosition.Y -
            Mathf.Floor(_precisePosition.Y);
        _precisePosition = new Vector2(Position.X, leverY + fraction);
        SetStatePosition(new Vector2(Position.X, leverY));

        int newDistance = (leverY - _baseY) * _sign;
        WritePullOffset(newDistance);
        bool fullyPulled = (_state.PullDistance & 0x80) != 0;

        if (_state.PullDistance == oldDistance)
            return;
        if (!_movedSincePause && !fullyPulled)
            _playSound(_constants.MoveSound);
        _movedSincePause = true;
    }

    private void Retract()
    {
        SetStatePosition(NativeObjectMovement.ApplySpeed(_state.Runtime,
            ref _precisePosition, _motionSpeed, _motionAngle));
        int y = Mathf.FloorToInt(Position.Y);
        // the native helper runs before the retraction cap and also sets bit
        // 7/plays OPENCHEST while an upward lever still has its full YHIGH
        // distance during the first three fractional retraction updates.
        WritePullOffset(Math.Abs(y - _baseY));
        if ((y - _baseY) * _sign <= 0)
        {
            float fraction = _precisePosition.Y -
                Mathf.Floor(_precisePosition.Y);
            _precisePosition = new Vector2(Position.X, _baseY + fraction);
            SetStatePosition(new Vector2(Position.X, _baseY));
            _retracting = false;
            SetMotion(pulling: true);
            return;
        }
    }

    private void WritePullOffset(int distance)
    {
        if (distance == _constants.LeverLength)
        {
            _playSound(_constants.FullSound);
            distance |= 0x80;
        }
        _state.PullDistance = distance;
    }
}

internal enum LeverChildAllocation { Full, LaterSlot, EarlierSlot }

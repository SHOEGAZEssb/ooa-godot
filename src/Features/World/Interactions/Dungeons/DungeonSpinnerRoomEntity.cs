
namespace Oracles;

/// <summary>
/// INTERAC_SPINNER $7d and its related arrow interaction. Link's circular
/// positions are driven by animation parameters exactly once per source
/// frame; the final $ff parameter hands off to LINK_STATE_FORCE_MOVEMENT.
/// </summary>
internal sealed partial class DungeonSpinnerRoomEntity : TransitionOffsetNode2D,
    IRoomEntity, IFixedRoomEntity, IPlayerRestriction, IPlayerForcedMovement,
    IRoomEntityUpdateFreeze, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
    IScreenTransitionPreloadRoomEntity, INativeObjectGraphicsInitialization
{
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => _initializing
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(InteractionId.Spinner,
            (_owner.RuntimeState.ReadField("wSpinnerState") & _stateMask) != 0 ? 1 : 0) : null;
    private const int InitialWait = 30;
    private const int ExitUpdates = 0x10;
    private const int SpinnerCollisionRadius = 9;
    private const int CollisionRadius = SpinnerCollisionRadius + 6;

    private static readonly Vector2[] LinkRelativePositions =
    [
        new(0x00, 0x0c),
        new(0x02, 0x0a),
        new(0x08, 0x08),
        new(0x0a, 0x02),
        new(0x0c, 0x00),
        new(0x0a, -0x02),
        new(0x08, -0x08),
        new(0x02, -0x0a),
        new(0x00, -0x0c),
        new(-0x02, -0x0a),
        new(-0x08, -0x08),
        new(-0x0a, -0x02),
        new(-0x0c, 0x00),
        new(-0x0a, 0x02),
        new(-0x08, 0x08),
        new(-0x02, 0x0a)
    ];

    private readonly int _stateMask;
    private readonly int _packedPosition;
    private int _nativeSubid;
    private readonly string _source;
    private readonly RoomEntityManager _owner;
    private readonly EnemyAnimationPlayer _spinnerAnimation;
    private readonly DungeonInteractionVisual _visual;
    private SpinnerPhase _phase = SpinnerPhase.Waiting;
    private bool _initializing = true;
    private bool _collisionRadiiPending = true;
    private bool _touchScriptPending;
    private bool _waitNeedsStart = true;
    private bool _red;
    private int _waitCounter;
    private int _exitCounter;
    private int _exitDirection;
    private int _positionBase;
    private Vector2 _linkOffset;

    public Node2D Node => this;
    public bool DisablesSword => _phase is SpinnerPhase.Turning or SpinnerPhase.Exiting;
    public bool DisablesItems => _phase is SpinnerPhase.Turning or SpinnerPhase.Exiting;
    public bool DisablesMovement => _phase != SpinnerPhase.Waiting;
    public bool DisablesMenus => _phase != SpinnerPhase.Waiting;
    public bool DisablesScreenTransitions => _phase != SpinnerPhase.Waiting;
    public bool DisablesCompanion => _phase == SpinnerPhase.Turning;
    public bool FreezesRoomEntities => _phase == SpinnerPhase.Turning;
    public bool FreezesInteractions => false;
    public bool UpdatesDuringDialogue => _initializing;
    public bool UpdatesDuringRoomEntityFreeze => _initializing;

    internal SpinnerPhase Phase => _phase;
    internal bool Red => _red;
    internal int WaitCounter => _waitCounter;
    internal int ExitCounter => _exitCounter;
    internal int ExitDirection => _exitDirection;
    internal DungeonSpinnerArrowRoomEntity? Arrow { get; private set; }
    internal int NativeSubid => _nativeSubid;
    internal int NativeState => _initializing ? 0 : _phase switch
    {
        SpinnerPhase.Waiting => 1,
        SpinnerPhase.Touched => _touchScriptPending ? 1 : 2,
        SpinnerPhase.Turning => 3,
        SpinnerPhase.Exiting => 4,
        _ => throw new InvalidOperationException("Unsupported native spinner state.")
    };
    internal int NativeCounter1 => _phase == SpinnerPhase.Exiting ? _exitCounter : _waitCounter;
    internal int NativeAngle => _red ? 8 : 0;
    internal int? NativeCollisionRadius => _collisionRadiiPending ? null : SpinnerCollisionRadius;
    internal int NativeAnimationCounter => _initializing ? 0 : _spinnerAnimation.RemainingUpdates;
    internal int NativeAnimationParameter => _initializing ? 0 : _spinnerAnimation.CurrentParameter;
    internal Vector2 NativePosition => _initializing ? new(_stateMask, _packedPosition) : Position;
    internal byte NativeVisibleFlags { get; private set; }
    internal int NativeRenderOamFlags => _red ? 5 : 4;

    internal DungeonSpinnerRoomEntity(
        DungeonSpinnerPlacement placement,
        RoomEntityManager owner, DungeonInteractionVisual visual)
        : this(placement.Group,placement.Room,placement.PackedPosition,placement.StateMask,placement.Source,
            owner,visual) {
        AssetRoot = visual.AssetRoot; }

    internal DungeonSpinnerRoomEntity(DungeonObjectRecord record,RoomEntityManager owner,
        DungeonInteractionVisual visual)
        : this(record.Group,record.Room,record.Y,record.X,record.Source,owner,visual)
    {
        AssetRoot = visual.AssetRoot;
        _nativeSubid = record.SubId;
        if (record.Kind != DungeonObjectKind.Spinner || record.Id != 0x7d || record.SubId is not (0 or 1))
            throw new InvalidOperationException($"{record.Source}: unsupported direct spinner INTERAC${record.Id:x2}:${record.SubId:x2}.");
    }

    private DungeonSpinnerRoomEntity(int group,int room,int packedPosition,int stateMask,string source,
        RoomEntityManager owner,DungeonInteractionVisual visual)
    {
        AssetRoot = visual.AssetRoot;
        _stateMask = stateMask; _packedPosition = packedPosition; _source = source;
        // Ages roomSpecificCode1/2 writes $7d only, retaining the cleared subid.
        _nativeSubid = 0;
        _owner = owner;
        _visual = visual;
        Position = new Vector2(
            (packedPosition & 0x0f) * 16 + 8,
            (packedPosition >> 4) * 16 + 8);
        Name = $"Spinner_{group}_{room:x2}_{packedPosition:x2}";
        ZIndex = ObjectDrawPriority.BehindLinkZIndex;
        Visible = false;

        _red = (_owner.RuntimeState.ReadField("wSpinnerState") &
            _stateMask) != 0;
        Image graphics = EnemyVisualSource.LoadComposite(visual.Sprites, visual.AssetRoot);
        _spinnerAnimation = CreateAnimation(graphics, visual);
        _spinnerAnimation.SetAnimation(_red ? 1 : 0);
    }

    private void Initialize()
    {
        if (!_initializing) return;
        _initializing = false;
        _red = (_owner.RuntimeState.ReadField("wSpinnerState")&_stateMask) != 0;
        _nativeSubid = _red ? 1 : 0;
        _spinnerAnimation.SetAnimation(_red ? 1 : 0);
        NativeVisibleFlags = 0x82;
        Visible = true;
        if (_owner.InteractionSlotAvailable)
            Arrow = (DungeonSpinnerArrowRoomEntity)_owner.AddEntity(new DungeonSpinnerArrowRoomEntity(this, _visual));
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Initialize();
        return ScreenTransitionPresentation.Visible;
    }

    public void UpdatePlayerForcedMovement(Player player)
    {
        if (_phase == SpinnerPhase.Turning)
        {
            player.SetSpinnerTurnPosition(Position + _linkOffset, _exitDirection);
        }
    }

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (_initializing)
        {
            Initialize();
        }
        else
        {
            switch (_phase)
            {
                case SpinnerPhase.Waiting:
                    UpdateWaiting(frame.Player);
                    break;
                case SpinnerPhase.Touched:
                    UpdateTouched(frame.Player);
                    break;
                case SpinnerPhase.Turning:
                    UpdateTurning(frame.Player);
                    break;
                case SpinnerPhase.Exiting:
                    UpdateExiting(frame.Player);
                    break;
                default:
                    throw new InvalidOperationException(
                        $"Unsupported spinner phase {_phase} in {_source}.");
            }
        }

        QueueRedraw();
    }

    private void UpdateWaiting(Player player)
    {
        // interactionRunScript checks the death trigger before either counter.
        if (player.IsDying) return;
        // spinnerScript_initialization's setcollisionradii clears carry.
        // The following wait30 is installed on the next script update.
        if (_collisionRadiiPending)
        {
            _collisionRadiiPending = false;
            return;
        }
        if (_waitNeedsStart)
        {
            _waitCounter = InitialWait;
            _waitNeedsStart = false;
            return;
        }
        if (_waitCounter != 0 && --_waitCounter != 0)
            return;
        if (player.TopDownAirborne || player.IsDying || !TouchesLink(player))
            return;

        // spinnerScript_waitForLink uses the native successful collision
        // script gate, which protects the active Link object on this visit.
        player.ApplyNativeScriptProtection();
        _linkOffset = player.PrecisePosition - Position;
        _exitDirection = DirectionFromSpinner(player.PrecisePosition);
        _spinnerAnimation.SetAnimation(_red ? 1 : 0);
        _phase = SpinnerPhase.Touched;
        _touchScriptPending = true;
        _owner.RuntimeState.SetField("wcc95", (byte)(_owner.RuntimeState.ReadField("wcc95") | 0x80));
        player.BeginSpinnerTouch();
    }

    private void UpdateTouched(Player player)
    {
        // setanimationfromangle yields while state1 retains wcc95 bit7;
        // the next script update only executes incstate, before state2 runs.
        if (_touchScriptPending)
        {
            if (player.IsDying) return;
            _touchScriptPending = false;
            return;
        }
        if (player.TopDownAirborne || player.TopDownSwimming)
        {
            _phase = SpinnerPhase.Waiting;
            _waitCounter = 0;
            _owner.RuntimeState.SetField("wcc95", (byte)(_owner.RuntimeState.ReadField("wcc95") & 0x7f));
            return;
        }

        int entryDirection = DirectionFromSpinner(player.PrecisePosition);
        (_linkOffset, _exitDirection, _positionBase) =
            TurnData(entryDirection, clockwise: _red);
        _phase = SpinnerPhase.Turning;
        player.BeginSpinnerTurn(Position + _linkOffset, _exitDirection);
        player.RequestNativeState08Control(this);
        _owner.RuntimeState.SetField("wDisabledObjects", (byte)(_owner.RuntimeState.ReadField("wDisabledObjects") | 0x80));
        _owner.BeginScreenShake(4);
        _owner.OnSoundRequested(SoundId.SndOpenChest);
    }

    private void UpdateTurning(Player player)
    {
        int parameter = _spinnerAnimation.CurrentParameter;
        if (parameter == 0xff)
        {
            _phase = SpinnerPhase.Exiting;
            _exitCounter = ExitUpdates;
            _owner.RuntimeState.SetField("wDisabledObjects", 0);
            player.BeginSpinnerExit(_exitDirection);
            _owner.RuntimeState.SetField("wcc95", (byte)(_owner.RuntimeState.ReadField("wcc95") & 0x7f));
            return;
        }

        if (parameter != 0)
        {
            _spinnerAnimation.ConsumeParameter();
            _linkOffset = LinkRelativePositions[(_positionBase + parameter) & 0x0f];
            player.SetSpinnerTurnPosition(Position + _linkOffset, _exitDirection);
            _owner.OnSoundRequested(SoundId.SndDoorClose);
        }
        _spinnerAnimation.Advance();
    }

    private void UpdateExiting(Player player)
    {
        if (--_exitCounter != 0)
            return;

        byte state = _owner.RuntimeState.ReadField(
            "wSpinnerState");
        _owner.RuntimeState.SetField(
            "wSpinnerState",
            (byte)(state ^ _stateMask));
        _red = !_red;
        _phase = SpinnerPhase.Waiting;
        _waitNeedsStart = true;
    }

    private bool TouchesLink(Player player)
    {
        Vector2 point = OracleObjectMath.ToPixelPosition(player.PrecisePosition);
        int x = unchecked((byte)((int)point.X-(int)Position.X+CollisionRadius));
        int y = unchecked((byte)((int)point.Y-(int)Position.Y+CollisionRadius));
        return x < CollisionRadius*2 && y < CollisionRadius*2;
    }

    private int DirectionFromSpinner(Vector2 point)
    {
        // objectCheckLinkWithinDistance compares yh/xh, including horizontal
        // priority for equal pixel distances. Fractional bytes do not decide.
        Vector2 delta = OracleObjectMath.ToPixelPosition(point) - Position;
        if (Math.Abs(delta.X) >= Math.Abs(delta.Y))
            return delta.X >= 0 ? 1 : 3;
        return delta.Y >= 0 ? 2 : 0;
    }

    private static (Vector2 Offset, int ExitDirection, int PositionBase)
        TurnData(int entryDirection, bool clockwise) =>
        (entryDirection, clockwise) switch
        {
            (0, false) => (new Vector2(0, -12), 3, 8),
            (1, false) => (new Vector2(12, 0), 0, 4),
            (2, false) => (new Vector2(0, 12), 1, 0),
            (3, false) => (new Vector2(-12, 0), 2, 12),
            (0, true) => (new Vector2(0, -12), 1, 8),
            (1, true) => (new Vector2(12, 0), 2, 4),
            (2, true) => (new Vector2(0, 12), 3, 0),
            (3, true) => (new Vector2(-12, 0), 0, 12),
            _ => throw new ArgumentOutOfRangeException(nameof(entryDirection))
        };

    private EnemyAnimationPlayer CreateAnimation(
        Image source,
        DungeonInteractionVisual visual)
    {
        var animation = new EnemyAnimationPlayer(this, visual.Animations.Length);
        animation.Load(
            source,
            visual.Animations,
            visual.TileBase,
            visual.Palette,
            sourceGrayscaleInverted: visual.SourceGrayscaleInverted,
            positionedOam: true,
            paletteVariants: [4, 5]);
        return animation;
    }

    internal override void ClearNativeScrollVisibility()
    {
        NativeVisibleFlags = 0;
        base.ClearNativeScrollVisibility();
    }

    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) =>
        SetTransitionDrawOffset(offset);

    public override void _Draw()
    {
        if (!Visible)
            return;
        int palette = NativeRenderOamFlags;
        DrawTexture(
            _spinnerAnimation.CurrentTextureForPalette(palette),
            _spinnerAnimation.CurrentOffset + SourceOamDrawOffset);
    }
}

internal enum SpinnerPhase
{
    Waiting,
    Touched,
    Turning,
    Exiting
}

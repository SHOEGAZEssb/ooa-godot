
namespace Oracles;

/// <summary>
/// INTERAC_ESSENCE $7f. The entity owns the original object motion and OAM;
/// the room-event layer owns dialogue, music, flags, and the destination warp.
/// </summary>
internal sealed partial class DungeonEssence : TransitionOffsetNode2D,
    IRoomEntity, IFixedRoomEntity, IScreenTransitionPreloadRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, INativeObjectGraphicsInitialization
{
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;

    private readonly DungeonObjectRecord _record;
    private readonly DungeonEssenceDefinition _definition;
    private readonly Action<DungeonEssence, Player> _triggered;
    private readonly bool _collected;
    private readonly EnemyAnimationPlayer _essence;
    private readonly DungeonInteractionVisual _pedestalVisual;
    private readonly DungeonInteractionVisual _glowVisual;
    private readonly OracleRoomData _room;
    private readonly Func<long> _animationTick;
    private DungeonEssencePedestal? _pedestal;
    private DungeonEssenceGlow? _glow;
    internal bool Initialized { get; private set; }
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => !Initialized
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(InteractionId.Essence, 0) : null;
    public bool UpdatesDuringDialogue => !Initialized;
    public bool UpdatesDuringRoomEntityFreeze => !Initialized;
    internal int DrawZ => _zFixed >> 8;
    internal int NativeRenderOamFlags => _essence.BasePalette; // essence.s @essenceOamData selects bank zero.
    private readonly EnemyAnimationPlayer[] _beads = new EnemyAnimationPlayer[8];
    private IReadOnlyList<BlueEnergyBeadRoomEntity> _energyParts = [];
    private Vector2 _precisePosition;
    private readonly RoomEntityManager _entities;
    private Player? _heldBy;
    private Func<(int? State, int? Counter)>? _nativeScriptState;
    private MotionState _state;
    private int _floatCounter;
    private const int ApproachSpeed = 0x14;
    private int _approachAngle;
    private int _collisionRadiusX = 4;
    private const int CollisionRadiusY = 4;
    private int _zFixed = -0x1000;
    private int _speedZ;
    private int _delay;
    private bool _swirl;
    private bool _triggerSent;

    private static readonly int[] FloatOffsets =
    {
        0, 0, -1, -1, -1, -2, -2, -2,
        -2, -2, -2, -1, -1, -1, -1, 0
    };

    public Node2D Node => this;
    internal Vector2 NativePosition => _precisePosition;
    internal int NativeZFixed => Initialized ? _zFixed : 0;
    internal int? NativeMotionState => !Initialized ? 0 :
        _state == MotionState.Held ? _nativeScriptState?.Invoke().State : (int)_state + 1;
    internal int? NativeMotionCounter => _state switch
    {
        MotionState.Waiting when Initialized => _floatCounter,
        MotionState.Delay => _delay,
        MotionState.Held => _nativeScriptState?.Invoke().Counter,
        _ => null
    };
    internal int? NativeApproachAngle => _state == MotionState.Approaching ? _approachAngle : null;
    internal int? NativeApproachSpeed => _state == MotionState.Approaching ? ApproachSpeed : null;
    internal int? NativeSpeedZ => _state == MotionState.Falling ? _speedZ : null;
    internal int? NativeCollisionRadiusX => Initialized ? _collisionRadiusX : null;
    internal int? NativeCollisionRadiusY => Initialized ? CollisionRadiusY : null;
    internal int NativeAnimationCounter => Initialized ? _essence.RemainingUpdates : 0;
    internal int NativeAnimationParameter => Initialized ? _essence.CurrentParameter : 0;
    internal byte NativeVisibleFlags { get; private set; }
    internal bool ReadyForDialogue => _state == MotionState.Held;
    internal bool SwirlActive => _swirl;
    internal bool Collected => _collected;
    internal bool GlowVisible => _glow is not null && GodotObject.IsInstanceValid(_glow) && _glow.Visible;
    internal int Group => _record.Group;
    internal int Room => _record.Room;
    internal int EssenceIndex => _definition.Index;
    internal string Message => _definition.Message;
    internal int TextId => _definition.TextId;
    internal Warp ExitWarp => _definition.ExitWarp;
    internal int GlowFrameIndex => _glow?.AnimationFrame ?? 0;
    internal bool EnergyBeadVisible(int index) => _energyParts.Any(bead =>
        bead.Index == index && GodotObject.IsInstanceValid(bead) && !bead.Finished && bead.Visible);
    internal Texture2D EnergyBeadTexture(int index) =>
        _beads[index].CurrentTexture;

    internal DungeonEssence(
        RoomEntityManager entities,
        DungeonObjectRecord record,
        DungeonInteractionVisual essence,
        DungeonInteractionVisual pedestal,
        DungeonInteractionVisual glow,
        DungeonInteractionVisual bead,
        OracleRoomData room,
        bool collected,
        Func<long> animationTick,
        Action<DungeonEssence, Player> triggered,
        DungeonEssenceDefinition definition)
    {
        _entities = entities;
        AssetRoot = essence.AssetRoot;
        _record = record;
        _definition = definition;
        _triggered = triggered;
        _collected = collected;
        Name = $"DungeonEssence_{definition.Index}";
        Position = record.Position;
        _precisePosition = Position;
        ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex; // objectSetVisible81.
        Visible = false;
        _essence = Load(essence, 0);
        _pedestalVisual = pedestal; _glowVisual = glow;
        _room = room; _animationTick = animationTick;
        for (int index = 0; index < _beads.Length; index++)
            _beads[index] = Load(bead, index);

    }

    public bool BlocksLink(Vector2 linkCenter) => _pedestal?.BlocksLink(linkCenter) == true;

    internal DungeonEssencePedestal CreatePedestal() =>
        _pedestal = new(_record.Position, _pedestalVisual, _room, _animationTick);
    internal DungeonEssenceGlow CreateGlow(NativeInteractionState state, int parentSlot) =>
        _glow = new(this, _glowVisual, state, parentSlot);
    private void InitializeState()
    {
        if (Initialized) return;
        Initialized = true;
        _entities.CreateEssenceChildren(this);
        Visible = !_collected;
        NativeVisibleFlags = _collected ? (byte)0 : (byte)0x81;
        _zFixed = -0x1000;
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    { InitializeState(); return Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden; }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (frame.Player.IsDying) return; // interactionCode7f's wLinkDeathTrigger gate.
        if (!Initialized) { InitializeState(); return; }
        if (_collected)
        {
            QueueRedraw();
            return;
        }

        switch (_state)
        {
            case MotionState.Waiting:
                // native state1 returns before both floating and approach
                // detection on the other three updates.
                if ((frame.Counter & 3) != 0) break;
                _floatCounter = (_floatCounter + 1) & 0xff;
                _zFixed = (-16 + FloatOffsets[_floatCounter & 0x0f]) << 8;
                if (!_triggerSent && CanTrigger(frame.Player))
                {
                    _triggerSent = true;
                    _approachAngle = OracleObjectMovement.Shared.RelativeAngle(_precisePosition, frame.Player.Position);
                    _state = MotionState.Approaching;
                    _triggered(this, frame.Player);
                }
                break;

            case MotionState.Approaching:
            {
                _approachAngle = OracleObjectMovement.Shared.RelativeAngle(
                    _precisePosition, frame.Player.Position);
                Position = NativeObjectMovement.ApplySpeed(
                    _entities.RuntimeState, ref _precisePosition, ApproachSpeed, _approachAngle);
                if (Player.EnemyCollisionOverlaps(frame.Player.Position, NativeContactBounds()))
                {
                    _collisionRadiusX = 6;
                    _state = MotionState.Falling;
                    _speedZ = 0;
                }
                break;
            }

            case MotionState.Falling:
                if (OracleObjectMath.UpdateSpeedZ(ref _zFixed, ref _speedZ, 0x08) ||
                    (Player.EnemyCollisionOverlaps(frame.Player.Position, NativeContactBounds()) &&
                     // _checkCollidedWithLink subtracts object.zh from
                     // Link.zh; unlike enemy/item collisions, -7 is excluded.
                     RoomEntityManager.ObjectCollisionZOverlaps(frame.Player.EnemyContactZ, _zFixed >> 8, 7)))
                {
                    _delay = 30;
                    _state = MotionState.Delay;
                }
                break;

            case MotionState.Delay:
                if (--_delay == 0)
                {
                    _heldBy = frame.Player;
                    // the room-event callback publishes state04 alongside
                    // the textbox; Link applies the pose two dispatches later.
                    // State4 writes only yh/xh; the moving essence keeps
                    // its own fractional bytes rather than copying Link's.
                    _precisePosition = frame.Player.Position.Floor() + new Vector2(0, -14) +
                        _precisePosition - _precisePosition.Floor();
                    Position = OracleObjectMath.ToPixelPosition(_precisePosition);
                    // State4's ldi/inc sequence clears zh and speed, leaving
                    // the low Z byte from the fall untouched.
                    _zFixed &= 0xff;
                    _state = MotionState.Held;
                }
                break;

        }

        QueueRedraw();
    }

    private Rect2 NativeContactBounds()
    {
        var radii = new Vector2(_collisionRadiusX, CollisionRadiusY);
        return new Rect2(Position - radii, radii * 2);
    }

    internal override void ClearNativeScrollVisibility()
    {
        NativeVisibleFlags = 0;
        base.ClearNativeScrollVisibility();
    }

    internal void BindNativeScriptState(Func<(int? State, int? Counter)> reader) => _nativeScriptState = reader;

    internal void StartEnergySwirl()
    {
        _swirl = true;
        _energyParts = _entities.CreateEnergySwirl(Position);
        QueueRedraw();
    }

    internal void StopEnergySwirl()
    {
        if (_swirl) _entities.RuntimeState.SetWramByte(BlueEnergyBeadDatabase.For(_entities.AssetRoot).DeleteAddress, 1);
        _swirl = false;
        QueueRedraw();
    }

    internal void ReleasePlayerPose()
    {
        _heldBy?.EndGetItemTwoHandPose();
        _heldBy = null;
    }

    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) =>
        SetTransitionDrawOffset(offset);

    public override void _Draw()
    {
        Vector2 transition = TransitionDrawOffset;
        if (_collected || !Initialized)
            return;

        int z = _zFixed >> 8;
        Vector2 itemOffset = new Vector2(-16, -16 + z) + transition;
        DrawTexture(_essence.CurrentTexture, itemOffset);

    }

    private EnemyAnimationPlayer Load(
        DungeonInteractionVisual visual,
        int animation)
    {
        var player = new EnemyAnimationPlayer(this, visual.Animations.Length);
        player.Load(
            EnemyVisualSource.LoadComposite(visual.Sprites, visual.AssetRoot),
            visual.Animations,
            visual.TileBase,
            visual.Palette,
            sourceGrayscaleInverted: visual.SourceGrayscaleInverted);
        player.SetAnimation(animation);
        return player;
    }

    private bool CanTrigger(Player player)
    {
        if (!player.IsGroundedForFloorButton || player.IsCarryingObject ||
            player.IsHoldingItemOneHand || player.IsHoldingItemTwoHands)
        {
            return false;
        }
        Vector2 delta = player.Position.Floor() - Position.Floor();
        // objectCheckCenteredWithLink includes +/-4. The distance helper
        // uses Manhattan distance, with ties selecting the horizontal axis.
        float x = Mathf.Abs(delta.X);
        return delta.Y > x && x <= 4 && delta.Y + x < 20;
    }

}

internal enum MotionState
{
    Waiting,
    Approaching,
    Falling,
    Delay,
    Held
}

internal readonly record struct DungeonEssenceDefinition(
    int Index,
    string Message,
    Warp ExitWarp,
    int TextId = -1);

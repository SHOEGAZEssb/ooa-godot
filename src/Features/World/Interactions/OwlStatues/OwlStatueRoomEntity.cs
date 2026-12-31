
namespace Oracles;

/// <summary>
/// PART_OWL_STATUE ($13). The part installs its own solid floor cell, accepts
/// only a Mystery Seed collision, emits six sparkles, and selects TX_39xx from
/// its source subid.
/// </summary>
internal sealed partial class OwlStatueRoomEntity : TransitionOffsetNode2D,
    IRoomEntity, IFixedRoomEntity, ISeedCollisionTarget, IObjectCollisionHeightRoomEntity,
    IScreenTransitionPreloadRoomEntity, INativeObjectGraphicsInitialization
{
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    public int CollisionZ => 0;
    private readonly OwlStatueRecord _record;
    private readonly Action<int, string, Vector2> _messageRequested;
    private readonly EnemyAnimationPlayer _animation;
    private readonly Func<OwlStatueSparkleSpawn,bool> _tryCreateSparkle;
    private int _counter;
    private bool _activationPending, _nativeInitialized;
    private readonly OracleRoomData _room;
    private readonly Func<long> _animationTick;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => !_nativeInitialized ? PartGraphicsHeaders.For(AssetRoot).Get(PartId.OwlStatue) : null;

    internal OwlStatueRoomEntity(
        RoomObjectRecord source,
        OwlStatueRecord record,
        OracleRoomData room,
        Action<int, string, Vector2> messageRequested,
        Func<OwlStatueSparkleSpawn,bool> tryCreateSparkle,
        Func<long> animationTick)
    {
        AssetRoot = room.AssetRoot;
        if (source.Kind != RoomObjectKind.ReservingPart ||
            source.Id != PartId.OwlStatue ||
            source.SubId != record.SubId ||
            source.PackedPosition < 0)
        {
            throw new InvalidOperationException(
                $"{source.Source} cannot create PART_OWL_STATUE.");
        }

        _record = record;
        _room = room;
        _animationTick = animationTick;
        _messageRequested = messageRequested;
        _tryCreateSparkle = tryCreateSparkle;
        Name = $"OwlStatue_{record.SubId:x2}";
        // objectSetVisible83 fixes PART_OWL_STATUE at source priority 3.
        ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex;
        Position = new Vector2(
            (source.PackedPosition & 0x0f) * OracleRoomData.MetatileSize + 8,
            (source.PackedPosition >> 4) * OracleRoomData.MetatileSize + 8);

        Image sourceImage = OracleGraphicsCache.LoadImage(
            AssetRoot + $"gfx/{record.Sprite}.png");
        _animation = new EnemyAnimationPlayer(this, 2);
        _animation.Load(
            sourceImage,
            [record.IdleAnimation, record.SpeakingAnimation],
            record.TileBase,
            record.Palette);
        _animation.SetAnimation(0);
        Visible = false;
    }

    private void AdmitNativeStateZero()
    {
        if (_nativeInitialized) return;
        _nativeInitialized = true;
        _room.SetPositionTileAndCollision(Position, (byte)_record.FloorTile, (byte)_record.FloorCollision,
            _animationTick(), preserveRenderedTile: true);
        Visible = true;
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        AdmitNativeStateZero();
        return ScreenTransitionPresentation.Visible;
    }

    public Node2D Node => this;
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) =>
        SetTransitionDrawOffset(offset);
    internal OwlStatueState State { get; private set; }
    internal int NativeSubId => _record.SubId;
    internal int NativeState => _nativeInitialized ? 1 + (int)State : 0;
    internal int NativeRenderOamFlags => _animation.BasePalette; // partData $13, bank zero
    internal int NativeRenderVisibleFlags => 0x80 | ObjectDrawPriority.ToVisibleBucket(ZIndex);
    internal int Counter => _counter;
    internal int ElapsedUpdates { get; private set; }
    internal int AnimationIndex => _animation.AnimationIndex;
    internal Rect2 CollisionBounds => new(
        Position - new Vector2(_record.RadiusX, _record.RadiusY),
        new Vector2(_record.RadiusX * 2, _record.RadiusY * 2));

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns)
    {
        ElapsedUpdates++;
        if (!_nativeInitialized) { AdmitNativeStateZero(); return; }
        // partCode13 consumes the post-object hit on its next visit and
        // decrements the activation counter on that same visit.
        if (_activationPending)
        {
            _activationPending = false;
            State = OwlStatueState.Activating;
            _counter = _record.ActivationCounter;
        }
        switch (State)
        {
            case OwlStatueState.Idle:
                return;

            case OwlStatueState.Activating:
                _counter--;
                if (_counter == 0)
                {
                    State = OwlStatueState.Speaking;
                    _counter = _record.SpeakingCounter;
                    _animation.SetAnimation(1);
                    return;
                }
                if ((_counter & 0x07) == 0)
                {
                    int offsetIndex = (_counter >> 3) - 1;
                    _tryCreateSparkle(new OwlStatueSparkleSpawn(
                        Position + _record.SparkleOffsets[offsetIndex],
                        _record.Sparkle, _record.SparkleSubId));
                }
                return;

            case OwlStatueState.Speaking:
                _counter--;
                if (_counter == 0)
                {
                    State = OwlStatueState.Idle;
                    _animation.SetAnimation(0);
                    return;
                }
                if (_counter == _record.TextCounter)
                {
                    _messageRequested(
                        _record.TextId,
                        _record.Message,
                        Position);
                }
                return;

            default:
                throw new ArgumentOutOfRangeException(
                    nameof(State), State, "Unknown Owl Statue state.");
        }
    }

    public SeedCollisionResponse ApplySeedCollision(Rect2 hitbox, Vector2 sourcePosition,
        SeedRecord seed, int collisionType, ICollection<RoomEntitySpawn> spawns)
    {
        var result = ApplySeedHit(hitbox, sourcePosition, seed.SeedItem, spawns);
        return result == SeedHitResult.None ? default : new(true, result, DisableCollision: true);
    }

    public SeedHitResult ApplySeedHit(
        Rect2 hitbox,
        Vector2 sourcePosition,
        int seedItem,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (!_nativeInitialized || seedItem != ItemId.MysterySeed ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(CollisionBounds, hitbox))
        {
            return SeedHitResult.None;
        }

        // func_07_47b7 still terminates the Mystery Seed against a priority-
        // guarded Owl while the part's state >= 2; only the activation is
        // suppressed.
        if (State == OwlStatueState.Idle)
            _activationPending = true;
        return SeedHitResult.Activate;
    }

    public override void _Draw()
    {
        if (Visible && _animation.HasFrames)
        {
            DrawTexture(
                _animation.CurrentTexture,
                new Vector2(-16, -16) + TransitionDrawOffset);
        }
    }
}

internal enum OwlStatueState
{
    Idle,
    Activating,
    Speaking
}

internal sealed record OwlStatueSparkleSpawn(
    Vector2 Position,
    InteractionSparkleVisual Visual, int SubId = 0) : RoomEntitySpawn;

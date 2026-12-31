
namespace Oracles;

/// <summary>
/// PART_BALL $38: one shared-RNG speed decision, sword knockback reflection,
/// two side probes for target collisions, and the original 8.8 speed bytes.
/// </summary>
internal sealed partial class ShootingGalleryBall : TransitionOffsetNode2D
{
    private ShootingGalleryEventDatabase _database = null!;
    private ShootingGalleryEventRecord _record;
    private ShootingGallerySession _session = null!;
    private OracleRoomData _room = null!;
    private OracleRandom _random = null!;
    private Action<int> _playSound = null!;
    private Func<long> _animationTick = null!;
    private OracleRuntimeState? _runtime;
    private Func<Vector2,Vector2> _toScreen = static position => position;
    private Texture2D _texture = null!;
    private Vector2 _precisePosition;
    private ShootingGalleryBallState _state;
    private int _angle;
    private int _speed;
    private int _collisionCounter;

    private int _nativeVisibleFlags;
    internal int NativeVisibleFlags => _nativeVisibleFlags;
    internal int NativeRenderOamFlags =>
        (PartGraphicsHeaders.For(AssetRoot).GetInitialOamFlags(0x38) & 0xf8) | _record.BallPalette;
    internal override void ClearNativeScrollVisibility()
    {
        _nativeVisibleFlags = 0;
        base.ClearNativeScrollVisibility();
    }
    internal bool Finished { get; private set; }
    internal ShootingGalleryBallState State => _state;
    internal int Angle => _angle;
    internal Vector2 PrecisePosition => _precisePosition;
    // The source collision scan publishes a hit/knockback angle while
    // retaining state1 and the incoming angle until the next part visit.
    internal int NativeState => _state==ShootingGalleryBallState.DeflectionPending?1:(int)_state;
    internal int NativeAngle => _state==ShootingGalleryBallState.DeflectionPending?_record.BallAngle:_angle;
    internal int Speed => _speed;
    internal int CollisionCounter => _collisionCounter;
    internal int ElapsedUpdates { get; private set; }
    internal Rect2 CollisionBounds => new(
        Position - new Vector2(_record.BallRadiusX, _record.BallRadiusY),
        new Vector2(_record.BallRadiusX * 2, _record.BallRadiusY * 2));

    internal void Initialize(
        ShootingGalleryEventDatabase database,
        ShootingGallerySession session,
        OracleRoomData room,
        OracleRandom random,
        Vector2 position,
        Action<int> playSound,
        Func<long> animationTick,
        OracleRuntimeState? runtime = null,
        Func<Vector2,Vector2>? toScreen = null)
    {
        AssetRoot = room.AssetRoot;
        Visible = false;
        _database = database;
        _record = database.Record;
        _session = session;
        _room = room;
        _random = random;
        _playSound = playSound;
        _animationTick = animationTick;
        _runtime = runtime;
        _toScreen = toScreen ?? (static position => position);
        _precisePosition = position;
        Position = OracleObjectMath.ToPixelPosition(position);

        Image source = OracleGraphicsCache.LoadImage(
            AgesGameContent.AssetRoot + $"gfx/{_record.BallSprite}.png");
        AnimationFrameDefinition[] frames =
            OracleGraphicsCache.GetAnimationDefinition(
                _record.BallAnimation).Frames;
        if (frames.Length != 1)
            throw new InvalidOperationException(
                "PART_BALL $38 requires its one-frame imported animation.");
        _texture = OracleOamCompositor.BuildOamTexture(
            source,
            frames[0].EncodedOam,
            _record.BallTileBase,
            _record.BallPalette);
        QueueRedraw();
    }

    internal void UpdateFrame(ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished)
            return;
        ElapsedUpdates++;

        if (_collisionCounter > 0)
        {
            _collisionCounter--;
            return;
        }

        switch (_state)
        {
            case ShootingGalleryBallState.Initializing:
                _state = ShootingGalleryBallState.Incoming;
                _nativeVisibleFlags = 0x81;
                Visible = true;
                _angle = _record.BallAngle;
                QueueRedraw();
                bool slow = (_random.Next().Value & 0x0f) < 4;
                _speed = slow
                    ? _record.BallSlowSpeed
                    : _record.BallFastSpeed;
                _playSound(slow
                    ? _record.SlowSound
                    : _record.ThrowSound);
                return;

            case ShootingGalleryBallState.Incoming:
                UpdateIncoming();
                return;

            case ShootingGalleryBallState.DeflectionPending:
                _state = ShootingGalleryBallState.Reflected;
                _speed = _record.BallReflectedSpeed;
                _collisionCounter = 0;
                _playSound(_record.ClinkSound);
                return;

            case ShootingGalleryBallState.Reflected:
                UpdateReflected(spawns);
                return;

            default:
                throw new ArgumentOutOfRangeException();
        }
    }

    internal bool Deflect(Rect2 hitbox, Vector2 sourcePosition)
    {
        if (Finished ||
            _state != ShootingGalleryBallState.Incoming ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(CollisionBounds,hitbox))
        {
            return false;
        }

        // collision writes knockbackAngle; it retains the coordinate low
        // bytes for the next original objectApplySpeed call.
        _state = ShootingGalleryBallState.DeflectionPending;
        _angle = OracleObjectMovement.Shared.RelativeAngle(
            sourcePosition, Position);
        return true;
    }

    public override void _Draw()
    {
        if (!Finished && _state!=ShootingGalleryBallState.Initializing)
        {
            DrawTexture(
                _texture,
                new Vector2(-16, -16) + TransitionDrawOffset);
        }
    }

    private void UpdateIncoming()
    {
        if (!WithinScreen(Position))
        {
            Finish(strike: false);
            return;
        }

        // @func_6b00 accepts only collision value $0f. The launcher tile uses
        // partial collision $0a: the ball occupies a solid quarter while
        // emerging, but the source deliberately ignores that shape and keeps
        // moving. The closed entrance uses $0f and produces the strike.
        if (WithinRoom(Position) &&
            _room.GetTerrainInfo(Position).Collision == 0x0f)
        {
            _playSound(_record.StrikeSound);
            Finish(strike: true);
            return;
        }

        Position = NativeObjectMovement.ApplySpeed(_runtime,
            ref _precisePosition, _speed, _angle);
        QueueRedraw();
    }

    private void UpdateReflected(ICollection<RoomEntitySpawn> spawns)
    {
        if (!WithinScreen(Position))
        {
            Finish(strike: false);
            return;
        }

        bool hit = TryHitTarget(Position + Vector2.Left, spawns);
        hit |= TryHitTarget(Position + Vector2.Right, spawns);
        if (hit)
            _collisionCounter = 3;

        Position = NativeObjectMovement.ApplySpeed(_runtime,ref _precisePosition,_speed,_angle);
        QueueRedraw();
    }

    private bool TryHitTarget(
        Vector2 point,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (_session.HitCount >= 2 || !WithinRoom(point))
            return false;
        byte tile = _room.GetMetatile(point);
        int type = _record.TargetType(tile);
        if (type < 0)
            return false;

        int previousHits = _session.HitCount;
        _session.RecordTargetHit(type);
        _room.SetPositionTileAndCollision(
            PackedPositionCenter(_room.GetPackedPosition(point)),
            (byte)_record.FloorTile,
            null,
            _animationTick());
        if (previousHits == 0)
            _playSound(_record.SwitchSound);
        // func_6bca creates angles$03,$02,$01,$00 in physical slot order.
        for (int angle = _database.Debris.Count - 1; angle >= 0; angle--)
        {
            spawns.Add(new ShootingGalleryTargetDebrisSpawn(
                PackedPositionCenter(_room.GetPackedPosition(point)),
                type,
                angle));
        }
        return true;
    }

    private void Finish(bool strike)
    {
        if (Finished)
            return;
        if (!strike && _session.HitCount == 0)
            _playSound(_record.ErrorSound);
        _session.FinishBall(strike);
        Finished = true;
        Visible = false;
        QueueRedraw();
    }

    private bool WithinScreen(Vector2 position) =>
        OracleObjectMath.IsInsideOriginalScreenBoundary(_toScreen(position));

    private bool WithinRoom(Vector2 position) =>
        position.X >= 0 &&
        position.X < _room.Width &&
        position.Y >= 0 &&
        position.Y < _room.Height;

    private static Vector2 PackedPositionCenter(int packed) => new(
        (packed & 0x0f) * OracleRoomData.MetatileSize + 8,
        (packed >> 4) * OracleRoomData.MetatileSize + 8);
}

internal sealed class ShootingGalleryBallRoomEntity(
    ShootingGalleryBall ball)
    : RoomEntityAdapter<ShootingGalleryBall>(
        ball, ball.SetTransitionDrawOffset, NativeObjectPool.Part),
        IFixedRoomEntity, ISwordHittableRoomEntity, IRoomEntityLifetime,
        IPostObjectMeleeCollisionRoomEntity,
        IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    public bool Finished => Entity.Finished;
    public bool MeleeReportsContact => true;
    public SwordContactFlags MeleeContactFlags => SwordContactFlags.Part;
    public bool UpdatesDuringDialogue => Entity.State == ShootingGalleryBallState.Initializing;
    public bool UpdatesDuringRoomEntityFreeze => UpdatesDuringDialogue;

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns)
    {
        _ = frame;
        Entity.UpdateFrame(spawns);
    }

    public bool ApplySwordHit(
        Rect2 hitbox,
        Vector2 sourcePosition,
        int damage,
        EnemyKnockbackStrength knockbackStrength,
        ICollection<RoomEntitySpawn> spawns)
    {
        _ = damage;
        _ = knockbackStrength;
        _ = spawns;
        return Entity.Deflect(hitbox, sourcePosition);
    }
}

internal enum ShootingGalleryBallState
{
    Initializing,
    Incoming,
    DeflectionPending,
    Reflected
}

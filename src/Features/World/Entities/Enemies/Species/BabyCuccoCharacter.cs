
namespace Oracles;

/// <summary>
/// ENEMY_BABY_CUCCO $33:$00. These non-combat enemies follow Link until
/// close, consume the shared RNG once per near update for their 1-in-64 hop,
/// and use the common weight-0 bracelet proxy while carried and thrown.
/// </summary>
internal partial class BabyCuccoCharacter : EnemyCharacter, ITerrainShadowSource
{
    internal override bool InitializationPending => _state == BabyCuccoState.Uninitialized;

    int? ITerrainShadowSource.TerrainShadowZHigh => ZFixed >> 8;
    private static BabyCuccoBehaviorProfile _behavior => CommonEnemyMotion.Shared.BabyCucco;
    private OracleRandom _random = null!;
    private OracleRoomData _room = null!;
    private EnemyTerrainMovement _movement = null!;
    private BraceletDatabaseRecord _bracelet;
    private BombRecord _throwing = null!;
    private Action<int> _soundRequested = null!;
    private Action<Rect2, int, int, int> _applyThrownObjectHit = null!;
    private BabyCuccoState _state;
    private BraceletGrabGeometry _grab = null!;
    private Player? _holder;
    private bool _heldInitializationPending;
    private int _angle;
    private CarriedObjectMotion _carried;

    internal ImportedEnemyDefinition Record { get; private set; }
    internal BabyCuccoState State => _state;
    internal int NativeAngle => _angle;
    internal int NativeSpeed => InitializationPending ? 0 : _behavior.SpeedRaw;
    internal int ZFixed => _carried.ZFixed;
    internal int SpeedZ => _carried.SpeedZ;
    internal Vector2I ThrowDirection => _carried.Direction;
    internal int ThrowSpeedRaw => _carried.SpeedRaw;
    internal int CurrentAnimationFrame => AnimationFrame;
    internal ulong CurrentAnimationPixelHash =>
        OracleGraphicsCache.PixelHash(CurrentAnimationTexture.GetImage());
    internal override bool CollisionEnabled => false;
    protected override Vector2 AnimationDrawOffset =>
        Animation.CurrentOffset + Vector2.Down * (_carried.ZFixed >> 8);

    internal void Initialize(
        ImportedEnemyDefinition record,
        OracleRoomData room,
        Vector2 position,
        OracleRandom random,
        BraceletDatabaseRecord bracelet,
        BombRecord throwing,
        Action<int> soundRequested,
        Action<Rect2, int, int, int> applyThrownObjectHit,
        int initialZHigh = 0)
    {
        AssetRoot = record.AssetRoot;
        if (record.Id != EnemyId.BabyCucco || record.SubId != 0x00 ||
            record.Animations.Length != 2)
        {
            throw new InvalidOperationException(
                $"BabyCuccoCharacter requires ENEMY_BABY_CUCCO $33:$00, " +
                $"got ${record.Id:x2}:${record.SubId:x2}.");
        }
        Record = record;
        _room = room;
        _random = random;
        _bracelet = bracelet;
        _grab = new(room.AssetRoot);
        _throwing = throwing;
        _soundRequested = soundRequested;
        _applyThrownObjectHit = applyThrownObjectHit;
        _movement = new EnemyTerrainMovement(this, room);
        _state = BabyCuccoState.Uninitialized;
        _angle = ObjectAngle.Up;
        _carried = new CarriedObjectMotion(position);
        _carried.ZFixed = initialZHigh << 8;
        InitializeEnemy(
            position,
            EnemyCharacterConfiguration.FromImported(record), deferNativeInitialization: true);
        Visible = false;
    }

    internal void EnterRoom(OracleRoomData room)
    {
        _room = room;
        _movement = new EnemyTerrainMovement(this, room);
    }

    internal void InitializeStateZero()
    {
        if (!InitializationPending) return;
        ConsumeNativeStandardInit(_random);
        _state = BabyCuccoState.Following;
        Visible = true;
        QueueRedraw();
    }

    internal void UpdateFrame(
        Player player,
        ICollection<RoomEntitySpawn> spawns)
    {
        _ = spawns;
        if (IsDead)
            return;

        switch (_state)
        {
            case BabyCuccoState.Uninitialized:
                InitializeStateZero();
                return;

            case BabyCuccoState.Following:
                UpdatePriority(player);
                _angle = OracleObjectMovement.Shared.RelativeAngle(
                    OracleObjectMath.ToPixelPosition(Position),
                    OracleObjectMath.ToPixelPosition(player.Position));
                SetAnimation(_angle < _behavior.AnimationAngleThreshold ? 1 : 0);
                if (ManhattanDistance(player.Position) <
                    _behavior.ProximityDistance)
                {
                    if ((_random.Next().Value & _behavior.RandomHopMask) == 0)
                    {
                        _state = BabyCuccoState.Hopping;
                        _carried.SpeedZ = _behavior.HopSpeedZ;
                    }
                    return;
                }
                _movement.MoveUsingAdjacentWalls(
                    _angle,
                    _behavior.SpeedRaw,
                    allowHoles: false,
                    topDown: false);
                AdvanceAnimation();
                return;

            case BabyCuccoState.Hopping:
                if (OracleObjectMath.UpdateSpeedZ(
                    ref _carried.ZFixed,
                    ref _carried.SpeedZ,
                    _behavior.HopGravity))
                {
                    _carried.ZFixed = 0;
                    _state = BabyCuccoState.Following;
                    QueueRedraw();
                    return;
                }
                AdvanceAnimation();
                QueueRedraw();
                return;

            case BabyCuccoState.Held:
                UpdateHeld(player);
                return;

            case BabyCuccoState.Thrown:
                UpdateThrown();
                return;

            default:
                throw new InvalidOperationException(
                    $"Unsupported Baby Cucco state {_state}.");
        }
    }

    internal bool TryUseBracelet(Player player, Vector2I releaseDirection)
    {
        if (_state == BabyCuccoState.Held && _holder == player)
        {
            Release(player, releaseDirection);
            return true;
        }
        // The candidate was published by the preceding state-eight visit.
        // Recheck the native buffered collision geometry before admission.
        if (_state is not (BabyCuccoState.Following or BabyCuccoState.Hopping) ||
            player.IsCarryingObject || player.CutsceneControlled || !player.IsOnGroundForBracelet ||
            player.Inventory.BraceletLevel == 0 ||
            !_grab.Overlaps(new(player.EnemyContactPosition - player.NativeLinkCollisionRadii,
                player.NativeLinkCollisionRadii * 2), player.EnemyContactZ,
                OracleObjectMath.StrictCardinalDirectionIndex(player.FacingVector), CollisionBounds,
                ZFixed >> 8, NativeHitPending))
            return false;

        _state = BabyCuccoState.Held;
        _holder = player;
        _heldInitializationPending = true;
        player.BeginCarriedObjectPose();
        return true;
    }

    private void UpdateHeld(Player player)
    {
        if (_holder != player) return;
        if (!player.IsCarryingObject) { Release(player, Vector2I.Zero); return; }
        int animation = HeldAnimationIndex(player.FacingVector);
        if (_heldInitializationPending || AnimationIndex != animation)
        {
            RestartAnimation(animation);
            _heldInitializationPending = false;
        }
        else AdvanceAnimation();
        ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex;
        QueueRedraw();
    }

    // updateGrabbedObjectPosition is the shared final object-pass copy.
    internal void UpdateHeldPosition(Player player)
    {
        if (_state != BabyCuccoState.Held || _holder != player || !player.IsCarryingObject) return;
        Vector2 fraction = Position - Position.Floor();
        int zFraction = _carried.ZFixed & 255;
        _carried.Hold(player);
        _carried.GroundPosition += fraction;
        _carried.ZFixed = ((_carried.ZFixed + (player.EnemyContactZ << 8)) & ~255) | zFraction;
        Position = _carried.GroundPosition;
        QueueRedraw();
    }

    private void Release(Player player, Vector2I releaseDirection)
    {
        _state = BabyCuccoState.Thrown;
        _holder = null;
        _heldInitializationPending = false;
        _carried.Release(player, releaseDirection, _bracelet);
        Position = OracleObjectMath.ToPixelPosition(_carried.GroundPosition);
        QueueRedraw();
    }

    private void UpdateThrown()
    {
        _carried.AdvanceHorizontal(
            _throwing, _room, ApplyMovementSpeed);
        bool landed = _carried.AdvanceVertical(_bracelet);
        Position = OracleObjectMath.ToPixelPosition(_carried.GroundPosition);
        if (!WithinRoom(Position))
        {
            Finish();
            return;
        }

        _applyThrownObjectHit(
            CarriedObjectMotion.CollisionBounds(Position, _bracelet),
            _carried.ZFixed >> 8,
            _bracelet.CollisionZRadius,
            _bracelet.Damage);

        if (!landed)
        {
            AdvanceAnimation();
            QueueRedraw();
            return;
        }

        _soundRequested(_throwing.LandingSound);
        if (!_carried.Bounce(_throwing))
        {
            _state = BabyCuccoState.Following;
            ZIndex = ObjectDrawPriority.BehindLinkZIndex;
        }
        else
        {
            AdvanceAnimation();
        }
        QueueRedraw();
    }

    private void UpdatePriority(Player player) =>
        ZIndex = ObjectDrawPriority.RelativeToLink(Position.Y, player, _carried.ZFixed >> 8);

    private int ManhattanDistance(Vector2 target)
    {
        Vector2 source = OracleObjectMath.ToPixelPosition(Position);
        target = OracleObjectMath.ToPixelPosition(target);
        return Mathf.Abs((int)target.X - (int)source.X) +
            Mathf.Abs((int)target.Y - (int)source.Y);
    }

    private static int HeldAnimationIndex(Vector2I facing) =>
        facing is { Y: < 0 } or { X: > 0 } ? 1 : 0;

    private bool WithinRoom(Vector2 point) =>
        point.X >= 0 && point.X < _room.Width &&
        point.Y >= 0 && point.Y < _room.Height;

}

internal enum BabyCuccoState
{
    Uninitialized = 0,
    Held = 2,
    Following = 8,
    Hopping = 9,
    Thrown = 10
}

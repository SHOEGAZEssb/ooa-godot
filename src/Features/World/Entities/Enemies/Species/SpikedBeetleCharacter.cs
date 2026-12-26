
namespace Oracles;

/// <summary>
/// ENEMY_SPIKED_BEETLE $14:$00. Its normal shell rejects sword damage; a
/// shovel or raised shield enters the source-defined airborne flipped mode,
/// where ordinary sword and Ember Seed damage become effective.
/// </summary>
internal partial class SpikedBeetleCharacter : EnemyCharacter, ITerrainShadowSource
{
    internal override bool InitializationPending => _state == SpikedBeetleState.Uninitialized;

    int? ITerrainShadowSource.TerrainShadowZHigh => ZHigh;
    private SpikedBeetleBehaviorProfile Behavior { get; set; } = null!;
    internal int FlippedCollisionMode => Behavior.FlippedMode;
    private OracleRandom _random = null!;
    private EnemyTerrainMovement _movement = null!;
    private Action<int> _soundRequested = null!;
    private SpikedBeetleState _state;
    private int _counter1;
    private int _counter2;
    private int _angle;
    private int _speed;
    private int _zFixed;
    private int _speedZ;
    private bool _flippedCollision;
    private bool _flippedRebound;
    private bool _pendingFlipHit;
    internal override bool NativeHitPending => _pendingFlipHit || base.NativeHitPending;
    private protected override void ClearNativeHitStatus()
    {
        _pendingFlipHit = false;
        base.ClearNativeHitStatus();
    }
    private bool _lastSwordHitWasFlipped;

    internal ImportedEnemyDefinition Record { get; private set; }
    internal SpikedBeetleState State => _state;
    internal int Counter1 => _counter1;
    internal int Counter2 => _counter2;
    internal int Angle => _angle;
    internal int Speed => _speed;
    internal int ZFixed => _zFixed;
    internal int ZHigh => _zFixed >> 8;
    internal int SpeedZ => _speedZ;
    internal bool FlippedCollision => _flippedCollision;
    internal bool FlippedRebound => _flippedRebound;
    internal bool FlipHitPending => _pendingFlipHit;

    internal int ArmoredAttackerKnockbackFrames(EnemyKnockbackStrength strength) =>
        strength == EnemyKnockbackStrength.None ? 0 : CommonEnemyBehavior.Shared.ArmoredSwordRecoil[(int)strength - 1].Value;

    protected override Vector2 AnimationDrawOffset =>
        new(-16, -16 + ZHigh);

    internal void Initialize(
        ImportedEnemyDefinition record,
        OracleRoomData room,
        Vector2 position,
        OracleRandom random,
        Action<int> soundRequested)
    {
        AssetRoot = record.AssetRoot;
        Behavior = SpikedBeetleBehaviorProfile.For(AssetRoot);
        Record = record;
        InitializeEnemy(
            position,
            EnemyCharacterConfiguration.FromImported(record), deferNativeInitialization: true);
        _random = random;
        _movement = new EnemyTerrainMovement(this, room);
        _soundRequested = soundRequested;
        _state = SpikedBeetleState.Uninitialized;
        Visible = false;
        _counter1 = 0;
        _counter2 = 0;
        _angle = ObjectAngle.Up;
        _speed = 0;
        _zFixed = 0;
        _speedZ = 0;
        _flippedCollision = false;
        _flippedRebound = false;
        _pendingFlipHit = false;
        _lastSwordHitWasFlipped = false;
        ConfigureSwordKnockback(
            room,
            EnemyKnockbackMotion.Terrain,
            checksHazards: true,
            nativeSpeed: () => _speed);
        ConfigureHazards(room, zPosition: () => ZHigh);
    }

    internal void InitializeState()
    {
        if (!InitializationPending) return;
        ConsumeNativeStandardInit(_random);
        Visible = true;
        SetRandomAngleAndCounter();
        _speed = Behavior.WanderSpeedRaw;
        _state = SpikedBeetleState.Wandering;
    }

    internal void UpdateFrame(Vector2 linkPosition)
    {
        if (IsDead)
            return;

        // a source collision writes "just hit"; the next enemy update
        // dispatches that status before the ordinary state.
        if (_pendingFlipHit)
        {
            AdvanceInvincibilityCounter();
            if (CheckHazards())
                return;
            _pendingFlipHit = false;
            if (_state != SpikedBeetleState.Flipped)
                BeginFlip();
            else
                _flippedRebound = _zFixed < 0;
            return;
        }

        if (_flippedRebound && KnockbackCounter != 0 && !NativeHitPending)
        {
            AdvanceInvincibilityCounter();
            if (CheckHazards())
                return;
            UpdateFlippedRebound();
            return;
        }

        // ordinary armored sword hits continue AI; the flip hit has its own branch above.
        if (BeginFrame(continueDuringJustHit: true))
            return;
        if (CheckHazards())
            return;

        switch (_state)
        {
            case SpikedBeetleState.Uninitialized:
                InitializeState();
                return;

            case SpikedBeetleState.Wandering:
                if (IsCenteredWithLink(
                    linkPosition, Behavior.ApproachAxisRadius))
                {
                    BeginCharge(linkPosition);
                    return;
                }

                _counter1 = DecrementByte(_counter1);
                if (_counter1 == 0 ||
                    !_movement.MoveUsingAdjacentWalls(
                        _angle,
                        _speed,
                        allowHoles: false,
                        topDown: false))
                {
                    SetRandomAngleAndCounter();
                    return;
                }
                AdvanceAnimation();
                return;

            case SpikedBeetleState.Charging:
                // ecom_decCounter2 saturates at zero, unlike counter1's
                // unconditional byte decrement. Zero is not a charge timeout.
                if (_counter2 != 0)
                    _counter2--;
                if ((_counter2 & Behavior.ChargeAccelerationMask) == 0 &&
                    _speed < Behavior.ChargeMaximumSpeedRaw)
                {
                    _speed += Behavior.ChargeSpeedStepRaw;
                }
                if (_movement.MoveUsingAdjacentWalls(
                    _angle,
                    _speed,
                    allowHoles: false,
                    topDown: false))
                {
                    AdvanceAnimation();
                    return;
                }

                _state = SpikedBeetleState.Resting;
                _counter1 = Behavior.WallRestFrames;
                return;

            case SpikedBeetleState.Resting:
                if (IsCenteredWithLink(
                    linkPosition, Behavior.ApproachAxisRadius))
                {
                    BeginCharge(linkPosition);
                    return;
                }
                _counter1 = DecrementByte(_counter1);
                if (_counter1 != 0)
                {
                    AdvanceAnimation();
                    return;
                }

                _state = SpikedBeetleState.Wandering;
                _speed = Behavior.WanderSpeedRaw;
                SetRandomAngleAndCounter();
                return;

            case SpikedBeetleState.Flipped:
                _counter1 = DecrementByte(_counter1);
                if (_counter1 == 0)
                {
                    BeginFlipBack();
                    return;
                }
                if (_counter1 < Behavior.ShakeThreshold)
                {
                    int offsetIndex = (_counter1 & 0x06) >> 1;
                    Position += Vector2.Right *
                        Behavior.ShakeXOffsets[offsetIndex].Value;
                }
                AdvanceAnimation();
                return;

            case SpikedBeetleState.FlippingBack:
                _movement.MoveUsingAdjacentWalls(
                    _angle,
                    _speed,
                    allowHoles: false,
                    topDown: false);
                AdvanceAnimation();
                if (!OracleObjectMath.UpdateSpeedZ(
                    ref _zFixed,
                    ref _speedZ,
                    Behavior.Gravity))
                {
                    QueueRedraw();
                    return;
                }

                _state = SpikedBeetleState.Wandering;
                if (IsCenteredWithLink(
                    linkPosition, Behavior.LandingApproachAxisRadius))
                {
                    BeginCharge(linkPosition);
                }
                else
                {
                    _speed = Behavior.WanderSpeedRaw;
                }
                QueueRedraw();
                return;
        }
    }

    internal bool TryApplyFlipHit(
        Rect2 hitbox,
        Vector2 sourcePosition,
        EnemyKnockbackStrength strength)
    {
        if (!CollisionEnabled || InvincibilityCounter != 0 ||
            _pendingFlipHit || !RoomEntityManager.ObjectCollisionXYOverlaps(CollisionBounds, hitbox))
        {
            return false;
        }

        ApplyCollisionBump(sourcePosition,strength);
        _pendingFlipHit = true;
        return true;
    }

    internal override bool TakeSwordHit(Vector2 sourcePosition, int damage)
    {
        _lastSwordHitWasFlipped = _flippedCollision;
        if (_flippedCollision)
            return base.TakeSwordHit(sourcePosition, damage);
        return AcceptArmoredSwordHit(
            Behavior.ArmoredInvincibilityFrames);
    }

    internal override bool TakeBurnHit(int damage) =>
        _flippedCollision && base.TakeBurnHit(damage);

    internal void ApplyAcceptedSwordResponse(
        Vector2 sourcePosition,
        EnemyKnockbackStrength strength)
    {
        if (!_lastSwordHitWasFlipped)
            return;

        ApplySwordKnockback(sourcePosition, strength);
        if (_zFixed >= 0)
            _flippedRebound = false;
    }

    private void BeginFlip()
    {
        _flippedRebound = true;
        _flippedCollision = true;
        _state = SpikedBeetleState.Flipped;
        _counter1 = Behavior.FlippedWaitFrames;
        _zFixed = 0;
        _speedZ = Behavior.InitialSpeedZ;
        _angle = KnockbackAngle ^ ObjectAngle.HalfTurn;
        SetAnimation(1);
        _soundRequested(SoundId.SndBombLand);
        QueueRedraw();
    }

    private void UpdateFlippedRebound()
    {
        bool landed = OracleObjectMath.UpdateSpeedZ(
            ref _zFixed,
            ref _speedZ,
            Behavior.Gravity);
        bool stopped = false;
        if (landed)
        {
            int reboundSpeed = (-_speedZ) >> 1;
            if (reboundSpeed > -0x80)
            {
                stopped = true;
            }
            else
            {
                _speedZ = reboundSpeed;
            }
        }

        KnockbackCounter = stopped ? 0 : 1;
        _movement.MoveUsingAdjacentWalls(
            KnockbackAngle,
            Behavior.FlippedRecoilSpeedRaw,
            allowHoles: true,
            topDown: false);
        QueueRedraw();
    }

    private void BeginFlipBack()
    {
        _state = SpikedBeetleState.FlippingBack;
        _speed = Behavior.FlipBackSpeedRaw;
        _flippedCollision = false;
        _flippedRebound = false;
        Position += Vector2.Right;
        _zFixed = 0;
        _speedZ = Behavior.InitialSpeedZ;
        SetAnimation(0);
        QueueRedraw();
    }

    private void SetRandomAngleAndCounter()
    {
        OracleRandomResult result = _random.Next();
        _angle = result.High & 0x18;
        _counter1 = 0x30 + (result.Low & 0x30);
    }

    private void BeginCharge(Vector2 linkPosition)
    {
        _angle = (OracleObjectMovement.Shared.RelativeAngle(
            OracleObjectMath.ToPixelPosition(Position),
            OracleObjectMath.ToPixelPosition(linkPosition)) + 4) & ObjectAngle.CardinalMask;
        _state = SpikedBeetleState.Charging;
        _counter2 = Behavior.ChargeCounter;
        _speed = Behavior.ChargeInitialSpeedRaw;
    }

    private bool IsCenteredWithLink(Vector2 linkPosition, int radius)
    {
        Vector2 beetle = OracleObjectMath.ToPixelPosition(Position);
        Vector2 link = OracleObjectMath.ToPixelPosition(linkPosition);
        return Mathf.Abs(link.X - beetle.X) <= radius ||
            Mathf.Abs(link.Y - beetle.Y) <= radius;
    }

    private static int DecrementByte(int value) => (value - 1) & 0xff;
}

internal enum SpikedBeetleState
{
    Uninitialized = 0,
    Wandering = 8,
    Charging = 9,
    Resting = 10,
    Flipped = 11,
    FlippingBack = 12
}

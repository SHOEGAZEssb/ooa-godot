
namespace Oracles;

internal partial class RopeCharacter : EnemyCharacter, ITerrainShadowSource
{
    internal override bool InitializationPending => !_initialized;

    int? ITerrainShadowSource.TerrainShadowZHigh => ZFixed >> 8;
    private RopeBehaviorProfile? _behaviorSourceCache;
    private RopeBehaviorProfile _behavior => _behaviorSourceCache ??= RopeDatabase.For(AssetRoot).Behavior;
    private OracleRandom _random = null!;
    private EnemyTerrainMovement _movement = null!;
    private ScentSeedAttraction? _scentAttractionCache;
    private ScentSeedAttraction _scentAttraction => _scentAttractionCache ??= new();
    private RopeState _state;
    private int _counter;
    private int _cooldown;
    private int _angle;
    private int _speed;
    private bool _initialized;
    private bool _spawnInitialized;
    private bool _spawnCollision;
    private int _zFixed;
    private int _speedZ;
    private int _direction = 0xff;
    private Action<int> _playSound = static _ => { };
    private Func<int> _cameraY = static () => 0;
    private bool _scentEnabled;

    internal ImportedEnemyDefinition Record { get; private set; }
    internal RopeState State => _state;
    // Source state 8 is the variant's second initialization visit.
    // The host shares movement states across the native subid jump tables.
    internal int NativeState => !_initialized ? 0 : _state switch
    {
        RopeState.FallSetup or RopeState.SpawnSetup => 8,
        RopeState.WaitingToFall or RopeState.SpawnCharge or RopeState.SpawnBounce => 9,
        RopeState.Falling => 10,
        RopeState.Wandering when Record.SubId == 0 && !_spawnCollision => 8,
        RopeState.Wandering => Record.SubId == 0 ? 9 : Record.SubId == 1 ? 11 : 10,
        RopeState.Charging => Record.SubId == 0 ? 10 : Record.SubId == 1 ? 12 : 11,
        _ => (int)_state
    };
    internal int NativeDirection => _initialized ? _direction : 0;

    internal int Counter { get => _counter; set => _counter = checked((byte)value); }
    internal int Cooldown => _cooldown;
    internal int Angle => _angle;
    internal int SpeedRaw => _speed;
    internal int ScentAttractionCounter => _scentAttraction.Counter;
    internal bool NativeScentCounterApplicable => _initialized && _scentEnabled;
    internal bool NativeVerticalSpeedApplicable => _initialized && (_state is RopeState.Falling or RopeState.SpawnBounce || _stunCounter != 0);
    internal int ZFixed { get => _zFixed; set => _zFixed = value; }
    internal int SpeedZ => _speedZ;
    private int _stunCounter;
    private bool _burnCollisionDisabled;
    internal int StunCounter => _stunCounter;
    // rope_subid00/@state8 and the other native spawn handlers
    // set the physical collision bit only on their admitted visit.
    // The existing _spawnCollision owner is independent of visibility.
    internal override bool NativeCollisionEnabled => base.NativeCollisionEnabled &&
        _spawnCollision && !_burnCollisionDisabled;
    protected override Vector2 AnimationDrawOffset =>
        base.AnimationDrawOffset + new Vector2(0, _zFixed >> 8);

    internal void Initialize(
        ImportedEnemyDefinition record,
        OracleRoomData room,
        Vector2 position,
        OracleRandom random,
        Action<int>? playSound = null,
        Func<int>? cameraY = null)
    {
        AssetRoot = record.AssetRoot;
        Record = record;
        InitializeEnemy(
            position,
            EnemyCharacterConfiguration.FromImported(record), deferNativeInitialization: true,
            animationNativeCursors: EnemyDefinitionDatabase.For(record.AssetRoot).AnimationCursors(record.Id, record.SubId));
        _random = random;
        _playSound = playSound ?? (static _ => { });
        _cameraY = cameraY ?? (static () => 0);
        _movement = new EnemyTerrainMovement(this, room);
        ConfigureSwordKnockback(
            room,
            EnemyKnockbackMotion.Terrain,
            checksHazards: true);
        ConfigureHazards(room, zPosition: () => _zFixed);
        _state = RopeState.Wandering;
        _scentEnabled = record.SubId != 1;
        Visible = false;
        if (record.SubId == 1)
        {
            _state = RopeState.FallSetup;
        }
        if (record.SubId is 2 or 3)
        {
            _state = RopeState.SpawnSetup;
        }
    }

    internal ScreenTransitionPresentation PrepareForScreenTransition()
    {
        if (!_initialized)
        {
            // common enemy initialization precedes rope state0. Subid $01
            // stays invisible; its fall-delay RNG belongs to the next state.
            _initialized = true;
            _scentAttraction.Initialize(ConsumeNativeStandardInit(_random).Value);
            _speed = _behavior.WanderSpeedRaw;
            Visible = Record.SubId != 1;
        }
        return Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    internal void UpdateFrame(
        Vector2 linkPosition,
        Vector2? scentSeedTarget = null,
        int linkDirection = 0, int frameCounter = 0)
    {
        if (ConsumeNativeHitStatus())
        {
            // Rope checks hazards on JUST_HIT before returning without
            // movement or decrementing knockback. Use the common hit latch.
            AdvanceInvincibilityCounter();
            if (_spawnCollision) CheckHazards();
            return;
        }
        if (IsDead)
            return;
        bool stunned = !NativeHitPending && !HasActiveKnockback && Health > 0 && _stunCounter != 0;
        if (stunned)
            Position = EnemyStunMotion.Update(Position, (int)_state, frameCounter, ref _stunCounter, ref _zFixed, ref _speedZ);
        if (BeginFrame() || stunned)
        {
            if (stunned) QueueRedraw();
            return;
        }
        // The burning part restores lethal health only on its terminal visit.
        // Enemy death and its drop/count handoff occur on the following pass.
        if (_burnCollisionDisabled && Health == 0)
        {
            KillFromParent();
            BeginFrame(advanceInvincibility: false);
            return;
        }
        if (_spawnCollision && CheckHazards())
            return;
        if (!_initialized)
        {
            PrepareForScreenTransition();
            return;
        }
        if (_scentEnabled && scentSeedTarget is { } scentPosition)
        {
            _spawnInitialized = true;
            _state = RopeState.FollowingScentSeed;
            _speed = _behavior.ChargeSpeedRaw;
            _angle = _scentAttraction.UpdateAngle(
                Position, scentPosition, _angle, cardinal: true);
            SetAnimationFromAngle();
            _movement.MoveAtAngle(_angle, _speed, allowHoles: true);
            AdvanceAnimation(3);
            return;
        }
        if (_state == RopeState.FallSetup)
        {
            _counter = (_random.Next().Value & _behavior.FallDelayMask) + 1;
            _state = RopeState.WaitingToFall;
            return;
        }
        if (_state == RopeState.WaitingToFall)
        {
            if (--_counter != 0)
                return;
            _spawnCollision = true;
            _speedZ = _behavior.InitialFallSpeedZ;
            _zFixed = ZAboveScreen(_cameraY(), _behavior.FallScreenOffset, _zFixed);
            _state = RopeState.Falling;
            ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex;
            Visible = true;
            _playSound(SoundId.SndFallInHole);
            QueueRedraw();
            return;
        }
        if (_state == RopeState.Falling)
        {
            if (OracleObjectMath.UpdateSpeedZ(ref _zFixed, ref _speedZ, _behavior.FallGravity))
            {
                _speedZ = 0;
                _scentEnabled = true;
                ZIndex = ObjectDrawPriority.BehindLinkZIndex;
                _playSound(SoundId.SndBombLand);
                ChangeDirection();
                AdvanceAnimation();
            }
            QueueRedraw();
            return;
        }
        if (_state == RopeState.FollowingScentSeed)
        {
            _state = RopeState.Wandering;
            _speed = _behavior.WanderSpeedRaw;
            return;
        }
        if (Record.SubId is 2 or 3 && !_spawnInitialized)
        {
            _spawnInitialized = true;
            if (Record.SubId == 2)
            {
                _counter = 8;
                _speed = _behavior.ChargeSpeedRaw;
                _angle = (OracleObjectMovement.Shared.RelativeAngle(
                    OracleObjectMath.ToPixelPosition(Position),
                    OracleObjectMath.ToPixelPosition(linkPosition)) + 4) & ObjectAngle.CardinalMask;
                _state = RopeState.SpawnCharge;
            }
            else
            {
                // rope_subid03 stores $fefe (not -$102).
                _speedZ = -0x102;
                _speed = 0x1e;
                _angle = linkDirection * 8;
                _state = RopeState.SpawnBounce;
            }
            SetAnimationFromAngle();
            return;
        }
        if (_state == RopeState.SpawnCharge)
        {
            if (--_counter == 0)
            {
                _spawnCollision = true;
                _state = RopeState.Charging;
            }
            _movement.MoveAtAngle(_angle, _speed, allowHoles: false);
            AdvanceAnimation();
            return;
        }
        if (_state == RopeState.SpawnBounce)
        {
            if (OracleObjectMath.UpdateSpeedZ(ref _zFixed, ref _speedZ, 0x0e))
            {
                int bouncedSpeed = -_speedZ >> 1;
                if (bouncedSpeed > -0x80 || bouncedSpeed == 0)
                {
                    _speed = _behavior.CooldownSpeedRaw;
                    ChangeDirection();
                    return;
                }
                _speedZ = bouncedSpeed;
                _playSound(SoundId.SndBombLand);
            }
            if ((_speedZ >> 8) == 0)
                _spawnCollision = true;
            _movement.MoveAtAngle(_angle, _speed, allowHoles: false);
            QueueRedraw();
            return;
        }
        if (Record.SubId == 0)
            _spawnCollision = true;
        if (_state == RopeState.Wandering && _cooldown == 0 &&
            IsCenteredWithLink(linkPosition))
        {
            _angle = (OracleObjectMovement.Shared.RelativeAngle(
                OracleObjectMath.ToPixelPosition(Position),
                OracleObjectMath.ToPixelPosition(linkPosition)) + 4) & ObjectAngle.CardinalMask;
            _speed = _behavior.ChargeSpeedRaw;
            _state = RopeState.Charging;
            SetAnimationFromAngle();
            return;
        }

        if (_cooldown > 0)
            _cooldown--;
        if (_state == RopeState.Wandering)
            _counter = (_counter - 1) & 0xff;
        bool moved = !(_state == RopeState.Wandering && _counter == 0) &&
            _movement.MoveAtAngle(_angle, _speed, allowHoles: false);
        if (!moved || _state == RopeState.Wandering && _counter == 0)
        {
            if (_state == RopeState.Charging)
            {
                _cooldown = _behavior.CooldownFrames;
                _speed = _behavior.CooldownSpeedRaw;
            }
            ChangeDirection();
            return;
        }
        AdvanceAnimation(_state == RopeState.Charging ? 3 : 1);
    }

    private void ChangeDirection()
    {
        OracleRandomResult result = _random.Next();
        _angle = result.High & 0x18;
        _counter = _behavior.WanderCounterBase +
            (result.Low & _behavior.WanderCounterMask);
        _state = RopeState.Wandering;
        SetAnimationFromAngle();
    }

    internal void BeginSeedStatus(bool ember, int damage)
    {
        _stunCounter = ApplySeedDamageStatus(ember, damage);
        if (ember && Health == 0) _burnCollisionDisabled = true;
    }

    internal override void ApplyBoomerangStun(int updates) => _stunCounter = updates;

    internal void EnterGaleState()
    {
        _state = RopeState.Gale;
        _stunCounter = 0;
    }

    internal bool TakeSwitchHookHit(Vector2 linkPosition, int damage)
    {
        if (!TakeDeferredSwordHit(linkPosition, damage)) return false;
        ApplySwordKnockback(linkPosition, EnemyKnockbackStrength.Low);
        return true;
    }

    private bool IsCenteredWithLink(Vector2 linkPosition)
    {
        Vector2 rope = OracleObjectMath.ToPixelPosition(Position);
        Vector2 link = OracleObjectMath.ToPixelPosition(linkPosition);
        // objectCheckCenteredWithLink uses a 2*b+1 unsigned range, so b=$0a
        // accepts the inclusive high-byte interval [-10, 10] on either axis.
        return Mathf.Abs(link.X - rope.X) <= _behavior.ApproachAxisRadius ||
            Mathf.Abs(link.Y - rope.Y) <= _behavior.ApproachAxisRadius;
    }

    private void SetAnimationFromAngle()
    {
        if ((_angle & 0x0f) == 0)
            return;
        int direction = ((_angle >> 4) & 1) ^ 1;
        if (_direction == direction)
            return;
        _direction = direction;
        // rope_updateAnimationFromAngle compares Enemy.direction (initially
        // $ff), not the graphics decoder's already loaded animation index.
        RestartAnimation(direction);
    }
}

internal enum RopeState
{
    FallSetup = 13,
    WaitingToFall = 14,
    Falling = 15,
    FollowingScentSeed = 4,
    Gale = 5,
    SpawnSetup = 8,
    SpawnCharge = 11,
    SpawnBounce = 12,
    Wandering = 9,
    Charging = 10
}

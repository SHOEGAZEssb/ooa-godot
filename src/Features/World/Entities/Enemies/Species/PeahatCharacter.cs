
namespace Oracles;

internal partial class PeahatCharacter : EnemyCharacter, ITerrainShadowSource
{
    internal override bool InitializationPending => _state == PeahatState.Uninitialized;

    int? ITerrainShadowSource.TerrainShadowZHigh => ZHigh;
    private PeahatBehaviorProfile? _behaviorSourceCache;
    private PeahatBehaviorProfile _behavior => _behaviorSourceCache ??= CommonEnemyMotion.Shared.Peahat;
    private OracleRandom _random = null!;
    private OracleRoomData _room = null!;
    private PeahatState _state;
    private int _counter;
    private int _angle;
    private int _zHigh;
    private int _speedRaw;
    private bool _hookHitPending;

    // peahat_updateEnemyCollisionMode runs before this update's Z movement.
    private int _flyingMode;
    internal int CollisionMode { get; private set; }

    internal ImportedEnemyDefinition Record { get; private set; }
    internal PeahatState State => _state;
    internal int Counter => _counter;
    internal int Angle => _angle;
    internal int NativeSpeed => _speedRaw;
    internal int ZHigh => _zHigh;
    protected override Vector2 AnimationDrawOffset =>
        new(-16, -16 + _zHigh);

    internal void Initialize(
        ImportedEnemyDefinition record,
        OracleRoomData room,
        Vector2 position,
        OracleRandom random)
    {
        AssetRoot = record.AssetRoot;
        CollisionMode = _flyingMode = ObjectCollisionDatabase.For(AssetRoot).EnemyMode(record.Id);
        Record = record;
        _room = room;
        _random = random;
        _state = PeahatState.Uninitialized;
        InitializeEnemy(
            position,
            EnemyCharacterConfiguration.FromImported(record), deferNativeInitialization: true);
        Visible = false;
    }

    internal void UpdateFrame(int frameCounter = 0)
    {
        if (_hookHitPending)
        {
            _hookHitPending = false;
            if (CollisionMode != _flyingMode)
            {
                AdvanceInvincibilityCounter();
                return;
            }
        }
        if (IsDead || BeginFrame())
            return;
        if (_state == PeahatState.Uninitialized)
        {
            ConsumeNativeStandardInit(_random);
            // rst_jumpTable leaves the target's low byte in A when
            // peahat_state_uninitialized calls ecom_setSpeedAndState8AndVisible.
            _speedRaw = OracleAssetCache.ReadBytes(AssetRoot + "metadata/peahat_entry_speed.bin").Single();
        }
        CollisionMode = _zHigh == 0 ? EnemyCollisionMode.PeahatVulnerable : _flyingMode;

        switch (_state)
        {
            case PeahatState.Uninitialized:
                _state = PeahatState.Stationary;
                _counter = 1;
                ZIndex = ObjectDrawPriority.BehindLinkZIndex;
                Visible = true;
                return;

            case PeahatState.Stationary:
                _counter = (_counter - 1) & 0xff;
                if (_counter != 0)
                    return;
                _state = PeahatState.Accelerating;
                ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex; // peahat_state8: visiblec1.
                _counter = _behavior.AccelerationFrames;
                _speedRaw = _behavior.InitialSpeedRaw;
                AdvanceAnimation();
                return;

            case PeahatState.Accelerating:
                _counter = (_counter - 1) & 0xff;
                if (_counter == 0)
                {
                    _state = PeahatState.Flying;
                    int index = _random.Next().Value & 7;
                    _counter = _behavior.FlightCounters[index];
                    _angle = _random.Next().Value & 0x1f;
                    AdvanceAnimation();
                    return;
                }
                UpdateAccelerationPosition(frameCounter);
                return;

            case PeahatState.Flying:
                _counter = (_counter - 1) & 0xff;
                if (_counter == 0)
                {
                    _state = PeahatState.Slowing;
                    _counter = 0;
                    AdvanceAnimation();
                    return;
                }
                if ((_counter & 0x1f) == 0)
                    _angle = _random.Next().Value & 0x1f;
                MoveBouncing();
                AdvanceAnimation();
                return;

            case PeahatState.Slowing:
                _counter = (_counter + 1) & 0xff;
                if (_counter == _behavior.SlowdownFrames)
                {
                    _state = PeahatState.Stationary;
                    ZIndex = ObjectDrawPriority.BehindLinkZIndex; // peahat_stateB: visiblec2.
                    // peahat_stateB tests the whole raw collision byte,
                    // including hazards and clear quarters of partial tiles.
                    _counter = _room.GetTerrainInfo(Position).Collision != 0 ? 1 : 0x80;
                    AdvanceAnimation();
                    return;
                }
                UpdateAccelerationPosition(frameCounter);
                return;
        }
    }

    internal override bool TakeSwordHit(Vector2 sourcePosition, int damage)
    {
        if (CollisionMode != EnemyCollisionMode.PeahatVulnerable)
            return false;
        return TakeSwitchHookHit(sourcePosition, damage);
    }

    internal override bool TakeBurnHit(int damage) =>
        _zHigh == 0 && base.TakeBurnHit(damage);

    internal bool TakeSwitchHookHit(Vector2 linkPosition, int damage)
    {
        if (CollisionMode == EnemyCollisionMode.PeahatVulnerable && !TakeDeferredNoKnockbackHit(linkPosition, damage)) return false;
        _hookHitPending = true;
        return true;
    }

    private void UpdateAccelerationPosition(int frameCounter)
    {
        int value = (_counter - 1) & 0xff;
        if (value < 0x41)
        {
            int index = (value & 0x78) >> 3;
            // peahat_updatePosition subtracts six from the speed-table index.
            // Indices 6-8 clamp to ground height; 5-0 become Z -1 through -6.
            _zHigh = index < 6 ? index - 6 : 0;
            _speedRaw = _behavior.Speeds[index].Value;
            MoveBouncing();
        }
        int mask = _behavior.AnimationFrequencies[_counter >> 4].Value;
        if (mask == 0xff)
        {
            AdvanceAnimation();
            mask = 0;
        }
        if ((frameCounter & mask) == 0) AdvanceAnimation();
    }

    private void MoveBouncing()
    {
        // the source uses objectApplySpeed followed by
        // ecom_bounceOffScreenBoundary. Peahats ignore metatile collision even
        // while their takeoff/landing sprite is at ground height.
        OracleObjectVelocity velocity = MovementVelocity(_speedRaw, _angle);
        Position = OracleObjectPosition.FromPixels(Position).Add(velocity.YFixed, velocity.XFixed).PrecisePosition;
        _angle = EnemyAdjacentWallResolver.Shared.BounceAngle(
            Position,
            _angle,
            point => _room.GetTerrainInfo(new(point.X & 255, point.Y & 255)).Collision == 0xff);
        QueueRedraw();
    }
}

internal enum PeahatState
{
    Uninitialized,
    Stationary = 8,
    Accelerating,
    Flying,
    Slowing
}

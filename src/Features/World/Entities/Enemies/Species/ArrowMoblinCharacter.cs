
namespace Oracles;

/// <summary>
/// Archers $0c/$20/$22 alternate SPEED_80 routes with eight idle updates. Every other turn facing Link
/// fires PART_ENEMY_ARROW $1a.
/// </summary>
internal partial class ArrowMoblinCharacter : EnemyCharacter, ISwitchHookEnemy, ITerrainShadowSource
{
    internal override bool InitializationPending => _state == ArrowMoblinState.Uninitialized;

    int? ITerrainShadowSource.TerrainShadowZHigh => ZFixed >> 8;
    private ArrowMoblinBehaviorProfile? _behaviorSourceCache;
    private ArrowMoblinBehaviorProfile _behavior => _behaviorSourceCache ??= ArrowMoblinBehaviorProfile.For(AssetRoot);
    private OracleRandom _random = null!;
    private EnemyTerrainMovement _movement = null!;
    private ScentSeedAttraction? _scentAttractionCache;
    private ScentSeedAttraction _scentAttraction => _scentAttractionCache ??= new();
    private ArrowMoblinState _state;
    private int _counter;
    private int _angle;
    private int _moveCycles;
    private int _zFixed;
    private int _speedZ;
    private int _stunCounter;
    private bool _burnCollisionDisabled;
    internal int StunCounter => _stunCounter;
    internal int SpeedZ => _speedZ;
    internal override void ApplyBoomerangStun(int updates) => _stunCounter = updates;
    internal int ZFixed { get => _zFixed; set => _zFixed = value; }
    internal int SwitchHookSubstate { get; private set; }
    internal override bool NativeCollisionEnabled => !_burnCollisionDisabled && base.NativeCollisionEnabled && _state != ArrowMoblinState.SwitchHook;
    protected override Vector2 AnimationDrawOffset => base.AnimationDrawOffset + Vector2.Down * (_zFixed >> 8);

    internal void BeginSeedStatus(bool ember, int damage)
    {
        if (ember) _burnCollisionDisabled = true;
        _stunCounter = ApplySeedDamageStatus(ember, ember ? Health : damage);
    }

    internal void ClearSeedStun() => _stunCounter = 0;

    internal void ReleaseBurn()
    {
        InvincibilityCounter = 0;
        _stunCounter = 1;
    }

    internal ImportedEnemyDefinition Record { get; private set; }
    internal ArrowMoblinState State => _state;
    internal int Counter { get => _counter; set => _counter = checked((byte)value); }
    internal int Angle => _angle;
    internal int NativeSpeed => InitializationPending ? 0 : _behavior.SpeedRaw;
    internal int MoveCycles => _moveCycles;
    internal int ScentAttractionCounter => _scentAttraction.Counter;
    protected virtual bool FollowsScentSeeds => true;
    protected virtual bool SupportsRecord(ImportedEnemyDefinition record) =>
        (record.Id is EnemyId.ArrowMoblin or EnemyId.MaskedMoblin or EnemyId.ArrowShroudedStalfos &&
         record.SubId is 0 or 1) || (record.Id == EnemyId.ArrowMoblin && record.SubId == 2);
    protected virtual int ChooseRouteAngle(OracleRandom random, Vector2 target) =>
        random.NextCardinalAngle();

    internal void Initialize(
        ImportedEnemyDefinition record,
        OracleRoomData room,
        Vector2 position,
        OracleRandom random)
    {
        AssetRoot = record.AssetRoot;
        if (!SupportsRecord(record))
        {
            throw new ArgumentOutOfRangeException(
                nameof(record),
                $"{GetType().Name} cannot initialize " +
                $"${record.Id:x2}:${record.SubId:x2}.");
        }

        Record = record;
        _random = random;
        _movement = new EnemyTerrainMovement(this, room);
        _state = ArrowMoblinState.Uninitialized;
        _counter = 0;
        _angle = ObjectAngle.Up;
        _moveCycles = 0;

        InitializeEnemy(
            position,
            EnemyCharacterConfiguration.FromImported(record), deferNativeInitialization: true,
            animationNativeCursors: record.Id == EnemyId.ArrowDarknut ? null :
                EnemyDefinitionDatabase.For(record.AssetRoot).AnimationCursors(record.Id, record.SubId));
        Visible = false;
        ConfigureSwordKnockback(
            room,
            EnemyKnockbackMotion.Terrain,
            checksHazards: true,
            nativeSpeed: () => _behavior.SpeedRaw);
        ConfigureHazards(room, zPosition: () => _zFixed);
    }

    /// <returns>The cardinal angle of an arrow to create, or -1.</returns>
    internal int UpdateFrame(
        Vector2 linkPosition,
        Vector2? scentSeedTarget = null, int frameCounter = 0, bool previouslyDefeated = false)
    {
        if (IsDead)
            return -1;
        // enemyStandardUpdate applies stun motion before ecom_checkHazards.
        bool stunned = (int)_state != 0 && !NativeHitPending && !HasActiveKnockback && Health > 0 && _stunCounter != 0;
        if (stunned)
            Position = EnemyStunMotion.Update(Position, (int)_state, frameCounter,
                ref _stunCounter, ref _zFixed, ref _speedZ);
        if (BeginFrame())
            return -1;
        if (_burnCollisionDisabled && Health == 0)
        {
            // effect34 kills after the flame PART restores its saved health.
            KillFromParent();
            BeginFrame(advanceInvincibility: false);
            return -1;
        }
        if (CheckHazards())
            return -1;

        if (stunned)
        {
            QueueRedraw();
            return -1;
        }

        if (FollowsScentSeeds && (_state == ArrowMoblinState.FollowingScentSeed || (int)_state >= 8) &&
            scentSeedTarget is { } scentPosition)
        {
            _state = ArrowMoblinState.FollowingScentSeed;
            _angle = _scentAttraction.UpdateAngle(
                Position, scentPosition, _angle, cardinal: true);
            SetAnimation(_angle >> 3);
            // moblin_state_scentSeed uses the ordinary side-view probe;
            // only the wandering state uses the no-holes variant.
            _movement.MoveAtAngle(
                _angle, _behavior.SpeedRaw, allowHoles: true);
            AdvanceAnimation();
            return -1;
        }
        if (_state == ArrowMoblinState.FollowingScentSeed)
        {
            // moblin_state_scentSeed jumps to the shared state-$08 counter
            // initializer, preserving its final scent-facing angle.
            BeginMoving();
            return -1;
        }

        switch (_state)
        {
            case ArrowMoblinState.SwitchHook:
                if (SwitchHookSubstate == 0) SwitchHookSubstate = 1;
                else if (SwitchHookSubstate == 3 &&
                    OracleObjectMath.UpdateSpeedZ(ref _zFixed, ref _speedZ, 0x20))
                    _state = ArrowMoblinState.Moving;
                QueueRedraw();
                return -1;
            case ArrowMoblinState.Uninitialized:
                // bank0.s:enemyStandardUpdate initializes Enemy.var3d before
                // dispatching state 0, including enemies that ignore scent.
                _scentAttraction.Initialize(ConsumeNativeStandardInit(_random).Value);
                if (previouslyDefeated)
                {
                    Finish();
                    return -1;
                }
                // arrowDarknut_state_uninitialized selects the angle before
                // arrowDarknut_setState8WithRandomAngleAndCounter consumes
                // the second RNG value for the movement duration.
                _angle = _random.NextCardinalAngle();
                BeginMoving();
                Visible = true;
                return -1;

            case ArrowMoblinState.Moving:
                _counter--;
                bool moved = _counter != 0 &&
                    _movement.MoveAtAngle(
                        _angle, _behavior.SpeedRaw, allowHoles: false);
                if (_counter == 0 || !moved)
                {
                    _state = ArrowMoblinState.Turning;
                    _counter = _behavior.TurnWait;
                }
                AdvanceAnimation();
                return -1;

            case ArrowMoblinState.Turning:
                _counter--;
                if (_counter != 0)
                    return -1;

                // moblin_state_9 consumes the direction RNG first, then the
                // movement-duration RNG. var30 starts at zero, so the first
                // completed route is an eligible firing cycle.
                _angle = ChooseRouteAngle(_random, linkPosition);
                BeginMoving();
                _moveCycles = (_moveCycles + 1) & 0xff;
                int towardLink =
                    (OracleObjectMovement.Shared.RelativeAngle(
                        Position, linkPosition) + 4) &
                    ObjectAngle.CardinalMask;
                return (_moveCycles & 1) != 0 && _angle == towardLink
                    ? _angle
                    : -1;

            default:
                throw new InvalidOperationException(
                    $"Unknown Arrow Moblin state {_state}.");
        }
    }

    private void BeginMoving()
    {
        _counter = _behavior.MoveCounterBase +
            (_random.Next().Value & _behavior.MoveCounterMask);
        _state = ArrowMoblinState.Moving;
        // ecom_updateAnimationFromAngle preserves the clock for the same direction.
        SetAnimation((_angle & ObjectAngle.CardinalMask) >> 3);
    }

    public bool SwitchHookHeld => GodotObject.IsInstanceValid(this) && !IsDead && !DiedInHazard &&
        _state == ArrowMoblinState.SwitchHook && SwitchHookSubstate < 3;
    public Vector2 SwitchHookPosition => Position;
    public void BeginSwitchHook(Vector2 linkPosition)
    {
        KnockbackCounter = 0;
        KnockbackAngle = OracleObjectMovement.Shared.RelativeAngle(Position.Floor(), linkPosition.Floor()) ^ ObjectAngle.HalfTurn;
        _state = ArrowMoblinState.SwitchHook;
        SwitchHookSubstate = 0;
    }
    public void CopySwitchHookPosition(Vector2 position, int zHigh)
    {
        Position = position.Floor() + Position - Position.Floor();
        _zFixed = (zHigh << 8) | (_zFixed & 0xff);
        QueueRedraw();
    }
    public void SwapSwitchHook() => SwitchHookSubstate = 2;
    public void ReleaseSwitchHook()
    {
        if (SwitchHookHeld) SwitchHookSubstate = 3;
    }
}

internal enum ArrowMoblinState
{
    Uninitialized = 0,
    SwitchHook = 3,
    FollowingScentSeed = 4,
    Moving = 8,
    Turning = 9
}

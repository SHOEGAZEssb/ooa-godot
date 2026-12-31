
namespace Oracles;

internal partial class SwordEnemyCharacter : EnemyCharacter, ISwitchHookEnemy, ITerrainShadowSource
{
    internal override bool InitializationPending => _state == SwordEnemyState.Uninitialized;

    int? ITerrainShadowSource.TerrainShadowZHigh => ZFixed >> 8;
    private EnemyWeaponTables? _tables;
    private EnemyWeaponTables Tables => _tables ??= EnemyWeaponTables.For(AssetRoot);
    private SwordEnemyBehaviorProfile _behavior => Tables.SwordEnemy;
    private OracleRandom _random = null!;
    private OracleRoomData _room = null!;
    private EnemyTerrainMovement _movement = null!;
    private ScentSeedAttraction? _scentAttractionCache;
    private ScentSeedAttraction _scentAttraction => _scentAttractionCache ??= new();
    private SwordEnemyState _state;
    private int _counter1;
    private int _counter2;
    private int _angle;
    private int _speedRaw;
    private int _zFixed;
    private int _speedZ;
    private int _stunCounter;
    private bool _emberCollisionDisabled;
    internal int ZFixed { get => _zFixed; set => _zFixed = value; }
    internal int StunCounter => _stunCounter;
    internal override void ApplyBoomerangStun(int updates) => _stunCounter = updates;
    internal bool BurnKilled { get; private set; }
    internal bool IsDarknut => Record.Id == EnemyId.SwordDarknut;
    internal int CollisionMode => SwordBlocking ? (IsDarknut ? Tables.BlockedDarknutMode : Tables.BlockedStalfosMode)
        : IsDarknut ? Tables.DarknutMode :
            OracleAssetPack.GameFor(AssetRoot) == OracleGame.Seasons && Record.Id == EnemyId.SwordShroudedStalfos
                ? EnemyCollisionMode.SeasonsBurnableUndead : EnemyCollisionMode.BurnableEnemy;
    private int ChaseSpeed => IsDarknut ? Tables.SwordDarknutChase[0].Value : _behavior.ChaseSpeedRaw;
    private int TurnIntervalMask => IsDarknut ? Tables.SwordDarknutChase[1].Value : _behavior.TurnIntervalMask;
    internal int SwitchHookSubstate { get; private set; }
    // Native Ember death and Switch Hook contacts clear collisionType bit 7.
    internal override bool NativeCollisionEnabled => base.NativeCollisionEnabled &&
        !_emberCollisionDisabled && _state != SwordEnemyState.SwitchHook;
    protected override Vector2 AnimationDrawOffset => base.AnimationDrawOffset + Vector2.Down * (_zFixed >> 8);

    internal ImportedEnemyDefinition Record { get; private set; }
    internal SwordEnemyState State => _state;
    internal int Counter2 => _counter2;
    internal int Counter1 => _counter1;
    internal int Angle => _angle;
    internal int NativeSpeed => _speedRaw;
    internal int ScentAttractionCounter => _scentAttraction.Counter;
    internal bool SwordBlocking { get; private set; }
    internal Vector2 EnemySwordPosition
    {
        get
        {
            int direction = ((_angle + 4) & ObjectAngle.CardinalMask) >> 3;
            int frame = AnimationParameter & 1;
            var offsets = Tables.EnemySwordOffsets;
            int index = direction * 4 + frame * 2;
            Vector2 position = OracleObjectMath.ToPixelPosition(Position);
            return new Vector2(((int)position.X + offsets[index + 1].Value) & 0xff,
                ((int)position.Y + offsets[index].Value) & 0xff);
        }
    }
    internal Rect2 EnemySwordCollisionBounds
    {
        get
        {
            int direction = ((_angle + 4) & ObjectAngle.CardinalMask) >> 3;
            var radii = Tables.EnemySwordRadii;
            int index = (direction & 1) * 2;
            Vector2 radius = new(radii[index + 1].Value, radii[index].Value);
            return new Rect2(
                EnemySwordPosition - radius,
                radius * 2.0f);
        }
    }

    internal void Initialize(
        ImportedEnemyDefinition record,
        OracleRoomData room,
        Vector2 position,
        OracleRandom random)
    {
        AssetRoot = record.AssetRoot;
        Record = record;
        _random = random;
        _room = room;
        _movement = new EnemyTerrainMovement(this, room);
        _state = SwordEnemyState.Uninitialized;
        InitializeEnemy(
            position,
            EnemyCharacterConfiguration.FromImported(record),
            positionedOam: true, deferNativeInitialization: true);
        ConfigureSwordKnockback(
            room,
            EnemyKnockbackMotion.Terrain,
            checksHazards: true,
            nativeSpeed: () => _speedRaw);
        ConfigureHazards(room, zPosition: () => _zFixed);
        Visible = false;
    }

    internal void UpdateFrame(
        Vector2 linkPosition,
        Vector2? scentSeedTarget = null,
        bool swordSlotAvailable = true,
        int frameCounter = 0)
    {
        UpdateState(linkPosition, scentSeedTarget, swordSlotAvailable, frameCounter);
        // swordEnemy_updateEnemyCollisionMode runs after the handler and
        // publishes the collision mode consumed by the following item pass.
        UpdateNativeCollisionMode(linkPosition);
    }

    private void UpdateNativeCollisionMode(Vector2 linkPosition) =>
        SwordBlocking = !IsDead && _stunCounter == 0 && BlocksSwordFrom(linkPosition);

    private void UpdateState(Vector2 linkPosition, Vector2? scentSeedTarget, bool swordSlotAvailable, int frameCounter)
    {
        if (_state == SwordEnemyState.Uninitialized) InitializeNativeProperties();
        bool stunned = !IsDead && (int)_state != 0 && !NativeHitPending && !HasActiveKnockback && Health > 0 && _stunCounter != 0;
        if (stunned)
            Position = EnemyStunMotion.Update(Position, (int)_state, frameCounter,
                ref _stunCounter, ref _zFixed, ref _speedZ);
        if (IsDead || CheckHazards() || BeginFrame())
            return;
        if (Health == 0) { BurnKilled = true; Finish(); return; }
        if (stunned)
        {
            QueueRedraw();
            return;
        }
        if ((_state == SwordEnemyState.FollowingScentSeed || (int)_state >= 8) &&
            !IsDarknut && scentSeedTarget is { } scentPosition)
        {
            _state = SwordEnemyState.FollowingScentSeed;
            _speedRaw = _behavior.ChaseSpeedRaw;
            _angle = _scentAttraction.UpdateAngle(
                Position, scentPosition, _angle, cardinal: false);
            SetDirectionalAnimation();
            _movement.MoveAtAngle(_angle, _speedRaw, allowHoles: true);
            AdvanceAnimation();
            AdvanceAnimation();
            return;
        }
        if (_state == SwordEnemyState.FollowingScentSeed)
        {
            _state = SwordEnemyState.Wandering;
            _speedRaw = _behavior.WanderSpeedRaw;
            _angle = (_angle + 4) & ObjectAngle.CardinalMask;
            _counter2 = _behavior.CooldownFrames[
                Record.SubId];
            SetDirectionalAnimation();
            AdvanceAnimation();
            return;
        }
        switch (_state)
        {
            case SwordEnemyState.SwitchHook:
                if (SwitchHookSubstate == 0) SwitchHookSubstate = 1;
                else if (SwitchHookSubstate == 3)
                {
                    if (OracleObjectMath.UpdateSpeedZ(ref _zFixed, ref _speedZ, 0x20))
                        _state = SwordEnemyState.PreparingChase;
                    // swordEnemy_state_switchHook writes $10 on every release
                    // dispatch, including airborne updates before landing.
                    _counter1 = _behavior.ChasePrepareFrames;
                }
                QueueRedraw();
                return;
            case SwordEnemyState.Uninitialized:
                InitializeState(swordSlotAvailable);
                return;

            case SwordEnemyState.Wandering:
                if (_counter2 > 0)
                    _counter2--;
                if (_counter2 == 0 &&
                    WithinChaseRange(linkPosition.X, Position.X) &&
                    WithinChaseRange(linkPosition.Y, Position.Y))
                {
                    _state = SwordEnemyState.PreparingChase;
                    _counter1 = _behavior.ChasePrepareFrames;
                    _angle = OracleObjectMovement.Shared.RelativeAngle(
                        Position, linkPosition);
                    SetDirectionalAnimation();
                    return;
                }

                _counter1 = (_counter1 - 1) & 0xff;
                if (_counter1 == 0)
                {
                    ChooseWanderRoute(linkPosition);
                    return;
                }
                if (!_movement.MoveAtAngle(
                    _angle, _speedRaw, allowHoles: false))
                {
                    EnemyAdjacentWallProbe walls = EnemyAdjacentWallResolver.Shared.Probe(
                        Position, _angle, point => point.X < 0 || point.X >= _room.Width ||
                            point.Y < 0 || point.Y >= _room.Height ||
                            _room.IsSolidForEnemyMovement(point, holesAreWalls: true));
                    if (walls.Bitset != 0)
                    {
                        _angle = EnemyAdjacentWallResolver.Shared.BounceAngle(_angle, walls);
                        SetDirectionalAnimation();
                        return;
                    }
                }
                AdvanceAnimation();
                return;

            case SwordEnemyState.PreparingChase:
                if (--_counter1 != 0)
                    return;
                _state = SwordEnemyState.Chasing;
                _counter1 = _behavior.ChaseFrames;
                _speedRaw = ChaseSpeed;
                return;

            case SwordEnemyState.Chasing:
                _counter1 = (_counter1 - 1) & 0xff;
                if (_counter1 == 0)
                {
                    _state = SwordEnemyState.Wandering;
                    _speedRaw = _behavior.WanderSpeedRaw;
                    _angle = (_angle + 4) & ObjectAngle.CardinalMask;
                    _counter2 = _behavior.CooldownFrames[
                        Record.SubId];
                    SetDirectionalAnimation();
                    AdvanceAnimation();
                    return;
                }
                if ((_counter1 &
                    TurnIntervalMask) == 0)
                {
                    int target =
                        OracleObjectMovement.Shared.RelativeAngle(
                            Position, linkPosition);
                    _angle = NudgeAngle(_angle, target);
                    SetDirectionalAnimation();
                }
                _movement.MoveAtAngle(
                    _angle, _speedRaw, allowHoles: false);
                AdvanceAnimation();
                AdvanceAnimation();
                return;
        }
    }

    internal bool BlocksSwordFrom(Vector2 sourcePosition)
    {
        // swordEnemy_checkIgnoreCollision returns NZ immediately during
        // recoil; the caller selects the blocked mode on NZ, regardless of
        // Link's angle. Its comment's stated Z convention is misleading.
        if (KnockbackCounter != 0) return true;
        int sourceAngle = OracleObjectMovement.Shared.RelativeAngle(
            Position, sourcePosition);
        int bits = Tables.SwordEnemyBlockingBits[
            AnimationIndex * 4 + (sourceAngle >> 3)].Value;
        return (bits & (1 << (sourceAngle & 7))) != 0;
    }

    private void ChooseWanderRoute(Vector2 linkPosition)
    {
        OracleRandomResult result = _random.Next();
        _counter1 = _behavior.RouteCounterBase +
            (result.High & _behavior.RouteCounterMask);
        _angle = (result.Low &
            _behavior.TowardLinkMask) == 0
            ? (OracleObjectMovement.Shared.RelativeAngle(
                Position, linkPosition) + 4) & ObjectAngle.CardinalMask
            : _random.NextCardinalAngle();
        SetDirectionalAnimation();
    }

    private void SetDirectionalAnimation()
    {
        SetNativeAngleAnimation(_angle);
    }

    internal override bool TakeBurnHit(int damage) => base.TakeBurnHit(Health);

    internal void BeginPegasusHit()
    {
        // collisionEffects.s:ENEMYDMG_38 writes stun/invincibility only;
        // it does not overwrite var2a or an existing knockback counter.
        _stunCounter = 240;
        InvincibilityCounter = -16;
    }

    internal void BeginEmberHit()
    {
        // Effect $34 publishes JUST_HIT before clearing health. The common
        // BeginFrame dispatch consumes it before the later burning-part visit.
        DeferNativeHitStatus();
        _emberCollisionDisabled = true;
        _stunCounter = 90;
        InvincibilityCounter = -90;
        Health = 0;
    }

    internal void ClearSeedStun() => _stunCounter = 0;

    internal void ReleaseBurn()
    {
        InvincibilityCounter = 0;
        _stunCounter = 1; // partCode12's restoration writes this even at zero HP.
    }

    public bool SwitchHookHeld => GodotObject.IsInstanceValid(this) && !IsDead && !DiedInHazard &&
        _state == SwordEnemyState.SwitchHook && SwitchHookSubstate < 3;
    public Vector2 SwitchHookPosition => Position;
    public void BeginSwitchHook(Vector2 linkPosition)
    {
        KnockbackCounter = 0;
        KnockbackAngle = OracleObjectMovement.Shared.RelativeAngle(Position.Floor(), linkPosition.Floor()) ^ ObjectAngle.HalfTurn;
        _state = SwordEnemyState.SwitchHook;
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

    internal void ApplyBladeBump(int invincibility, int knockbackAngle, int knockback)
    {
        if (InvincibilityCounter == 0) InvincibilityCounter = invincibility;
        KnockbackAngle = knockbackAngle;
        KnockbackCounter = knockback;
        QueueRedraw();
    }

    internal ScreenTransitionPresentation PrepareForScreenTransition(bool swordSlotAvailable, Vector2? linkPosition)
    {
        if (_state == SwordEnemyState.Uninitialized)
        {
            InitializeNativeProperties();
            InitializeState(swordSlotAvailable);
            // updateEnemies' scrolling pass still runs state zero and the
            // common tail which publishes the collision row before freezing.
            if (linkPosition is Vector2 target) UpdateNativeCollisionMode(target);
        }
        return Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    // enemyStandardUpdate publishes properties and var3d on every state-zero
    // dispatch, even if the native sword part pool is currently exhausted.
    private void InitializeNativeProperties() =>
        _scentAttraction.Initialize(ConsumeNativeStandardInit(_random).Value);

    private void InitializeState(bool swordSlotAvailable)
    {
        if (!swordSlotAvailable) return;
        _angle = _random.NextCardinalAngle();
        _speedRaw = _behavior.WanderSpeedRaw;
        _counter1 = 1;
        _counter2 = _behavior.CooldownFrames[Record.SubId];
        _state = SwordEnemyState.Wandering;
        SetDirectionalAnimation();
        Visible = true;
    }

    private bool WithinChaseRange(float target, float position) =>
        ((Mathf.FloorToInt(target) - Mathf.FloorToInt(position) + _behavior.ChaseRadius) & 0xff)
            < _behavior.ChaseRadius * 2 + 1;

    private static int NudgeAngle(int angle, int target)
    {
        int clockwise = (target - angle) & ObjectAngle.Mask;
        if (clockwise == 0)
            return angle;
        return clockwise <= 0x10
            ? (angle + 1) & ObjectAngle.Mask
            : (angle - 1) & ObjectAngle.Mask;
    }
}

internal enum SwordEnemyState
{
    Uninitialized,
    SwitchHook = 3,
    FollowingScentSeed = 4,
    Wandering = 8,
    PreparingChase,
    Chasing
}

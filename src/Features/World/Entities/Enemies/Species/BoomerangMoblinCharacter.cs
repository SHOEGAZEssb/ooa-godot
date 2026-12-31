
namespace Oracles;

internal partial class BoomerangMoblinCharacter : EnemyCharacter, ITerrainShadowSource
{
    // Native visible bit 6 enables the existing terrain-effect renderer.
    int? ITerrainShadowSource.TerrainShadowZHigh => _initialized ? BurnZFixed >> 8 : null;
    internal override bool InitializationPending => !_initialized;


    private OracleRandom _random = null!;
    private EnemyTerrainMovement _movement = null!;
    private ScentSeedAttraction? _scentAttractionCache;
    private ScentSeedAttraction _scentAttraction => _scentAttractionCache ??= new();
    private BoomerangMoblinCharacterMoblinState _state;
    private int _counter;
    private int _angle;
    private bool _initialized;
    private bool _burnCollisionDisabled;
    private int _stunCounter;
    private int _stunSpeedZ;

    internal int BurnZFixed { get; set; }
    protected override Vector2 AnimationDrawOffset => base.AnimationDrawOffset + Vector2.Down * (BurnZFixed >> 8);
    internal int StunCounter => _stunCounter;
    internal override bool CollisionEnabled => !_burnCollisionDisabled && base.CollisionEnabled;

    internal void BeginSeedStatus(bool ember, int damage)
    {
        // collisionEffect34 disables collisions and sets HP to zero, before
        // the shared flame PART snapshots that HP and holds the enemy at one.
        if (ember) _burnCollisionDisabled = true;
        _stunCounter = ApplySeedDamageStatus(ember, ember ? Health : damage);
    }

    internal void ClearSeedStun() => _stunCounter = 0;

    internal void ReleaseBurn()
    {
        InvincibilityCounter = 0;
        _stunCounter = 1;
    }
    private bool _boomerangReturned;
    private BoomerangMoblinDatabase? _dataSourceCache;
    private BoomerangMoblinDatabase _data => _dataSourceCache ??= BoomerangMoblinDatabase.For(AssetRoot);

    internal ImportedEnemyDefinition Record { get; private set; }
    internal BoomerangMoblinCharacterMoblinState State => _state;
    internal int Counter => _counter;
    internal int Angle => _angle;
    internal int NativeSpeed => _data.SpeedRaw;
    internal int ScentAttractionCounter => _scentAttraction.Counter;

    internal void Initialize(
        ImportedEnemyDefinition record,
        OracleRoomData room,
        Vector2 position,
        OracleRandom random)
    {
        AssetRoot = record.AssetRoot;
        Record = record;
        InitializeEnemy(
            position,
            EnemyCharacterConfiguration.FromImported(record), deferNativeInitialization: true);
        Visible = false;
        _random = random;
        _movement = new EnemyTerrainMovement(this, room);
        ConfigureSwordKnockback(
            room,
            EnemyKnockbackMotion.Terrain,
            checksHazards: true);
    }

    internal int UpdateFrame(
        Vector2 linkPosition,
        Vector2? scentSeedTarget = null, int frameCounter = 0)
    {
        if (IsDead)
            return -1;
        if (BeginFrame())
            return -1;
        if (_burnCollisionDisabled && Health == 0)
        {
            // The common death path runs on the enemy visit after the flame
            // restores zero HP, not during the flame part's dispatch.
            KillFromParent();
            BeginFrame(advanceInvincibility: false);
            return -1;
        }
        if (_stunCounter > 0)
        {
            int z = BurnZFixed;
            Position = EnemyStunMotion.Update(Position, (int)_state, frameCounter, ref _stunCounter, ref z, ref _stunSpeedZ);
            BurnZFixed = z;
            return -1;
        }
        if (CheckHazards())
            return -1;
        if (!_initialized)
        {
            // state 0 initializes SPEED_80 and chooses the first route on the
            // enemy's first object update, not while the room is parsed.
            _initialized = true;
            ConsumeNativeStandardInit(_random); // shared properties and var3d precede route selection.
            ChooseDirection();
            Visible = true;
            return -1;
        }
        if (scentSeedTarget is { } scentPosition)
        {
            _state = BoomerangMoblinCharacterMoblinState.FollowingScentSeed;
            _angle = _scentAttraction.UpdateAngle(
                Position, scentPosition, _angle, cardinal: true);
            SetAnimation(_angle >> 3);
            _movement.MoveAtAngle(
                _angle,
                _data.SpeedRaw,
                allowHoles: false);
            AdvanceAnimation();
            return -1;
        }
        if (_state == BoomerangMoblinCharacterMoblinState.FollowingScentSeed)
        {
            ChooseDirection();
            return -1;
        }
        switch (_state)
        {
            case BoomerangMoblinCharacterMoblinState.Moving:
                _counter--;
                if (_counter == 0 || !_movement.MoveAtAngle(
                    _angle,
                    _data.SpeedRaw,
                    allowHoles: false))
                {
                    _state = BoomerangMoblinCharacterMoblinState.Deciding;
                }
                break;

            case BoomerangMoblinCharacterMoblinState.Deciding:
                ChooseDirection();
                int target = (OracleObjectMovement.Shared.RelativeAngle(
                    Position, linkPosition) + 4) & ObjectAngle.CardinalMask;
                if (target == _angle)
                {
                    return _angle;
                }
                return -1;

            case BoomerangMoblinCharacterMoblinState.WaitingForBoomerang:
                if (_boomerangReturned)
                {
                    _boomerangReturned = false;
                    ChooseDirection();
                    return -1;
                }
                break;
        }
        AdvanceAnimation();
        return -1;
    }

    internal void ReturnBoomerang() => _boomerangReturned = true;

    // boomerangMoblin.s @state_9 changes state only after
    // ecom_spawnProjectile succeeds. Failure retains the newly chosen route.
    internal void BeginWaitingForBoomerang() =>
        _state = BoomerangMoblinCharacterMoblinState.WaitingForBoomerang;

    private void ChooseDirection()
    {
        // @gotoState8WithRandomAngleAndCounter calls getRandomNumber for the
        // duration, then ecom_setRandomCardinalAngle consumes a second value.
        _counter = _data.RouteCounters[
            _random.Next().Value & 0x03].Value;
        _angle = _random.NextCardinalAngle();
        _state = BoomerangMoblinCharacterMoblinState.Moving;
        SetAnimation(_angle >> 3);
    }
}

internal enum BoomerangMoblinCharacterMoblinState
{
    FollowingScentSeed = 4,
    Moving = 8,
    Deciding = 9,
    WaitingForBoomerang = 10
}

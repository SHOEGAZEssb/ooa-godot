
namespace Oracles;

internal partial class SandCrabCharacter : SwitchHookEnemyCharacter, ITerrainShadowSource
{
    internal override bool InitializationPending => _state == SandCrabState.Uninitialized;
    private readonly SandCrabBehaviorProfile _behavior = CommonEnemyBehavior.Shared.SandCrab;
    private OracleRandom _random = null!;
    private EnemyTerrainMovement _movement = null!;
    private readonly ScentSeedAttraction _scentAttraction = new();
    private SandCrabState _state;
    private int _counter;
    private int _angle;
    private int _speedRaw;
    private int _zFixed;
    private int _speedZ;

    internal ImportedEnemyDefinition Record { get; private set; }
    internal SandCrabState State => _state;
    internal int Counter => _counter;
    internal int Angle => _angle;
    internal int SpeedRaw => _speedRaw;
    internal int ScentAttractionCounter => _scentAttraction.Counter;
    internal int ZFixed => _zFixed;
    internal override bool CollisionEnabled => base.CollisionEnabled && _state != SandCrabState.SwitchHook;
    int? ITerrainShadowSource.TerrainShadowZHigh => _zFixed >> 8;
    protected override Vector2 AnimationDrawOffset => base.AnimationDrawOffset + new Vector2(0, _zFixed >> 8);

    internal void Initialize(
        ImportedEnemyDefinition record,
        OracleRoomData room,
        Vector2 position,
        OracleRandom random)
    {
        Record = record;
        _random = random;
        _movement = new EnemyTerrainMovement(this, room);
        _state = SandCrabState.Uninitialized;
        InitializeEnemy(
            position,
            EnemyCharacterConfiguration.FromImported(record), deferNativeInitialization: true);
        ConfigureSwordKnockback(room, EnemyKnockbackMotion.Terrain);
        Visible = false;
    }

    internal void InitializeMovement()
    {
        // enemyStandardUpdate seeds var3d before enemyCode1a, including scroll preload.
        _scentAttraction.Initialize(ConsumeNativeStandardInit(_random).Value);
        _state = SandCrabState.ChoosingDirection;
        Visible = true;
    }

    internal void UpdateFrame(Vector2? scentSeedTarget = null)
    {
        if (IsDead || BeginFrame())
            return;

        // commonCode.s:ecom_checkScentSeedActive only redirects states >= $08.
        // State $04 continues its own scent handler; state $03 stays held.
        if ((_state >= SandCrabState.ChoosingDirection || _state == SandCrabState.FollowingScentSeed) &&
            scentSeedTarget is { } scentPosition)
        {
            _state = SandCrabState.FollowingScentSeed;
            _angle = _scentAttraction.UpdateAngle(
                Position, scentPosition, _angle, cardinal: true);
            _speedRaw = (_angle & 0x08) == 0
                ? _behavior.VerticalSpeedRaw
                : _behavior.HorizontalSpeedRaw;
            _movement.MoveAtAngle(_angle, _speedRaw, allowHoles: false);
            AdvanceAnimation();
            return;
        }
        if (_state == SandCrabState.FollowingScentSeed)
        {
            _state = SandCrabState.ChoosingDirection;
            AdvanceAnimation();
            return;
        }

        switch (_state)
        {
            case SandCrabState.SwitchHook:
                // sandCrab.s:@state_switchHook: $00 increments once, $01/$02
                // wait; $03 uses commonCode.s:ecom_fallToGroundAndSetState8.
                if (AdvanceHookLanding(ref _speedZ))
                    _state = SandCrabState.ChoosingDirection;
                QueueRedraw();
                return;

            case SandCrabState.Uninitialized:
                InitializeMovement();
                return;

            case SandCrabState.ChoosingDirection:
                OracleRandomResult result = _random.Next();
                _state = SandCrabState.Moving;
                _angle = result.High & _behavior.AngleMask;
                _counter = _behavior.DurationBase +
                    (result.Low & _behavior.DurationMask);
                _speedRaw = (_angle & 0x08) == 0
                    ? _behavior.VerticalSpeedRaw
                    : _behavior.HorizontalSpeedRaw;
                AdvanceAnimation();
                return;

            case SandCrabState.Moving:
                _counter = (_counter - 1) & 0xff;
                if (_counter == 0)
                {
                    _state = SandCrabState.ChoosingDirection;
                    AdvanceAnimation();
                    return;
                }

                // hFF8D also reports a fractional SPEED_40 step without a pixel carry.
                if (!_movement.MoveUsingAdjacentWalls(_angle, _speedRaw, allowHoles: false, topDown: false))
                    _state = SandCrabState.ChoosingDirection;
                AdvanceAnimation();
                return;
        }
    }

    private protected override bool HookStateActive => _state == SandCrabState.SwitchHook;
    private protected override int HookZFixed { get => _zFixed; set => _zFixed = value; }
    private protected override void EnterSwitchHookState() => _state = SandCrabState.SwitchHook;
    private protected override bool RetainsSwitchHook => true;

}

internal enum SandCrabState
{
    Uninitialized,
    SwitchHook = 3,
    FollowingScentSeed = 4,
    ChoosingDirection = 8,
    Moving
}

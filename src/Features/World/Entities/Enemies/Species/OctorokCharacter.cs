
namespace Oracles;

/// <summary>The first admitted visit initializes movement. Walking and scent response start on later visits.</summary>
public partial class OctorokCharacter : EnemyCharacter, ITerrainShadowSource
{
    internal override bool InitializationPending => _state == OctorokState.Uninitialized;
    private OctorokDatabase? _behaviorSourceCache;
    private OctorokDatabase _behavior => _behaviorSourceCache ??= OctorokDatabase.For(AssetRoot);
    private OracleRandom _random = null!;
    private EnemyTerrainMovement _movement = null!;
    private ScentSeedAttraction? _scentAttractionCache;
    private ScentSeedAttraction _scentAttraction => _scentAttractionCache ??= new();
    private OctorokState _state;
    private int _counter1;
    private int _walkCounter;
    private int _angle;
    private int _stunCounter;
    private int _stunZFixed;
    private int _stunSpeedZ;
    private bool _burnCollisionDisabled;
    internal int ZFixed { get => _stunZFixed; set => _stunZFixed = value; }
    internal override bool NativeCollisionEnabled => !_burnCollisionDisabled && base.NativeCollisionEnabled;
    internal void BeginSeedStatus(bool ember, int damage)
    {
        _stunCounter = ApplySeedDamageStatus(ember, damage);
        if (ember && Health == 0) _burnCollisionDisabled = true;
    }
    internal void EnterGaleState() { _state = OctorokState.Gale; _stunCounter = 0; }

    public OctorokRecord Record { get; private set; }
    internal OctorokState State => _state;
    internal int Counter1 => _counter1;
    internal int WalkCounter => _walkCounter;
    internal int Angle => _angle;
    internal int NativeSpeedRaw => InitializationPending ? 0 : Record.SpeedRaw;
    internal int StunCounter => _stunCounter;
    int? ITerrainShadowSource.TerrainShadowZHigh => !InitializationPending ? _stunZFixed >> 8 : null;
    internal int CurrentAnimationFrame => AnimationFrame;
    internal int ScentAttractionCounter => _scentAttraction.Counter;

    internal void Initialize(
        OctorokRecord record,
        OracleRoomData room,
        Vector2 position,
        OracleRandom random)
    {
        AssetRoot = record.AssetRoot;
        Record = record;
        _random = random;
        _movement = new EnemyTerrainMovement(this, room);

        string[] encodedAnimations =
        {
            record.UpAnimation,
            record.RightAnimation,
            record.DownAnimation,
            record.LeftAnimation
        };
        InitializeEnemy(
            position,
            EnemyCharacterConfiguration.FromSprite(record.AssetRoot,
                record.Health,
                record.CollisionRadiusX,
                record.CollisionRadiusY,
                record.SpriteName,
                encodedAnimations,
                record.TileBase,
                record.Palette), deferNativeInitialization: true,
            animationNativeCursors: _behavior.AnimationCursors(record.SubId));
        ConfigureSwordKnockback(
            room,
            EnemyKnockbackMotion.Terrain,
            checksHazards: true);

        _state = OctorokState.Uninitialized;
        _counter1 = _walkCounter = _angle = 0;
        _stunCounter = _stunZFixed = _stunSpeedZ = 0;
        _burnCollisionDisabled = false;
        _scentAttraction.Initialize(0);
        Visible = false;
    }

    private void InitializeWalking()
    {
        OracleRandomResult initial = _random.Next();
        _counter1 = _behavior.CounterValues[
            initial.Value & Record.CounterMask].Value;
        _angle = initial.High & 0x18;
        _walkCounter =
            _behavior.WalkCounterValues[initial.Low & 0x03].Value;
        _state = OctorokState.Walking;
        Visible = true;
        SetAnimationFromAngle();
        QueueRedraw();
    }

    internal ScreenTransitionPresentation PrepareForScreenTransition()
    {
        if (InitializationPending) UpdateFrame(Vector2.Zero);
        return Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    internal override void ApplyBoomerangStun(int updates) => _stunCounter = updates;

    internal bool UpdateFrame(Vector2 linkPosition, Vector2? scentSeedTarget = null, int frameCounter = 0)
    {
        if (IsDead)
            return false;

        if (InitializationPending)
        {
            // enemyStandardUpdate seeds var3d before enemyCode09 checks
            // hazards. Only an admitted species initializer takes the second
            // draw; state0 yields before walking or responding to scent.
            _scentAttraction.Initialize(ConsumeNativeStandardInit(_random).Value);
            if (ContinueHazard() || CheckHazards()) return false;
            InitializeWalking();
            return false;
        }

        // enemyStandardUpdate gives pending hits and recoil priority over stun.
        // Its final stun decrement still suppresses species AI for this update.
        bool stunned = !NativeHitPending && !HasActiveKnockback && Health > 0 && _stunCounter != 0;
        if (stunned)
            Position = EnemyStunMotion.Update(Position, (int)_state, frameCounter,
                ref _stunCounter, ref _stunZFixed, ref _stunSpeedZ);
        if (BeginFrame())
            return false;
        if (CheckHazards())
            return false;
        if (Health == 0) { Finish(); return false; }

        if (stunned)
        {
            QueueRedraw();
            return false;
        }

        if (scentSeedTarget is { } scentPosition)
        {
            _state = OctorokState.FollowingScentSeed;
            _angle = _scentAttraction.UpdateAngle(
                Position, scentPosition, _angle, cardinal: true);
            SetAnimationFromAngle();
            _movement.MoveAtAngle(
                _angle, NativeSpeedRaw, allowHoles: false);
            AdvanceAnimation();
            return false;
        }
        if (_state == OctorokState.FollowingScentSeed)
        {
            // octorok_state_followingScentSeed writes state $08 and returns;
            // ordinary decision logic resumes on the following update.
            _state = OctorokState.Deciding;
            return false;
        }

        switch (_state)
        {
            case OctorokState.Deciding:
                DecideNextAction(linkPosition);
                break;
            case OctorokState.Standing:
                UpdateStanding(linkPosition);
                break;
            case OctorokState.Walking:
                UpdateWalking();
                break;
            case OctorokState.Shooting:
                return UpdateShooting();
        }
        return false;
    }

    /// <summary>Applies two raw damage units if the target is alive, collidable and vulnerable.</summary>
    public bool TakeSwordHit(Vector2 sourcePosition)
        => TakeSwordHit(sourcePosition, 2);

    internal override bool TakeSwordHit(Vector2 sourcePosition, int damage)
    {
        if (IsDead || !CollisionEnabled || InvincibilityCounter > 0)
            return false;

        if (!TakeRawDamage(damage))
            return false;
        return true;
    }

    internal override bool TakeBurnHit(int damage) => TakeRawDamage(damage);

    private bool TakeRawDamage(int damage)
    {
        if (IsDead || !CollisionEnabled)
            return false;
        return ApplyDamage(damage, invincibilityFrames: 0);
    }

    internal void SetStateForValidation(
        OctorokState state,
        int counter1 = 0,
        int walkCounter = 0,
        int angle = ObjectAngle.Up)
    {
        _state = state;
        // this fixture entry declares an already initialized source pose.
        Visible = state != OctorokState.Uninitialized;
        _counter1 = counter1;
        _walkCounter = walkCounter;
        _angle = angle & ObjectAngle.CardinalMask;
        SetAnimationFromAngle();
    }

    private void DecideNextAction(Vector2 linkPosition)
    {
        int decision = _random.Next().Value & Record.CounterMask;
        if (decision == 0)
        {
            _state = OctorokState.Shooting;
            _counter1 = _behavior.Behavior.ShootDelayFrames;
            if (Record.SubId >= 2)
            {
                _angle = GetCardinalAngleToward(linkPosition);
                SetAnimationFromAngle();
            }
            return;
        }

        _state = OctorokState.Standing;
        _counter1 = _behavior.CounterValues[decision].Value;
    }

    private void UpdateStanding(Vector2 linkPosition)
    {
        _counter1--;
        if (_counter1 > 0)
            return;

        _state = OctorokState.Walking;
        OracleRandomResult result = _random.Next();
        _walkCounter =
            _behavior.WalkCounterValues[result.Value & 0x03].Value;
        _angle = result.Low & 0x18;
        if ((result.High & 0x03) == 0)
            _angle = GetCardinalAngleToward(linkPosition);
        SetAnimationFromAngle();
    }

    private void UpdateWalking()
    {
        _walkCounter--;
        if (_walkCounter == 0)
        {
            _state = OctorokState.Deciding;
            return;
        }

        if (!_movement.MoveUsingAdjacentWalls(
            _angle,
            NativeSpeedRaw,
            allowHoles: false,
            topDown: true))
        {
            _angle = _random.NextCardinalAngle();
            SetAnimationFromAngle();
        }
        AdvanceAnimation();
    }

    private bool UpdateShooting()
    {
        _counter1--;
        if (_counter1 > 0)
            return false;

        _counter1 = _behavior.Behavior.PostShotWaitFrames;
        _state = OctorokState.Standing;
        return true;
    }

    private int GetCardinalAngleToward(Vector2 target)
    {
        return (OracleObjectMovement.Shared.RelativeAngle(Position,target) + 4) & ObjectAngle.CardinalMask;
    }

    private void SetAnimationFromAngle()
    {
        // ecom_updateAnimationFromAngle compares the current direction;
        // choosing that same cardinal direction retains the animation clock.
        SetNativeAngleAnimation(_angle);
    }
}

internal enum OctorokState
{
    Uninitialized = 0,
    FollowingScentSeed = 4,
    Gale = 5,
    Deciding = 8,
    Standing = 9,
    Walking = 10,
    Shooting = 11
}

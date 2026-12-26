
namespace Oracles;

/// <summary>ENEMY_SHADOW_HAG_BUG $42, an uncounted Shadow Hag child.</summary>
internal sealed partial class ShadowHagBug : EnemyCharacter
{
    internal override bool InitializationPending => !_initialized;

    private ShadowHagBoss _owner = null!;
    private OracleRandom _random = null!;
    private ShadowHagBugState _state;
    private int _counter1;
    private int _counter2;
    private int _angle;
    private int _zFixed;
    private int _speedZ;
    private bool _initialized;
    private bool _reportedFinished;
    private bool _deathPuff;

    internal ImportedEnemyDefinition Record { get; private set; }
    internal int ZFixed => _zFixed;
    internal bool DeathPuff => _deathPuff;
    internal int NativeState => !_initialized ? 0 : _state == ShadowHagBugState.Airborne ? 8 : 9;
    internal int NativeCounter1 => _counter1;
    internal int NativeCounter2 => _counter2;
    internal int NativeAngle => _angle;
    internal int NativeSpeed => _initialized ? 0x0f : 0;
    protected override Vector2 AnimationDrawOffset =>
        base.AnimationDrawOffset + Vector2.Down * (_zFixed >> 8);

    internal void Initialize(
        ImportedEnemyDefinition record,
        ShadowHagBoss owner,
        OracleRandom random,
        Vector2 position)
    {
        AssetRoot = record.AssetRoot;
        Record = record;
        _owner = owner;
        _random = random;
        InitializeEnemy(
            position,
            EnemyCharacterConfiguration.FromImported(record));
        Name = "ShadowHagBug";
        ZIndex = ObjectDrawPriority.BehindLinkZIndex;
        Visible = false;
    }

    internal void UpdateFrame(
        Vector2 linkTarget,
        ICollection<RoomEntitySpawn> spawns)
    {
        _ = spawns;
        if (_owner.Defeated && !IsDead)
        {
            _deathPuff = true;
            FinishAndReport();
            return;
        }
        if (IsDead)
        {
            ReportFinished();
            return;
        }
        if (BeginFrame())
            return;
        if (!_initialized)
        {
            _random.Next(); // enemyStandardUpdate initializes var3d before state0.
            _initialized = true;
            _state = ShadowHagBugState.Airborne;
            _speedZ = -0xe0;
            _angle = _random.Next().Value & 0x1f;
            Visible = true;
            QueueRedraw();
            return;
        }

        if (_state == ShadowHagBugState.Airborne)
        {
            if (!OracleObjectMath.UpdateSpeedZ(
                    ref _zFixed, ref _speedZ, 0x12))
            {
                MoveAndAnimate();
                return;
            }
            _state = ShadowHagBugState.Chasing;
            _counter1 = _random.Next().Value;
            _counter2 = 180;
        }

        _counter2 = Math.Max(0, _counter2 - 1); // ecom_decCounter2 saturates.
        if (_counter2 == 0)
        {
            FinishAndReport();
            return;
        }
        if (_counter2 < 30)
            Visible = !Visible;
        _counter1 = DecrementByte(_counter1);
        if ((_counter1 & 7) == 0)
        {
            OracleRandomResult result = _random.Next();
            Vector2 target = new(
                (OracleObjectPosition.HighByte(linkTarget.X) + (result.Low & 0x0f) - 8) & 255,
                (OracleObjectPosition.HighByte(linkTarget.Y) + (result.High & 0x0f) - 8) & 255);
            int targetAngle = OracleObjectMovement.Shared.RelativeAngle(
                Position, target);
            _angle = OracleObjectMath.NudgeAngleTowards(_angle, targetAngle);
        }
        MoveAndAnimate();
    }

    internal override bool TakeSwordHit(Vector2 sourcePosition, int damage)
    {
        if (!TakeDeferredNoKnockbackHit(sourcePosition, damage)) return false;
        DeferNativeHitStatus();
        return true;
    }

    internal override bool TakeBurnHit(int damage) => TakeSwordHit(Position, damage);

    protected override void CompleteKnockbackDeath()
    {
        _deathPuff = true;
        FinishAndReport();
    }

    private void MoveAndAnimate()
    {
        Position = ApplyMovementSpeed(OracleObjectPosition.FromPixels(Position), 0x0f, _angle).PrecisePosition;
        AdvanceAnimation();
        QueueRedraw();
    }

    private void FinishAndReport()
    {
        Finish();
        ReportFinished();
    }

    private void ReportFinished()
    {
        if (_reportedFinished)
            return;
        _reportedFinished = true;
        _owner.BugFinished();
    }

    private static int DecrementByte(int value) => (value - 1) & 0xff;
}

internal enum ShadowHagBugState
{
    Airborne,
    Chasing
}

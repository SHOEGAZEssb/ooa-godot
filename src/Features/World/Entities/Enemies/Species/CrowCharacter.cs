
namespace Oracles;

/// <summary>
/// ENEMY_CROW ($41) and ENEMY_BLUE_CROW ($4c), subid $00/$01. The perched Crow turns toward Link, rises for
/// 25 updates when approached, then charges with the original 32-step angle,
/// SPEED_140 movement, random four-step aim offset, and eight-update steering.
/// </summary>
public partial class CrowCharacter : EnemyCharacter, ITerrainShadowSource
{
    internal override bool InitializationPending => !_initialized;

    int? ITerrainShadowSource.TerrainShadowZHigh => Z;
    private static CrowBehaviorProfile Behavior => CommonEnemyMotion.Shared.Crow;
    private OracleRandom _random = null!;
    private Vector2 _precisePosition;
    private CrowState _state;
    private int _counter1;
    private int _counter2;
    private int _angle;
    private int _zFixed;
    private int _stunCounter;
    private int _stunSpeedZ;
    private bool _burnCollisionDisabled;
    private bool _collisionEnabled;
    private bool _initialized;
    private Func<int> _activeCrows = static () => 0;
    private Vector2 _targetPosition;
    private int _speed;
    internal bool OccupiesAttackLane => SourceState >= 9;
    internal int SourceState => !_initialized ? 0 : Record.SubId == 0 ? (int)_state + 8 : (int)_state;

    public CrowRecord Record { get; private set; }
    internal bool DeletedOutOfBounds { get; private set; }
    /// <inheritdoc/>
    public override Rect2 CollisionBounds => CollisionEnabled && !IsDead
        ? new Rect2(
            Position - new Vector2(Record.CollisionRadiusX, Record.CollisionRadiusY),
            new Vector2(Record.CollisionRadiusX * 2, Record.CollisionRadiusY * 2))
        : new Rect2(Position, Vector2.Zero);
    internal CrowState State => _state;
    internal int Counter1 => _counter1;
    internal int Counter2 => _counter2;
    internal int Angle => _angle;
    internal int Z => _zFixed >> 8;
    internal int ZFixed { get => _zFixed; set => _zFixed = value; }
    internal int StunCounter => _stunCounter;
    internal byte NativeInitRandom { get; private set; }
    internal override bool CollisionEnabled =>
        base.CollisionEnabled && _collisionEnabled && !_burnCollisionDisabled;
    internal Vector2 PrecisePosition => _precisePosition;
    protected override bool DrawsAnimation => !IsDead && Visible;
    protected override Vector2 AnimationDrawOffset => new(-16, -16 + Z);

    internal void Initialize(
        CrowRecord record,
        OracleRoomData room,
        Vector2 position,
        OracleRandom random,
        Func<int>? activeCrows = null)
    {
        AssetRoot = record.AssetRoot;
        if (record.Id is not (EnemyId.Crow or EnemyId.BlueCrow) || record.SubId is not (0 or 1))
            throw new InvalidOperationException(
                $"CrowCharacter requires a native Crow definition, got ${record.Id:x2}:${record.SubId:x2}.");

        Record = record;
        _random = random;
        _activeCrows = activeCrows ?? (static () => 0);
        _precisePosition = position;

        InitializeEnemy(
            OracleObjectMath.ToPixelPosition(position),
            EnemyCharacterConfiguration.FromSprite(record.AssetRoot,
                record.Health,
                record.CollisionRadiusX,
                record.CollisionRadiusY,
                record.SpriteName,
                [
                    record.PerchedRightAnimation,
                    record.PerchedLeftAnimation,
                    record.FlightRightAnimation,
                    record.FlightLeftAnimation
                ],
                record.TileBase,
                record.Palette), deferNativeInitialization: true);
        ConfigureSwordKnockback(
            room,
            EnemyKnockbackMotion.ScreenBoundary,
            precisePosition: () => _precisePosition,
            setPrecisePosition: SetKnockbackPosition);
        RestartAnimation(0);
        Visible = false;
    }

    internal void PrepareForScreenTransition()
    {
        if (_initialized) return;
        NativeInitRandom = ConsumeNativeStandardInit(_random).Value; // enemyStandardUpdate initializes health and seeds var3d before state0.
        _initialized = true;
        Visible = Record.SubId == 0;
        if (Record.SubId == 1) _state = CrowState.Offscreen;
    }

    internal void UpdateFrame(Vector2 linkPosition, int frameCounter = 0)
    {
        if (IsDead)
            return;
        if (!_initialized)
        {
            PrepareForScreenTransition();
            return;
        }
        if (BeginFrame())
            return;
        if (_burnCollisionDisabled && Health == 0)
        {
            // flame.s restores the zero health on its final PART visit;
            // enemyStandardUpdate dispatches death on this next ENEMY visit.
            KillFromParent();
            BeginFrame(advanceInvincibility: false);
            return;
        }
        if (_stunCounter != 0)
        {
            SetKnockbackPosition(EnemyStunMotion.Update(_precisePosition, SourceState,
                frameCounter, ref _stunCounter, ref _zFixed, ref _stunSpeedZ));
            return;
        }
        if (Record.SubId == 1) { UpdateOffscreen(linkPosition); return; }

        switch (_state)
        {
            case CrowState.Perched:
                FaceTarget(linkPosition, flight: false);
                if (!WithinUnsignedApproachRange(linkPosition))
                    return;
                _state = CrowState.Rising;
                _counter1 = Behavior.RisingFrames;
                return;

            case CrowState.Rising:
                FaceTarget(linkPosition, flight: true);
                _counter1--;
                if (_counter1 == 0)
                {
                    BeginCharge(linkPosition);
                }
                else if ((_counter1 & 0x03) == 0)
                {
                    _zFixed -= 0x100;
                }
                AdvanceAnimation();
                return;

            case CrowState.Charging:
                if (!WithinChargeScreenBounds())
                {
                    DeletedOutOfBounds = true;
                    Finish();
                    return;
                }

                if (_counter2 > 0)
                {
                    _counter2--;
                    if (_counter2 != 0 && (_counter2 & 0x07) == 0)
                    {
                        int target = OracleObjectMovement.Shared.RelativeAngle(
                            Position, linkPosition);
                        _angle = OracleObjectMath.NudgeAngleTowards(_angle, target);
                        SetDirectionalAnimation(flight: true);
                    }
                }
                Position = ApplyMovementSpeed(ref _precisePosition, Record.SpeedRaw, _angle);
                AdvanceAnimation();
                return;
        }
    }

    // crows.s:crow_subid1 uses the live physical ENEMY walk for admission.
    // Hidden crows retain their slot and RNG state between repeated attacks.
    private void UpdateOffscreen(Vector2 linkPosition)
    {
        var flight = CommonEnemyMotion.Shared.OffscreenCrow;
        switch (_state)
        {
            case CrowState.Offscreen:
                int active = _activeCrows();
                if (active >= flight.AttackLimit) return;
                _state = CrowState.SpawnDelay;
                _counter1 = active == 0 ? flight.FirstDelayFrames : flight.SecondDelayFrames;
                return;
            case CrowState.SpawnDelay:
                if (--_counter1 != 0) return;
                const int spawnRowBytes = 4;
                int quadrant = (linkPosition.Y >= flight.QuadrantY ? 2 : 0) +
                    (linkPosition.X >= flight.QuadrantX ? 1 : 0);
                int row = quadrant * spawnRowBytes;
                var positions = flight.Spawns;
                _precisePosition = new Vector2(positions[row + 1].Value, positions[row].Value) +
                    _precisePosition - _precisePosition.Floor();
                Position = _precisePosition.Floor();
                _targetPosition = new(positions[row + 3].Value, positions[row + 2].Value);
                _angle = OracleObjectMovement.Shared.RelativeAngle(Position, linkPosition);
                _state = CrowState.Entering;
                _collisionEnabled = true; _speed = flight.EntrySpeedRaw; _zFixed = flight.FlightZ << 8;
                SetDirectionalAnimation(flight: true); Visible = true;
                return;
            case CrowState.Entering:
                if ((((int)Position.X - (int)_targetPosition.X + 1) & 255) < 2 &&
                    (((int)Position.Y - (int)_targetPosition.Y + 1) & 255) < 2)
                {
                    _state = CrowState.Hovering; _counter1 = flight.HoverFrames;
                    _angle = OracleObjectMovement.Shared.RelativeAngle(Position, linkPosition);
                    SetDirectionalAnimation(flight: true);
                }
                else
                {
                    _angle = OracleObjectMovement.Shared.RelativeAngle(Position, _targetPosition);
                    Position = ApplyMovementSpeed(ref _precisePosition, _speed, _angle);
                    SetDirectionalAnimation(flight: true);
                }
                AdvanceAnimation(); return;
            case CrowState.Hovering:
                if (--_counter1 == 0)
                {
                    _counter1 = flight.RetargetFrames; _counter2 = 0;
                    _state = CrowState.Accelerating; _targetPosition = linkPosition;
                    _speed = flight.InitialChargeSpeedRaw;
                }
                AdvanceAnimation(); return;
            case CrowState.Accelerating:
                if (!WithinChargeScreenBounds()) { _state = CrowState.Leaving; AdvanceAnimation(); return; }
                _counter1 = (_counter1 - 1) & 255;
                if (_counter1 == 0) _angle = OracleObjectMovement.Shared.RelativeAngle(Position, linkPosition);
                if (_counter2 != flight.AccelerationLimit) _counter2++;
                _speed = flight.Speeds[(_counter2 & 0xf0) >> 4].Value;
                Position = ApplyMovementSpeed(ref _precisePosition, _speed, _angle);
                AdvanceAnimation(); return;
            case CrowState.Leaving:
                _state = CrowState.Offscreen; _collisionEnabled = false; Visible = false;
                return;
            default: throw new InvalidOperationException($"crows.s: $41:$01 state ${(int)_state:x2}.");
        }
    }

    internal void BeginSeedStatus(bool ember, int damage)
    {
        _stunCounter = ApplySeedDamageStatus(ember, damage);
        if (ember && Health == 0) _burnCollisionDisabled = true;
    }

    internal override void ApplyBoomerangStun(int updates) => _stunCounter = updates;
    internal void ClearSeedStun() => _stunCounter = 0;
    internal void ReleaseBurn()
    {
        InvincibilityCounter = 0;
        _stunCounter = 1;
    }

    internal bool TakeSwordHit(int damage)
    {
        if (IsDead || InvincibilityCounter > 0 || !CollisionEnabled)
            return false;
        bool accepted = ApplyDamage(damage, invincibilityFrames: 0);
        if (accepted && Record.SubId == 1) DeferNativeHitStatus();
        return accepted;
    }

    private bool WithinUnsignedApproachRange(Vector2 target)
    {
        int crowY = (int)Position.Y & 0xff;
        int crowX = (int)Position.X & 0xff;
        int targetY = (int)target.Y & 0xff;
        int targetX = (int)target.X & 0xff;
        return ((targetY - crowY + Behavior.ApproachRadiusY) & 0xff) <
                Behavior.ApproachRadiusY * 2 + 1 &&
            ((targetX - crowX + Behavior.ApproachRadiusX) & 0xff) <
                Behavior.ApproachRadiusX * 2 + 1;
    }

    private void BeginCharge(Vector2 linkPosition)
    {
        _state = CrowState.Charging;
        _counter2 = Behavior.ChargeFrames;
        _collisionEnabled = true;
        _angle = OracleObjectMovement.Shared.RelativeAngle(
            Position, linkPosition);
        int offset = (_random.Next().Value & 0x04) == 0 ? -4 : 4;
        // crow_subid0_state9 adds in the raw byte without masking to $1f.
        // It retains the pre-offset animation until the next steering visit.
        _angle = (_angle + offset) & 0xff;
    }

    private void FaceTarget(Vector2 target, bool flight)
    {
        _angle = OracleObjectMovement.Shared.RelativeAngle(Position, target);
        SetDirectionalAnimation(flight);
    }

    private void SetDirectionalAnimation(bool flight)
    {
        // crow_setAnimationFromAngle deliberately preserves the current
        // animation when the target is exactly above or below the Crow.
        if ((_angle & 0x0f) == 0)
            return;
        int animation = (flight ? 2 : 0) + ((_angle & 0x10) == 0 ? 1 : 0);
        if (AnimationIndex != animation)
            RestartAnimation(animation);
    }

    private bool WithinChargeScreenBounds()
    {
        int y = (int)Mathf.Floor(_precisePosition.Y);
        int x = (int)Mathf.Floor(_precisePosition.X);
        return y >= 0 && y < Behavior.ScreenBottom &&
            x >= 0 && x < Behavior.ScreenRight;
    }

    private void SetKnockbackPosition(Vector2 position)
    {
        _precisePosition = position;
        Position = OracleObjectMath.ToPixelPosition(position);
    }
}

internal enum CrowState
{
    Perched,
    Rising,
    Charging,
    Offscreen = 8,
    SpawnDelay = 9,
    Entering = 10,
    Hovering = 11,
    Accelerating = 12,
    Leaving = 13
}

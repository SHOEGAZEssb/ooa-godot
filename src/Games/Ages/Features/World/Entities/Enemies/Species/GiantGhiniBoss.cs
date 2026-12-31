
namespace Oracles;

internal sealed partial class GiantGhiniBoss : EnemyCharacter
{
    internal override bool InitializationPending => !_initialized;


    private OracleRandom _random = null!;
    private OracleRoomData _room = null!;
    private Func<Vector2,Vector2> _worldToScreen = null!;
    private GiantGhiniBossBossState _state;
    private int _counter = 120;
    private int _angle;
    private int _targetPacked;
    private int _speed = 0x1e;
    private int _nudgeCounter = 2;
    private int _floatCounter = 16;
    private float _z;
    private float _zSpeed = 0.25f;
    private bool _childRequestsCharge;
    private int _childrenAlive;
    private int _childRespawnCounter;
    private int _targetScreenY;
    private Action<int> _playSound = null!;
    private Func<bool> _shuttersClosed = null!;
    internal RoomEntityManager World { get; private set; } = null!;
    private bool _initialized;
    private Action _initializeBossRoom = null!;
    private bool _introDoorsClosed;
    private bool _dying;
    private bool _deathReady;
    private int _deathCounter;

    internal ImportedEnemyDefinition Record { get; private set; }
    internal GiantGhiniBossBossState State => _state;
    internal int ChildrenAlive => _childrenAlive;
    internal bool Defeated => Health == 0 || IsDead;
    internal bool NativeBodyVisible => _state != GiantGhiniBossBossState.IntroWait && Visible;
    internal bool DrawEnabled => _state != GiantGhiniBossBossState.IntroWait || _dying;
    internal int ZHigh => Mathf.FloorToInt(_z);
    internal int NativeZFixed => (int)(_z * 256);
    internal int NativeSubId => _initialized && _state == GiantGhiniBossBossState.IntroWait ? 0x80 : 0;
    internal int NativeState => !_initialized ? 0 : _state switch
    {
        GiantGhiniBossBossState.IntroWait or GiantGhiniBossBossState.IntroFlicker => 8,
        GiantGhiniBossBossState.Moving => 9,
        _ => 10
    };
    internal int NativeCounter1 => !_initialized ? 0 : _dying ? _deathCounter :
        NativeState == 8 ? _counter : _nudgeCounter;
    internal int NativeCounter2 => !_initialized ? 0 : NativeState == 8 ? (_introDoorsClosed ? 30 : 0) :
        NativeState == 9 ? _childRespawnCounter : _counter;
    internal int NativeAngle => _angle;
    protected override int SwordInvincibilityFrames => 0x20;
    internal override bool CollisionEnabled =>
        base.CollisionEnabled && !_dying &&
        (_state is GiantGhiniBossBossState.Moving or GiantGhiniBossBossState.Charging);

    internal void Initialize(
        ImportedEnemyDefinition record,
        OracleRoomData room,
        Vector2 position,
        OracleRandom random,
        Action<int> playSound,
        Func<bool> shuttersClosed,
        RoomEntityManager world,
        Func<Vector2,Vector2> worldToScreen,
        Action initializeBossRoom)
    {
        AssetRoot = record.AssetRoot;
        Record = record;
        InitializeEnemy(
            position,
            EnemyCharacterConfiguration.FromImported(record), deferNativeInitialization: true);
        _room = room;
        _random = random;
        _playSound = playSound;
        _shuttersClosed = shuttersClosed;
        World = world;
        _worldToScreen = worldToScreen;
        _initializeBossRoom = initializeBossRoom;
        Visible = true;
    }

    internal void PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (_initialized) return;
        ConsumeNativeStandardInit(_random);
        _initialized = true;
        _counter = 120;
        _z = -8;
        Visible = false;
        World.RuntimeState.SetField("wEnemyIDToLoadExtraGfx", (byte)Record.Id);
        _initializeBossRoom();
        SpawnChildren(spawns);
    }

    internal void UpdateFrame(
        Player player,
        ICollection<RoomEntitySpawn> spawns)
    {
        // ENEMY $70 runs normal AI on JUST_HIT, then enemyBoss_dead on NO_HEALTH.
        if (IsDead || BeginFrame(continueDuringHitAndKnockback: true) && !_deathReady) return;
        if (!_initialized)
        {
            PrepareForScreenTransition(spawns);
            return;
        }
        if (_deathReady || _dying)
        {
            _deathCounter = AdvanceBossDeath(World, Record.Id, ref _dying, _deathCounter, spawns, ZHigh);
            return;
        }
        UpdateFloat();
        switch (_state)
        {
            case GiantGhiniBossBossState.IntroWait:
                if (!_introDoorsClosed)
                {
                    World.LockNativeMinibossIntro();
                    if (!_shuttersClosed())
                        return;
                    _introDoorsClosed = true;
                    _counter = 120;
                    return;
                }
                if (--_counter != 0)
                    return;
                _counter = 60;
                _state = GiantGhiniBossBossState.IntroFlicker;
                spawns.Add(new BossShadowSpawn(this,
                    () => Mathf.FloorToInt(_z),
                    () => !IsDead,
                    Size: 1,
                    YOffset: 12));
                return;

            case GiantGhiniBossBossState.IntroFlicker:
                Visible = !Visible;
                if (--_counter != 0)
                    return;
                Visible = true;
                _state = GiantGhiniBossBossState.Moving;
                World.ReleaseNativeMinibossIntro();
                _playSound(SoundId.MusMiniboss);
                ChooseTargetAngle(player.Position);
                _nudgeCounter=2;
                _childRequestsCharge=false;
                SetAnimation(0);
                SetChildRespawnTimer();
                return;

            case GiantGhiniBossBossState.Moving:
                if (_childRequestsCharge)
                {
                    BeginCharge(player.Position);
                    QueueRedraw();
                    return;
                }
                AdvanceAnimation();
                Move(_angle, _speed);
                if (--_nudgeCounter == 0)
                {
                    _nudgeCounter = 2;
                    // the target helper can reverse the live angle and replace
                    // this counter. Read that updated angle for the nudge.
                    int targetAngle=TargetAngle(player.Position);
                    _angle=OracleObjectMath.NudgeAngleTowards(_angle,targetAngle);
                }
                if (_childRespawnCounter > 0)
                    _childRespawnCounter--;
                if (_childRespawnCounter == 0)
                {
                    SetChildRespawnTimer();
                    if (_childrenAlive == 0 && (_random.Next().Value & 3) != 0)
                        SpawnChildren(spawns);
                }
                break;

            case GiantGhiniBossBossState.Charging:
                AdvanceAnimation();
                _counter = Math.Max(0,_counter-1); // ecom_decCounter2 saturates at zero.
                if ((_counter & 3) == 0)
                    _speed = Math.Min(0x78, _speed + 0x05);
                Move(_angle, _speed);
                if (_childRequestsCharge)
                    UpdateChargeTarget(player.Position);
                Vector2 target = PackedPositionCenter(_targetPacked);
                _angle = OracleObjectMovement.Shared.RelativeAngle(
                    Position, target);
                if (_room.GetPackedPosition(Position) == _targetPacked)
                {
                    _state = GiantGhiniBossBossState.Moving;
                    _speed = 0x1e;
                    _childRequestsCharge = false;
                    SetAnimation(0);
                    ChooseTargetAngle(player.Position);
                    _nudgeCounter=2;
                    SetChildRespawnTimer();
                }
                break;
        }
        QueueRedraw();
    }

    internal void ChildAttached(Player player)
    {
        _childRequestsCharge = true;
    }

    internal void ChildDetached() => _childRequestsCharge = false;
    internal void ChildFinished() => _childrenAlive = Math.Max(0, _childrenAlive - 1);

    protected override void CompleteKnockbackDeath() => _deathReady = true;

    internal override bool TakeSwordHit(Vector2 sourcePosition, int damage) =>
        TakeDeferredNoKnockbackHit(sourcePosition, damage);

    internal override bool TakeBurnHit(int damage) => TakeDeferredNoKnockbackHit(Position, damage);

    public override void _Draw()
    {
        if (!DrawEnabled)
            return;
        DrawSetTransform(Vector2.Down * _z);
        DrawCurrentAnimation();
        DrawSetTransform(Vector2.Zero);
    }

    private void SpawnChildren(ICollection<RoomEntitySpawn> spawns)
    {
        // giantGhini_spawnChildren allocates subids 3, 2, 1 in that order:
        // right, up, then left around the parent.
        for (int index = 0; index < 3; index++)
        {
            if (!TrySpawnNativeEnemy(new GiantGhiniChildSpawn(this, index), spawns)) break;
            _childrenAlive++;
        }
    }

    private void BeginCharge(Vector2 linkPosition)
    {
        _state = GiantGhiniBossBossState.Charging;
        _counter = 150;
        _speed = 0x05;
        SetAnimation(1);
        UpdateChargeTarget(linkPosition);
    }

    private void UpdateChargeTarget(Vector2 linkPosition)
    {
        _targetPacked = _room.GetPackedPosition(linkPosition);
        _angle = OracleObjectMovement.Shared.RelativeAngle(
            Position, linkPosition);
    }

    private void ChooseTargetAngle(Vector2 linkPosition) =>
        _angle = TargetAngle(linkPosition);

    private int TargetAngle(Vector2 linkPosition)
    {
        Vector2 camera=-_worldToScreen(Vector2.Zero);
        int cameraX=OracleObjectPosition.HighByte(camera.X);
        int cameraY=OracleObjectPosition.HighByte(camera.Y);
        int relativeY=(OracleObjectPosition.HighByte(linkPosition.Y)-cameraY)&0xff;
        int targetScreenY = relativeY < 72.0f ? 104 : 40;
        if (_targetScreenY != targetScreenY)
        {
            _targetScreenY = targetScreenY;
            _angle = OracleObjectMovement.Shared.RelativeAngle(
                Position, linkPosition) ^ ObjectAngle.HalfTurn;
            _nudgeCounter = 10;
        }
        return OracleObjectMovement.Shared.RelativeAngle(
            Position, new Vector2((cameraX+80)&0xff,(cameraY+targetScreenY)&0xff));
    }

    private void Move(int angle, int speed) =>
        Position=ApplyMovementSpeed(OracleObjectPosition.FromPixels(Position),speed,angle).PrecisePosition;

    private void UpdateFloat()
    {
        _z += _zSpeed;
        if (--_floatCounter != 0)
            return;
        _floatCounter = 16;
        _zSpeed = -_zSpeed;
    }

    private void SetChildRespawnTimer() =>
        _childRespawnCounter = (_random.Next().Value & 3) * 60;

    private static Vector2 PackedPositionCenter(int packed) => new(
        (packed & 0x0f) * 16 + 8,
        (packed >> 4) * 16 + 8);
}

internal enum GiantGhiniBossBossState
{
    IntroWait,
    IntroFlicker,
    Moving,
    Charging
}

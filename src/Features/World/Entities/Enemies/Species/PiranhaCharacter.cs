namespace Oracles;

// object_code/common/enemies/piranha.s: enemyCode1e, fish_subid00.
internal sealed partial class PiranhaCharacter : EnemyCharacter, ITerrainShadowSource
{
    private const int UnderwaterZ = 2;
    private const int RisingLeft = 3, RisingRight = 5;
    private PiranhaBehaviorProfile _behavior = null!;
    private OracleRandom _random = null!;
    private EnemyTerrainMovement _movement = null!;
    private int _zFixed, _speedZ, _stunCounter;
    internal ImportedEnemyDefinition Record { get; private set; }
    internal PiranhaState State { get; private set; }
    internal int Counter { get; set; }
    internal int Angle { get; private set; }
    internal int Speed { get; private set; }
    internal int SpeedZ => _speedZ;
    internal int ZFixed { get => _zFixed; set => _zFixed = value; }
    internal int ZHigh => _zFixed >> 8;
    internal int AirMode => _behavior.AirMode;
    internal bool Stunned => _stunCounter != 0;
    internal int StunCounter => _stunCounter;
    internal override bool InitializationPending => State == PiranhaState.Uninitialized;
    internal override bool CollisionEnabled => Health > 0 && base.CollisionEnabled;
    internal override void ApplyBoomerangStun(int updates) => _stunCounter = updates;
    int? ITerrainShadowSource.TerrainShadowZHigh => State == PiranhaState.Leaping ? ZHigh : null;
    protected override Vector2 AnimationDrawOffset => base.AnimationDrawOffset + Vector2.Down * ZHigh;

    public override void _Draw()
    {
        base._Draw();
        // visible $c1 enables the puddle overlay on the launch update at Z=0.
        if (DrawsAnimation && State == PiranhaState.Leaping && !GaleCollisionDisabled &&
            GetGroundTerrainEffect(ZHigh) is { } terrain)
            DrawTexture(terrain.Texture, terrain.Offset + SourceOamDrawOffset);
    }

    internal void Initialize(ImportedEnemyDefinition record, OracleRoomData room, Vector2 position,
        OracleRandom random, PiranhaBehaviorProfile behavior)
    {
        Record = record;
        _behavior = behavior;
        _random = random;
        _movement = new(this, room);
        InitializeEnemy(position, EnemyCharacterConfiguration.FromImported(record), deferNativeInitialization: true);
        ConfigureSwordKnockback(room, EnemyKnockbackMotion.Terrain);
        Visible = false;
    }

    internal void InitializeState()
    {
        if (!InitializationPending) return;
        ConsumeNativeStandardInit(_random);
        Angle = ObjectAngle.Right;
        Visible = true;
        StartSwimming();
    }

    internal void UpdateFrame(int frameCounter, bool scentActive, ICollection<RoomEntitySpawn> spawns)
    {
        if (IsDead || BeginFrame()) return;
        if (InitializationPending) { InitializeState(); return; }
        if (Health == 0) { Finish(); return; }
        if (Stunned)
        {
            Position = EnemyStunMotion.Update(Position, (int)State, frameCounter, ref _stunCounter, ref _zFixed, ref _speedZ);
            if (ZHigh == 0) EnterWater(spawns);
            QueueRedraw();
            return;
        }
        if (State == PiranhaState.Swimming)
        {
            // scent freezes only the leap timer. A blocked swimmer turns without moving.
            if (!scentActive) Counter = (Counter - 1) & 0xff;
            if (!scentActive && Counter == 0)
            {
                State = PiranhaState.Leaping;
                _zFixed &= 0xff;
                _speedZ = _behavior.LeapSpeedZ;
                Speed = ObjectSpeed.Speedc0;
                spawns.Add(new EnemySplashSpawn(Position.Floor(), HazardType.Water));
                ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex;
                SetAnimation(Angle == ObjectAngle.Right ? RisingRight : RisingLeft);
            }
            else if (!TryMove())
            {
                Angle ^= ObjectAngle.HalfTurn;
                SetSwimAnimation();
            }
            return;
        }

        if (OracleObjectMath.UpdateSpeedZ(ref _zFixed, ref _speedZ, _behavior.Gravity))
            EnterWater(spawns);
        else
        {
            if (_speedZ == 0) SetAnimation(AnimationIndex + 1);
            TryMove(); // a blocked leap retains its direction.
        }
        QueueRedraw();
    }

    private void EnterWater(ICollection<RoomEntitySpawn> spawns)
    {
        StartSwimming();
        // objectCopyPosition includes the restored underwater zh.
        spawns.Add(new EnemySplashSpawn(Position.Floor(), HazardType.Water, ZHigh));
    }

    private void StartSwimming()
    {
        State = PiranhaState.Swimming;
        _zFixed = (UnderwaterZ << 8) | (_zFixed & 0xff);
        Speed = ObjectSpeed.Speed80;
        Counter = _behavior.SwimUpdates[_random.Next().Value & (_behavior.SwimUpdates.Length - 1)];
        ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex;
        SetSwimAnimation();
    }

    private void SetSwimAnimation() =>
        SetAnimation(Angle == ObjectAngle.Right ? _behavior.SwimRight : _behavior.SwimLeft);

    private bool IsWaterWall(Vector2I point) =>
        _movement.IsWaterWall(point, _behavior.FirstWaterTile, _behavior.WaterTileCount);

    private bool TryMove()
    {
        var direction = Angle == ObjectAngle.Right ? Vector2I.Right : Vector2I.Left;
        if (IsWaterWall((Vector2I)Position.Floor() + direction * OracleRoomData.MetatileSize)) return false;
        Position = ApplyMovementSpeed(OracleObjectPosition.FromPixels(Position), Speed, Angle).PrecisePosition;
        return true;
    }

    private protected override bool UpdateKnockback()
    {
        if (!HasActiveKnockback) return false;
        KnockbackCounter--;
        var walls = EnemyAdjacentWallResolver.Shared.Probe(Position, KnockbackAngle, IsWaterWall);
        _movement.MoveGivenAdjacentWalls(KnockbackAngle, ObjectSpeed.Speed200, walls);
        Speed = ObjectSpeed.Speedc0;
        return true;
    }

    internal void BeginSeedStatus(bool ember, int damage) =>
        _stunCounter = ApplySeedDamageStatus(ember, damage);

    internal void EnterGaleState()
    {
        State = PiranhaState.Gale;
        _stunCounter = 0;
    }
}

internal enum PiranhaState { Uninitialized, Gale = 5, Swimming = 8, Leaping }

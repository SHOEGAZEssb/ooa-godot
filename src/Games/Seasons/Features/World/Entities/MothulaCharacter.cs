namespace Oracles;

// ENEMY $7a, object_code/seasons/enemies/mothula.s
internal sealed partial class MothulaCharacter : EnemyCharacter
{
    internal const int BossRoom = 0x53;
    private const int BelowBoss = 0x43;
    private const int TargetTolerance = 4, AimDelay = 6, AccelerationDelay = 10, ShotDelay = 80,
        StartWait = 60, InitialTurn = 14, RestFrames = 120, FlashFrames = 90, AttackFrames = 30,
        LowHealth = 16, NormalPalette = 6, AttackPose = 8, DropGravity = 4;
    private readonly RoomEntityManager _world;
    private readonly PoisonMothData _data;
    private Vector2 _target;
    private int _turn, _angle, _turnIndex, _duration, _aim, _shotWait, _speed, _speedZ, _z, _counter, _counter2;
    private int _direction, _palette = NormalPalette;
    private bool _children, _dying, _deathReady;
    internal int State { get; private set; }
    internal int ZHigh => _z >> 8;
    internal override bool InitializationPending => State == 0;
    internal override bool CollisionEnabled => State >= 8 && Health > 0 && base.CollisionEnabled;
    internal override Texture2D CurrentDrawTexture => DrawsDamagePalette || _palette == NormalPalette
        ? base.CurrentDrawTexture : Animation.CurrentTextureForPalette(_palette);
    protected override Vector2 AnimationDrawOffset => base.AnimationDrawOffset + Vector2.Down * ZHigh;
    internal MothulaCharacter(ImportedEnemyDefinition record, Vector2 position, RoomEntityManager world, PoisonMothData data)
    {
        _world = world;
        _data = data;
        InitializeEnemy(position, EnemyCharacterConfiguration.FromImported(record), paletteOverrides:data.Palette,
            positionedOam:true, paletteVariants:[4,5], deferNativeInitialization:true);
        Visible = false;
        Name = "Mothula";
    }

    protected override void CompleteKnockbackDeath() => _deathReady = true;
    internal override bool TakeSwordHit(Vector2 origin, int damage) => TakeDeferredNoKnockbackHit(origin, damage);
    internal override bool TakeBurnHit(int damage) => TakeDeferredNoKnockbackHit(Position, damage);

    internal void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        // enemyCode7a dispatches JUST_HIT through normal AI, including
        // the last hit. ENEMYSTATUS_NO_HEALTH follows on the next visit.
        if (IsDead || BeginFrame(continueDuringHitAndKnockback: true) && !_deathReady) return;
        if (_deathReady)
        {
            _world.SaveData!.SetRoomFlag(4, BossRoom, OracleSaveData.RoomFlag80);
            _world.SaveData.SetRoomFlag(4, BelowBoss, OracleSaveData.RoomFlag80);
            _counter = AdvanceBossDeath(_world, SeasonsEnemyId.Mothula, ref _dying, _counter, spawns);
            return;
        }

        switch (State)
        {
            case 0:
                ConsumeNativeStandardInit(_world.Random);
                _world.RuntimeState.SetField("wEnemyIDToLoadExtraGfx", SeasonsEnemyId.Mothula);
                _world.InitializeBossRoom();
                if (!TrySpawnNativePart(new BossShadowSpawn(() => Position, () => ZHigh, () => !IsDead, 1, 8), spawns)) return;
                _z = ZAboveScreen(-Mathf.FloorToInt(_world.ToScreen(Vector2.Zero).Y), 16);
                State = 8;
                return;
            case 8:
                Visible = true;
                ZIndex = ObjectDrawPriority.FromVisible(0x81);
                if ((frame.Counter & 31) == 0) _world.OnSoundRequested(SoundId.SndAquamentusHover);
                int previousHeight = ZHigh;
                OracleObjectMath.UpdateSpeedZ(ref _z, ref _speedZ, DropGravity);
                if (ZHigh != previousHeight) QueueRedraw();
                if ((byte)ZHigh < 0xfe) break;
                State = 9;
                _counter = StartWait;
                TargetSide();
                _world.SetNativeActiveMusic(SoundId.MusBoss);
                _world.OnSoundRequested(SoundId.MusBoss);
                return;
            case 9:
                if (--_counter != 0) break;
                State = 10;
                _counter2 = AccelerationDelay;
                SpawnChildren(spawns);
                goto case 10;
            case 10:
                if (!Reached()) { Seek(); break; }
                State = 11;
                _counter = InitialTurn;
                _shotWait = ShotDelay;
                _duration = _data.Durations[_world.Random.Next().Value & 3];
                _angle = _turn == 1 ? 12 : 20;
                FaceHeading();
                goto case 11;
            case 11:
                if ((frame.Counter & 3) == 0 && --_duration == 0)
                {
                    State = 12;
                    _target = new((_world.Random.Next().Value & 1) != 0 ? 0x68 : 0x88, 0x50);
                    _speed = ObjectSpeed.Speed100;
                    _counter = 0;
                    break;
                }
                if (--_shotWait == 0)
                {
                    _shotWait = ShotDelay;
                    TrySpawnNativePart(new ZoraFireSpawn(Position.Floor(), PartId.GopongaProjectile, ZHigh: ZHigh, Angle: _angle), spawns);
                }
                if (--_counter2 == 0)
                {
                    _counter2 = AccelerationDelay;
                    _speed = Math.Min(ObjectSpeed.Speed300, _speed + ObjectSpeed.Speed40);
                }
                if (--_counter == 0)
                {
                    _angle = (_angle + _turn) & 31;
                    FaceHeading();
                    _counter = NextTurn();
                    if (_counter == 0) { _turnIndex = InitialTurn; _counter = NextTurn(); }
                }
                Move();
                break;
            case 12:
                if (!Reached()) { Seek(); break; }
                State = 13;
                RestartAnimation(0);
                return;
            case 13:
                State = 14;
                var roll = _world.Random.Next();
                _children = (roll.High & 8) != 0;
                _counter = RestFrames + (roll.Low & 0x40);
                break;
            case 14:
                if (--_counter == 0)
                {
                    State = 15;
                    _counter2 = AttackFrames;
                    _z = (-2 << 8) | (_z & 255);
                    _palette = NormalPalette;
                    if (_children) SpawnChildren(spawns);
                    else TrySpawnNativePart(new MothulaFlameSpawn(Position.Floor(), ZHigh, Health < LowHealth), spawns);
                    RestartAnimation(AttackPose);
                    return;
                }
                if (_counter < FlashFrames)
                {
                    _z = (_data.Heights[(_counter >> 1) & 7] - 256) * 256 + (_z & 255);
                    _palette = _data.Flags[(_children ? 2 : 0) + (_counter & 1)];
                    QueueRedraw();
                }
                break;
            case 15:
                if (--_counter2 != 0) break;
                State = 10;
                _counter2 = AccelerationDelay;
                TargetSide();
                return;
            default: throw new InvalidOperationException($"ENEMY $7a state ${State:x2}.");
        }
        AdvanceAnimation();
    }

    private void SpawnChildren(ICollection<RoomEntitySpawn> spawns) =>
        TrySpawnNativeEnemy(new MothulaChildSpawn(Position.Floor(), ZHigh, Health < LowHealth), spawns);

    private int NextTurn()
    {
        int index = _turnIndex++;
        return (_data.Turns[index >> 1] >> ((index & 1) == 0 ? 4 : 0)) & 15;
    }
    private void TargetSide()
    {
        _turn = (_world.Random.Next().Value & 1) == 0 ? -1 : 1;
        _target = new(_turn == 1 ? 0xba : 0x36, 0x32);
        _angle = _turnIndex = 0;
        _speed = ObjectSpeed.Speed100;
        _aim = AimDelay;
        FaceHeading();
    }
    private void FaceHeading()
    {
        // mothula_updateAnimation compares Enemy.direction. The rest and
        // attack poses change the animation without changing that byte.
        int direction = ((_angle + 2) & 31) >> 2;
        if (direction == _direction) return;
        _direction = direction;
        RestartAnimation(direction);
    }
    private bool Reached() => Math.Abs(Position.Floor().X - _target.X) <= TargetTolerance &&
        Math.Abs(Position.Floor().Y - _target.Y) <= TargetTolerance;
    private void Seek()
    {
        if (--_aim == 0)
        {
            _aim = AimDelay;
            _angle = OracleObjectMath.NudgeAngleTowards(_angle, OracleObjectMovement.Shared.RelativeAngle(Position, _target));
            FaceHeading();
        }
        Move();
    }
    private void Move() => Position = ApplyMovementSpeed(OracleObjectPosition.FromPixels(Position), _speed, _angle).PrecisePosition;
}

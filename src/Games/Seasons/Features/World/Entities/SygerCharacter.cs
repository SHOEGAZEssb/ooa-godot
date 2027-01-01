namespace Oracles;

// ENEMY $74. The body drives movement and death. Only the exposed tail transfers damage.
internal sealed partial class SygerCharacter : EnemyCharacter
{
    internal const int Body = 1, Tail = 2, BodyMode = 0x5b, TailMode = 0x44;
    private const int ShadowOffsetY = 8, EntryGravity = 0x18;
    private readonly RoomEntityManager _world;
    private readonly EnemyTerrainMovement _motion;
    private readonly SygerCharacter? _body;
    private readonly UnicornsCaveData _data = UnicornsCaveData.Shared;
    private int _wait, _count, _angle, _speed, _z, _speedZ, _pattern, _step, _index;
    private bool _dying;
    private byte[] _route = [];
    private Vector2 _target, _center, _offset;
    internal int State { get; private set; }
    internal int ZHigh => _z >> 8;
    internal int ZFixed => _z;
    internal int SpeedZ => _speedZ;
    internal int Substate => _step;
    internal int Counter1 => _wait;
    internal int Counter2 => _count;
    internal int Pattern => _pattern;
    internal bool IsBody => _body == null;
    internal override bool InitializationPending => State == 0;
    internal override bool CollisionEnabled => Visible && !_dying && Health > 0 && base.CollisionEnabled;
    protected override Vector2 AnimationDrawOffset => base.AnimationDrawOffset + Vector2.Down * ZHigh;
    public override Rect2 CollisionBounds => IsBody ? new(Position.Floor() - Vector2.One * 9, Vector2.One * 18)
        : new(Position.Floor() - new Vector2(8, 3), new Vector2(16, 6));

    private SygerCharacter(RoomEntityManager world, OracleRoomData room, Vector2 position, SygerCharacter? body = null)
    {
        _world = world;
        _motion = new(this, room);
        _body = body;
        var definition = EnemyDefinitionDatabase.For(world.AssetRoot).Get(SeasonsEnemyId.Syger);
        InitializeEnemy(position, EnemyCharacterConfiguration.FromImported(definition), positionedOam: true, deferNativeInitialization: true);
        ZIndex = ObjectDrawPriority.BehindLinkZIndex;
        Visible = false;
    }

    internal static MultipartBossSpawner Spawner(Vector2 position, RoomEntityManager world, OracleRoomData room,
        EnemyCombatSourceDescriptor source) => new(world, source, 2, enabled =>
    {
        var body = new SygerCharacter(world, room, position);
        world.TryAllocateEnemy(_ => new SygerRoomEntity(body, source with { SubId = Body, CollisionMode = BodyMode }, world));
        world.TryAllocateEnemy(_ => new SygerRoomEntity(new(world, room, Vector2.Zero, body),
            source with { SubId = Tail, ObjectFlags = EnemyCombatSourceDescriptor.Uncounted }, world));
    });

    internal override bool TakeSwordHit(Vector2 origin, int damage) => !IsBody && TakeDeferredNoKnockbackHit(origin, damage);
    internal override bool TakeBurnHit(int damage) => false;
    protected override void CompleteKnockbackDeath() { }

    internal void Update(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        int previousHeight = ZHigh;
        UpdateState(frame, spawns);
        if (ZHigh != previousHeight) QueueRedraw();
    }

    private void UpdateState(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (State == 0)
        {
            ConsumeNativeStandardInit(_world.Random);
            State = 8;
            return;
        }
        if (_body != null)
        {
            if (_body.IsDead) { Finish(); return; }
            if (NativeHitPending)
            {
                _body.InvincibilityCounter = InvincibilityCounter;
                if (_body.State == 9) _body._wait = 28;
                _body.Health = Health;
            }
            BeginFrame(continueDuringHitAndKnockback: true);
            // the tail remains exposed through JUST_HIT. The body's death pass
            // switches it to state $0a, then $0b copies the body's flashing visibility.
            if (_body._dying)
            {
                if (State == 9 && !Visible) { Finish(); return; }
                State = 11;
                Visible = _body.Visible;
                return;
            }
            if (State == 8) { State++; SetAnimation(4); return; }
            AdvanceAnimation();
            if (_body.AnimationIndex != 0) { Visible = false; return; }
            if (!Visible)
            {
                int side = (_world.Random.Next().Value & 1) * 3;
                var offsets = _data.Values("table_559c", 6);
                _offset = new((sbyte)offsets[side + 1], (sbyte)offsets[side]);
                SetAnimation(offsets[side + 2]);
            }
            Visible = true;
            Position = _body.Position.Floor() + _offset;
            _z = _body._z;
            return;
        }
        if (Health == 0)
        {
            AdvanceInvincibilityCounter();
            if (!_dying) _world.OnSoundRequested(SoundId.SndTimewarpInitiated);
            _wait = AdvanceBossDeath(_world, SeasonsEnemyId.Syger, ref _dying, _wait, spawns, ZHigh);
            return;
        }
        if (BeginFrame(continueDuringHitAndKnockback: true)) return;
        Vector2 link = frame.EnemyTarget ?? frame.Player.Position;
        switch (State)
        {
            case 8:
                if (_step == 0)
                {
                    if (!TrySpawnNativePart(new BossShadowSpawn(this, () => ZHigh, () => !IsDead, 1, ShadowOffsetY), spawns)) return;
                    Visible = true;
                    _z = ZAboveScreen(-Mathf.FloorToInt(_world.ToScreen(Vector2.Zero).Y), ShadowOffsetY);
                    SetAnimation(2);
                    _step++;
                    return;
                }
                if (_step == 1)
                {
                    if (OracleObjectMath.UpdateSpeedZ(ref _z, ref _speedZ, EntryGravity))
                    {
                        _world.OnSoundRequested(SoundId.SndEnemyJump);
                        if (OracleObjectMath.NegateAndHalveSpeedZ(ref _speedZ))
                        {
                            _step++;
                            _wait = 90;
                            SetAnimation(0);
                            _world.SetNativeActiveMusic(SoundId.MusMiniboss);
                            _world.OnSoundRequested(SoundId.MusMiniboss);
                        }
                    }
                }
                else
                {
                    if (--_wait == 70) _world.OnSoundRequested(SoundId.SndTimewarpInitiated);
                    if (_wait == 0) BeginPattern();
                }
                AdvanceAnimation();
                return;
            case 9:
                if (--_wait == 0)
                {
                    State++;
                    _wait = _count;
                    if (_count != 1) { _speed = ObjectSpeed.Speed300; _count = 2; SetAnimation(2); }
                }
                else if (_wait < 150)
                {
                    if ((frame.Counter & 63) == 0) _angle = _world.Random.Next().Value & 31;
                    _motion.MoveBouncingOffWallsAndHoles(ref _angle, _speed);
                }
                AdvanceAnimation();
                return;
            case 10:
                if (--_wait == 0) { BeginPattern(); return; }
                if (!OracleObjectMath.UpdateSpeedZ(ref _z, ref _speedZ, 18)) MoveTo(_data.SygerJumpTarget);
                else
                {
                    _world.OnSoundRequested(SoundId.SndEnemyJump);
                    if (--_count == 0) BeginPattern();
                    else { _wait = 240; _speedZ = -0x1c0; }
                }
                AdvanceAnimation();
                return;
        }

        if (_pattern == 2) { Charge(link, frame.Counter); return; }
        if ((frame.Counter & 7) == 0) _world.OnSoundRequested(SoundId.SndCutGrass);
        if (_step == 0)
        {
            _step = 1;
            _wait = _pattern == 0 ? 30 : 15;
            SetAnimation(3);
        }
        if (_step == 1)
        {
            if (--_wait != 0) { Spin(); return; }
            _step++;
            if (_pattern == 0)
            {
                _wait = 120;
                _count = 2;
                _speed = ObjectSpeed.Speed1c0;
                _angle = Toward(link);
            }
            else
            {
                _route = (_world.Random.Next().Value & 1) == 0 ? _data.Values("table_55af", 16) : _data.Values("table_55bf", 20);
                _speed = ObjectSpeed.Speed300;
                _angle = _route[0];
                _index = 2;
                _wait = _route[_index++];
            }
            AdvanceAnimation();
            return;
        }
        if (--_wait == 0)
        {
            if (_pattern == 0)
            {
                if (--_count == 0) { Rest(); return; }
                _wait = 45;
                _angle = Toward(link);
                AdvanceAnimation();
                return;
            }
            _wait = _route[_index++];
            if (_wait == 0xff) { Rest(); return; }
            _angle = (_angle + _route[1]) & 31;
        }
        Position = _center;
        _motion.MoveBouncingOffWallsAndHoles(ref _angle, _speed);
        _center = Position;
        Spin();
    }

    private void BeginPattern()
    {
        State = 11;
        _step = 0;
        _center = Position;
    }

    private int Toward(Vector2 target) => OracleObjectMovement.Shared.RelativeAngle(Position.Floor(), target.Floor());
    private void MoveTo(Vector2 target)
    {
        // seasonsFunc_0e_5523 snaps only the high bytes inside a five-pixel square.
        Vector2 delta = (Position.Floor() - target).Abs();
        if (delta.X <= 2 && delta.Y <= 2) Position += target - Position.Floor();
        else
        {
            _angle = Toward(target);
            Position = ApplyMovementSpeed(OracleObjectPosition.FromPixels(Position), _speed, _angle).PrecisePosition;
        }
    }

    private void Spin()
    {
        AdvanceAnimation();
        var offsets = _data.Values("table_5594", 8);
        Position = _center + new Vector2((sbyte)offsets[AnimationParameter + 1], (sbyte)offsets[AnimationParameter]);
    }

    private void Rest()
    {
        if (_pattern != 2) Position = _center;
        var roll = _world.Random.Next();
        _angle = roll.High & 31;
        _speed = ObjectSpeed.Speed80;
        _pattern = _data.Values("table_55a2", 6)[_pattern * 2 + (roll.Low & 1)];
        State = 9;
        _step = 0;
        _wait = _pattern == 1 ? 120 : 180;
        _count = _pattern == 1 ? 240 : 1;
        if (_pattern == 1) _speedZ = -0x1e0;
        SetAnimation(0);
    }

    private void Charge(Vector2 link, int frame)
    {
        switch (_step)
        {
            case 0:
                _wait = 60;
                _count = 4;
                _step++;
                return;
            case 1:
                _speedZ = -0x180;
                if (--_count == 0) { _step = 5; return; }
                _speed = 0x64;
                _target = new(Math.Clamp(Mathf.Floor(link.X), 24, 216), _data.Values("table_55a8", 3)[_count - 1]);
                SetAnimation((_count & 1) + 1);
                _step++;
                return;
            case 2:
                if (!OracleObjectMath.UpdateSpeedZ(ref _z, ref _speedZ, 18)) MoveTo(_target);
                else
                {
                    _angle = (_count & 1) << 4;
                    _world.OnSoundRequested(SoundId.SndEnemyJump);
                    _step++;
                    _wait = 30;
                }
                break;
            case 3:
                if (--_wait == 0) { _step++; _world.OnSoundRequested(SoundId.SndBeam2); }
                else if (_wait < 20)
                {
                    AdvanceAnimation();
                    if ((frame & 7) == 0) _world.OnSoundRequested(SoundId.SndSwordSpin);
                }
                break;
            case 4:
                if (!_motion.MoveAtAngle(_angle, _speed, false) || !_motion.MoveAtAngle(_angle, _speed, false)) _step = 1;
                break;
            case 5:
                if (OracleObjectMath.UpdateSpeedZ(ref _z, ref _speedZ, 18)) { _world.OnSoundRequested(SoundId.SndEnemyJump); Rest(); }
                break;
        }
        AdvanceAnimation();
    }
}

internal sealed class SygerRoomEntity(SygerCharacter actor, EnemyCombatSourceDescriptor source, RoomEntityManager world)
    : DungeonBossRoomEntity<SygerCharacter>(actor, source, world, () => actor.ZHigh, actor.IsBody, definitionSubId: 0)
{
    public override int DimitriCollisionMode => Entity.IsBody ? SygerCharacter.BodyMode : SygerCharacter.TailMode;
    public override void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Entity.Update(frame, spawns);
}

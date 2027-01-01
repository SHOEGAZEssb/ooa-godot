namespace Oracles;

// ENEMY $7c shares the room count between a spike ball ($01) and the eye ($02).
internal sealed partial class DigdoggerCharacter : EnemyCharacter
{
    internal const int Ball = 1, Eye = 2;
    private const int HitSpeed = ObjectSpeed.Speed180, HitsPerSplit = 4;
    private const int DiveExitThreshold = 0xb0, DiveClearancePixels = 16;
    private readonly RoomEntityManager _world;
    private readonly EnemyTerrainMovement _motion;
    private readonly OracleRoomData _room;
    private readonly EnemyCombatSourceDescriptor _source;
    private readonly UnicornsCaveData _data = UnicornsCaveData.Shared;
    private readonly List<DigdoggerCharacter> _children = [];
    private DigdoggerCharacter? _eye, _ball, _merge;
    private int _z, _speedZ, _speed, _angle, _wait, _count, _hits = HitsPerSplit, _remaining = 6;
    private bool _dying, _childDead, _collidable;
    internal int State { get; private set; }
    internal int ZHigh => _z >> 8;
    internal int ZFixed => _z;
    internal int Kind => _source.Id == SeasonsEnemyId.MiniDigdogger ? 0 : _source.SubId;
    internal override bool InitializationPending => State == 0;
    internal override bool CollisionEnabled => _collidable && !_dying && base.CollisionEnabled;
    protected override Vector2 AnimationDrawOffset => base.AnimationDrawOffset + Vector2.Down * ZHigh;
    protected override void CompleteKnockbackDeath() => _childDead = true;
    internal override bool TakeSwordHit(Vector2 origin, int damage) => Kind == 0 && TakeDeferredNoKnockbackHit(origin, damage);
    internal override bool TakeBurnHit(int damage) => false;

    private DigdoggerCharacter(RoomEntityManager world, OracleRoomData room, Vector2 position, EnemyCombatSourceDescriptor source)
    {
        _world = world;
        _room = room;
        _source = source;
        _motion = new(this, room);
        var definition = EnemyDefinitionDatabase.For(world.AssetRoot).Get(source.Id, Kind);
        InitializeEnemy(position, EnemyCharacterConfiguration.FromImported(definition),
            paletteOverrides: _data.DigdoggerPalettes, positionedOam: true, deferNativeInitialization: true);
        if (Kind == Eye) ConfigureSwordKnockback(room, EnemyKnockbackMotion.Terrain, nativeSpeed: () => _speed);
        ZIndex = ObjectDrawPriority.BehindLinkZIndex;
        Visible = false;
    }

    internal static MultipartBossSpawner Spawner(Vector2 position, RoomEntityManager world, OracleRoomData room,
        EnemyCombatSourceDescriptor source) => new(world, source, 2, enabled =>
    {
        var spike = UnicornsCaveData.Shared.SpikeBall;
        var ball = new DigdoggerCharacter(world, room, spike.Position, source with
            { SubId = Ball, ObjectFlags = EnemyCombatSourceDescriptor.Uncounted }) { _z = spike.ZFixed };
        var eye = new DigdoggerCharacter(world, room, position, source with { SubId = Eye });
        eye._ball = ball;
        ball._eye = eye;
        world.TryAllocateEnemy(_ => new DigdoggerRoomEntity(ball, ball._source, world));
        world.TryAllocateEnemy(_ => new DigdoggerRoomEntity(eye, eye._source, world), enabled);
    }, nativePosition: position, deleteOnNextVisit: true)
    {
        // enemyCode7c shows the parent at state zero. The eye takes over on parent deletion.
        Position = position,
        ZIndex = ObjectDrawPriority.BehindLinkZIndex,
        Visible = false,
        InitialFrame = ParentFrame(source)
    };

    private static OamFrame ParentFrame(EnemyCombatSourceDescriptor source)
    {
        var record = EnemyDefinitionDatabase.For(source.AssetRoot).Get(source.Id, source.SubId);
        var config = EnemyCharacterConfiguration.FromImported(record);
        var frame = OracleGraphicsCache.GetAnimationDefinition(config.Animations[0]).Frames[0];
        return new OamFrameSource(config.Source, frame.EncodedOam, config.TileBase,
            config.SourceGrayscaleInverted, 0, CompositionMode.Positioned)
            .Compose(config.Palette, paletteOverrides: UnicornsCaveData.Shared.DigdoggerPalettes);
    }

    internal void Update(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (IsDead) return;
        if (State == 0)
        {
            ConsumeNativeStandardInit(_world.Random);
            State = 8;
            Visible = _collidable = true;
            if (Kind == Ball) SetAnimation(8);
            if (Kind == 0)
            {
                var roll = _world.Random.Next();
                _angle = roll.Low & ObjectAngle.Mask;
                _count = _data.Values("enemyCode55@seasonsTable_0d_7462", 2)[roll.High & 1];
                _speedZ = -0x180;
                _speed = ObjectSpeed.Speed140;
                FaceMovement();
            }
            return;
        }
        if (Kind == Eye && _remaining == 0)
        {
            if (!_dying) { SetAnimation(9); _ball!.Health = 0; }
            _wait = AdvanceBossDeath(_world, SeasonsEnemyId.Digdogger, ref _dying, _wait, spawns);
            return;
        }
        if (Kind == Eye && HasActiveKnockback) AdvanceAnimation();
        if (!_childDead && BeginFrame(continueDuringJustHit: true) && !_childDead) return;
        int previousHeight = ZHigh;
        if (Kind == Ball) UpdateBall(frame, spawns);
        else if (Kind == Eye) UpdateEye(frame, spawns);
        else UpdateMini(frame, spawns);
        // the eye, spike ball and minis can move vertically without changing OAM.
        if (ZHigh != previousHeight) QueueRedraw();
    }

    private int Toward(Vector2 target) => OracleObjectMovement.Shared.RelativeAngle(Position.Floor(), target.Floor());
    private bool Fall(int gravity) => OracleObjectMath.UpdateSpeedZ(ref _z, ref _speedZ, gravity);

    private void UpdateBall(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        int magnet = _world.RuntimeState.ReadField("wMagnetGloveState");
        bool pull = (magnet & Player.MagnetSouth) != 0;
        var target = frame.EnemyTarget ?? frame.Player.Position;
        int direction = Toward(target) ^ (pull ? 0 : ObjectAngle.HalfTurn);
        bool held = Health != 0 && magnet != 0 &&
            (!pull || !OracleObjectMath.TryObjectDirectionWithinDistance(Position, target, 12, out _));
        var eye = _eye!;
        ZIndex = ObjectDrawPriority.FromVisible(Position.Y < eye.Position.Y ? 0x83 : 0x82);
        switch (State)
        {
            case 8:
                if (eye.State < 9 || !pull || !TrySpawnNativePart(new BossShadowSpawn(this, () => ZHigh, () => !IsDead, 0, 8), spawns)) return;
                _speed = ObjectSpeed.Speed100;
                _angle = direction;
                State++;
                return;
            case 9:
                if (Fall(0x10)) { State++; _z = -0x100; }
                else Position = ApplyMovementSpeed(OracleObjectPosition.FromPixels(Position), _speed, _angle).PrecisePosition;
                return;
            case 10:
                // the released ball coasts to a stop before its death puff.
                if (Health == 0)
                {
                    _world.TryCreatePuzzlePuff(Position.Floor(), ZHigh);
                    Finish();
                    return;
                }
                if (held) { State++; _angle = direction; _speed = ObjectSpeed.Speed200; _wait = 0; }
                return;
            case 11:
                if (!held) State++;
                else
                {
                    _wait = Math.Min(40, _wait + 1);
                    if ((frame.Counter & 3) == 0)
                        _angle = ((_angle - direction + 2) & 31) < 5 ? direction : OracleObjectMath.NudgeAngleTowards(_angle, direction);
                    MoveBall();
                }
                break;
            case 12:
                if (_wait == 0 || --_wait == 0) { State = 10; _speed = 0; return; }
                if (held) { State = 11; _angle = direction; _speed = ObjectSpeed.Speed200; _wait = 0; return; }
                MoveBall();
                break;
        }
        if (_speed < HitSpeed || eye.InvincibilityCounter != 0 || !eye.CollisionEnabled || eye.ZHigh < -10 ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(CollisionBounds, eye.CollisionBounds)) return;
        eye._hits--;
        eye.KnockbackAngle = Toward(eye.Position);
        eye.State = 16;
        _world.OnSoundRequested(SoundId.SndBossDamage);
    }

    private void MoveBall()
    {
        _speed = _data.Values("table_7751", 6)[_wait >> 3];
        _motion.MoveAtAngle(_angle, _speed, false);
    }

    private void UpdateEye(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        Vector2 link = frame.Player.Position;
        switch (State)
        {
            case 8:
                if (_world.BossEntrySignal != 0 || !TrySpawnNativePart(new BossShadowSpawn(this, () => ZHigh, () => !IsDead, 2, 8), spawns)) return;
                _world.SetNativeActiveMusic(SoundId.MusBoss);
                _world.OnSoundRequested(SoundId.MusBoss);
                State++;
                _wait = 1;
                return;
            case 9:
                if (--_wait != 0) { AdvanceAnimation(); return; }
                _count = 6;
                _wait = 1;
                _speed = _data.Values("enemyCode7c@subid2@table_74ed", 6)[_remaining - 1];
                State++;
                return;
            case 10:
                if (--_wait != 0) return;
                _speedZ = -0x180;
                int turn = _data.Values("enemyCode7c@subid2@table_7524", 4)[_world.Random.Next().Value & 3];
                _angle = (((Toward(link) + 2) & 0x1c) + turn) & 31;
                _world.OnSoundRequested(SoundId.SndPoof);
                SetAnimation(4);
                ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex;
                State++;
                return;
            case 11:
                if (!Fall(12)) { _motion.MoveBouncingOffWallsAndHoles(ref _angle, _speed); return; }
                ZIndex = ObjectDrawPriority.BehindLinkZIndex;
                _world.OnSoundRequested(SoundId.SndScentSeed);
                State = --_count == 0 ? 12 : 10;
                _wait = _count == 0 ? 12 : 16;
                SetAnimation(_count == 0 ? 2 : 1);
                return;
            case 12:
                if (--_wait == 4) SetAnimation(0);
                if (_wait != 0) return;
                _speedZ = -0x400;
                _speed = ObjectSpeed.Speed140;
                _angle = Toward(link);
                ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex;
                SetAnimation(3);
                _world.OnSoundRequested(SoundId.SndPoof);
                State++;
                return;
            case 13:
                Fall(16);
                // state $0d tests the unsigned screen Y byte after adding zh.
                if (unchecked((byte)(Mathf.FloorToInt(SourceScreenPosition.Y) + ZHigh)) < DiveExitThreshold)
                {
                    if (_speedZ == 0)
                    {
                        _speedZ = 0x200;
                        _speed = ObjectSpeed.Speed80;
                        SetAnimation(4);
                    }
                    if ((frame.Counter & 3) == 0) _angle = OracleObjectMath.NudgeAngleTowards(_angle, Toward(link));
                    _motion.MoveBouncingOffWallsAndHoles(ref _angle, _speed);
                    return;
                }
                _collidable = Visible = false;
                _wait = 60;
                _z &= 0xff;
                var drop = _data.Values("enemyCode7c@subid2@table_75b7", 12);
                _speedZ = drop[(_remaining - 1) * 2] << 8;
                _count = drop[_remaining * 2 - 1];
                State++;
                return;
            case 14:
                if (--_wait == _count) Position = (link / 16).Floor() * 16 + Vector2.One * 8;
                if (_wait < _count && _wait != 0)
                    _z = ZAboveScreen(-(int)_world.ToScreen(Vector2.Zero).Y, DiveClearancePixels, _z);
                if (_wait != 0) return;
                _collidable = Visible = true;
                ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex;
                State++;
                return;
            case 15:
                if (!Fall(32)) return;
                ZIndex = ObjectDrawPriority.BehindLinkZIndex;
                _world.OnSoundRequested(SoundId.SndScentSeed);
                Recover(119);
                return;
            case 16:
                State++;
                _wait = 30;
                _collidable = false;
                _z = 0;
                InvincibilityCounter = 45;
                // the status tail also decrements the newly installed timer on the impact visit.
                AdvanceInvincibilityCounter();
                KnockbackCounter = 18;
                SetAnimation(5);
                return;
            case 17:
                if (--_wait != 0) { AdvanceAnimation(); return; }
                if (_hits != 0) { Recover(105); return; }
                if (!_world.CanAllocateEnemies(_remaining)) { _wait = 1; return; }
                _children.Clear();
                for (int i = 0; i < _remaining; i++)
                {
                    var mini = new DigdoggerCharacter(_world, _room, Position.Floor(), _source with
                    {
                        Id = SeasonsEnemyId.MiniDigdogger, SubId = 1, ObjectFlags = EnemyCombatSourceDescriptor.Uncounted,
                        CollisionMode = ObjectCollisionDatabase.For(_world.AssetRoot).EnemyMode(SeasonsEnemyId.MiniDigdogger)
                    }) { _eye = this, _ball = _ball };
                    _world.TryAllocateEnemy(_ => new DigdoggerRoomEntity(mini, mini._source, _world));
                    _children.Add(mini);
                }
                Visible = false;
                State++;
                _wait = 160;
                return;
            case 18:
                if ((frame.Counter & 3) != 0 || --_wait != 0) return;
                // func_76e4 scans the reverse allocation list. The last lethal
                // collision may still be waiting for the mini's death update.
                var leader = _children.LastOrDefault(c => !c.IsDead && !c._childDead);
                if (leader == null) { _wait = 1; return; }
                Position = leader.Position.Floor();
                foreach (var child in _children) child._merge = leader;
                _wait = 25;
                State++;
                Visible = true;
                ZIndex = ObjectDrawPriority.BehindLinkZIndex;
                SetAnimation(6);
                return;
            case 19:
                if (_wait > 0 && --_wait == 0) SetAnimation(7);
                if (_children.Any(c => !c.IsDead && !c._childDead)) return;
                _world.OnSoundRequested(SoundId.SndTransform);
                _hits = HitsPerSplit;
                Recover(105);
                return;
        }
    }

    private void Recover(int wait)
    {
        State = 9;
        _wait = wait;
        _collidable = true;
        SetAnimation(0);
    }

    private void FaceMovement() => SetAnimation(((_angle + 4) & 0x18) >> 3);

    private void UpdateMini(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (_childDead)
        {
            if (_wait == 0)
            {
                _collidable = false;
                _world.OnSoundRequested(SoundId.SndUnknown4);
                if (--_eye!._remaining == 0)
                {
                    // objectCopyPosition only replaces the high bytes.
                    _eye.Position += Position.Floor() - _eye.Position.Floor();
                    _eye.Health = 0;
                    Finish();
                    return;
                }
                SetAnimation(4);
                _wait = 30;
            }
            if (--_wait == 0)
            {
                spawns.Add(new EnemyDeathPuffSpawn(Position, EnemyId: SeasonsEnemyId.MiniDigdogger,
                    ZHigh: ZHigh, SourceEnemy: this));
                Finish();
            }
            return;
        }
        if (State is 9 or 10 && _ball!._speed >= ObjectSpeed.Speed80 &&
            OracleObjectMath.ObjectContainsPoint(Position, _ball.Position, 11, 11))
        {
            Health = 0;
            _childDead = true;
            return;
        }
        if (State is 8 or 9 && Fall(State == 8 ? 14 : 15))
        {
            if (State++ == 8) _speedZ = -0x100;
            else _speed = _count;
            return;
        }
        // enemyCode55 state $0a advances the new facing on the turn update.
        bool advanceWalk = State == 10;
        if (advanceWalk)
        {
            if ((frame.Counter & 7) == 0) _world.OnSoundRequested(SoundId.SndLand);
            if (_merge != null)
            {
                if (_merge == this) { Finish(); return; }
                _speedZ = -0x340;
                _speed = ObjectSpeed.Speed100;
                State++;
                _world.OnSoundRequested(SoundId.SndFallInHole);
            }
        }
        if (State == 11)
        {
            Fall(16);
            if (Position.DistanceTo(_eye!.Position) < 3 && ZHigh == 0) { Finish(); return; }
            _angle = Toward(_eye.Position);
        }
        _motion.MoveBouncingOffWallsAndHoles(ref _angle, _speed);
        FaceMovement();
        if (advanceWalk) AdvanceAnimation();
    }
}

internal sealed class DigdoggerRoomEntity(DigdoggerCharacter actor, EnemyCombatSourceDescriptor source, RoomEntityManager world)
    : DungeonBossRoomEntity<DigdoggerCharacter>(actor, source, world, () => actor.ZHigh, actor.Kind == DigdoggerCharacter.Eye, actor.Kind)
{
    public override void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Entity.Update(frame, spawns);

    public override void HandleLinkContact(Player player)
    {
        var data = ObjectCollisionDatabase.For(AssetRoot);
        int effect = data.Effect(DimitriCollisionMode, ItemCollisionType.Link);
        HandleNativeLinkContact(player, EnemyDefinitionDatabase.For(AssetRoot).Get(DimitriCollisionType, Entity.Kind).DamageQuarters, effect);
    }
}

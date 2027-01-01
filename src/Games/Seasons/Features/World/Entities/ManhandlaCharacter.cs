namespace Oracles;

// ENEMY $7d. The counted body owns the remaining heads and boss teardown;
// each head and the core are independently scheduled physical enemies.
internal sealed partial class ManhandlaCharacter : EnemyCharacter
{
    internal const int Body = 1, Core = 2;
    private const int BodyInvulnerable = 0x61, BodyVulnerable = 0x4c, HeadClosed = 0x0a, HeadOpen = 0x62, CoreMode = 0x63;
    private readonly RoomEntityManager _world;
    private readonly OracleRoomData _room;
    private readonly EnemyTerrainMovement _motion;
    private readonly ManhandlaCharacter? _body;
    private readonly ManhandlaData _data = ManhandlaData.Shared;
    private int _counter, _angle, _speed, _heads = 4, _turn = -1, _shock, _collisionKind;
    private bool _collision, _dying;
    internal int SubId { get; }
    internal int State { get; private set; }
    internal int Mode { get; private set; }
    internal int RemainingHeads => _heads;
    internal int Counter => _counter;
    internal bool DiedWithPuff { get; private set; }
    internal int CollisionType => IsBody && State == 14 ? 0x29 : SeasonsEnemyId.Manhandla;
    internal int ZHigh => SubId == Core && State == 10 ? -7 : 0;
    protected override Vector2 AnimationDrawOffset => base.AnimationDrawOffset + Vector2.Down * ZHigh;
    internal bool IsBody => SubId == Body;
    internal override bool InitializationPending => State == 0;
    internal override bool NativeCollisionEnabled => _collision && base.NativeCollisionEnabled;
    internal override bool CollisionEnabled => NativeCollisionEnabled && Visible && !_dying;
    protected override void CompleteKnockbackDeath() { }
    internal override bool TakeBurnHit(int damage) => false;

    private ManhandlaCharacter(RoomEntityManager world, OracleRoomData room, Vector2 position, int subId,
        ManhandlaCharacter? body = null)
    {
        _world = world;
        _room = room;
        _motion = new(this, room);
        _body = body;
        SubId = subId;
        var definition = EnemyDefinitionDatabase.For(world.AssetRoot).Get(SeasonsEnemyId.Manhandla, subId);
        InitializeEnemy(position, EnemyCharacterConfiguration.FromImported(definition),
            paletteOverrides: _data.Palettes, positionedOam: true, deferNativeInitialization: true);
        Visible = false;
    }

    internal static MultipartBossSpawner Spawner(Vector2 position, RoomEntityManager world, OracleRoomData room,
        EnemyCombatSourceDescriptor source) => new(world, source, 6, enabled =>
    {
        var body = new ManhandlaCharacter(world, room, position, Body);
        world.TryAllocateEnemy(_ => new ManhandlaRoomEntity(body, source with { SubId = Body }, world), enabled);
        for (int sub = Core; sub <= 6; sub++)
        {
            var child = new ManhandlaCharacter(world, room, sub == Core ? position : position + ManhandlaData.Shared.ChildOffset(sub, 0), sub, body);
            world.TryAllocateEnemy(_ => new ManhandlaRoomEntity(child,
                source with { SubId = child.SubId, ObjectFlags = EnemyCombatSourceDescriptor.Uncounted }, world));
        }
    }, allocateOnInitialize: true, nativePosition: position);

    internal override bool TakeSwordHit(Vector2 origin, int damage) => TakeSpeciesNoKnockbackHit(origin, damage, ref _collision);
    internal override bool TakeDeferredNoKnockbackHit(Vector2 origin, int damage) => TakeSwordHit(origin, damage);
    internal void RecordCollision(int kind) => _collisionKind = kind;
    internal void Shock()
    {
        _collisionKind = 0x20;
        _collision = false;
        DeferNativeHitStatus();
    }

    internal void Update(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (State == 0)
        {
            ConsumeNativeStandardInit(_world.Random);
            State = 8;
            RestartAnimation(_data.InitialAnimation(SubId));
            _speed = 0x0a;
            _collision = true;
            if (IsBody) { Visible = true; Mode = BodyInvulnerable; }
            else if (SubId == Core) { Visible = false; Mode = BodyInvulnerable; }
            else { Mode = HeadClosed; ResetHeadWait(); Visible = true; }
            ZIndex = ObjectDrawPriority.FromVisible(SubId is 4 or 5 ? 0x82 : 0x83);
            return;
        }
        bool hit = NativeHitPending;
        AdvanceInvincibilityCounter();
        ConsumeNativeHitStatus();
        if (hit && IsBody)
        {
            Health = 0x40;
            if (_collisionKind == 0x20) _shock = 0x3c;
            if (_heads == 0 && _collisionKind == 0x16)
            {
                int animation = Math.Min(3, AnimationIndex + 1);
                State = animation == 3 ? 14 : 13;
                _counter = animation == 3 ? 180 : 60;
                RestartAnimation(animation);
                ZIndex = ObjectDrawPriority.FromVisible(0x81);
            }
        }
        else if (hit && SubId >= 3 && Health == 0)
        {
            if (--_body!._heads == 0)
            {
                _body.State = 11;
                _body._speed = 0x50;
                _body.Mode = BodyVulnerable;
            }
            else _body._speed += 0x14;
        }

        if (!hit && Health == 0)
        {
            if (IsBody) { _counter = AdvanceBossDeath(_world, SeasonsEnemyId.Manhandla, ref _dying, _counter, spawns); return; }
            if (SubId == Core) _body!.Health = 0;
            DiedWithPuff = true;
            Finish();
            return;
        }
        if (_body is { IsDead: true }) { Finish(); return; }
        if (IsBody)
        {
            if (_shock != 0)
            {
                if (--_shock == 0) _collision = true;
                return;
            }
            UpdateBody();
        }
        else if (SubId == Core) UpdateCore();
        else UpdateHead(frame, spawns);
    }

    private void UpdateBody()
    {
        switch (State)
        {
            case 8:
                if (_world.BossEntrySignal != 0) return;
                _heads = 4;
                _turn = -1;
                Roam();
                _world.SetNativeActiveMusic(SoundId.MusBoss);
                _world.OnSoundRequested(SoundId.MusBoss);
                return;
            case 9:
                if (Decrement()) { _counter = 120; State = 10; RestartAnimation(0); }
                Move();
                break;
            case 10:
                if (Decrement()) Roam();
                break;
            case 11:
                var center = new Vector2(0x78, 0x58);
                Vector2 delta = (Position.Floor() - center).Abs();
                if (delta.X <= 4 && delta.Y <= 4)
                {
                    State = 12; _angle = 0; _counter = 4; _speed = 0x55;
                }
                else { _angle = Toward(center); Move(); return; }
                AdvanceAnimation();
                break;
            case 12:
                if (Decrement())
                {
                    _counter = 4;
                    _angle = (_angle + _turn) & 31;
                    if (_angle == 0) _turn = -_turn;
                }
                Move();
                break;
            case 13:
                if (Decrement())
                {
                    _counter = 60;
                    int animation = AnimationIndex - 1;
                    if (animation == 0) State = 11;
                    RestartAnimation(animation);
                }
                else AnimateOnConveyor();
                break;
            case 14:
                if (Decrement())
                {
                    _counter = 1; State = 13;
                    RestartAnimation(AnimationIndex - 1);
                    ZIndex = ObjectDrawPriority.FromVisible(0x82);
                }
                else if (_counter == 120) RestartAnimation(AnimationIndex + 1);
                else AnimateOnConveyor();
                break;
        }
    }

    private void Roam()
    {
        State = 9;
        _counter = _data.RoamDuration(_world.Random.Next().Value & 7);
        _angle = OracleObjectMovement.Shared.RelativeAngle(Position.Floor(), new(0x78, 0x50), out bool lookupIndexZero);
        // func_78ce consumes a random draw but POP AF restores the saved
        // relative-angle flags before JR Z, not the result of AND $01.
        _world.Random.Next();
        if (!lookupIndexZero) _angle = (_angle - 2) & 31;
        AdvanceAnimation();
    }
    private bool Decrement()
    {
        _counter = (_counter - 1) & 0xff;
        return _counter == 0;
    }
    private int Toward(Vector2 target) => OracleObjectMovement.Shared.RelativeAngle(Position.Floor(), target.Floor());
    private void Move()
    {
        _motion.MoveBouncingOffWallsAndHoles(ref _angle, _speed);
        AdvanceAnimation();
    }
    private void AnimateOnConveyor()
    {
        AdvanceAnimation();
        byte tile = _room.GetMetatile(Position.Floor() + new Vector2(0, 5));
        if (TilePropertyDatabase.For(_world.AssetRoot).EnemyConveyorAngle(_room.ActiveCollisions, tile) is int angle)
            _motion.MoveAtAngle(angle, ObjectSpeed.Speed80, false);
    }
    private void FollowBody() => Position = _body!.Position.Floor() + _data.ChildOffset(SubId, _body.AnimationParameter);

    private void UpdateCore()
    {
        FollowBody();
        switch (State)
        {
            case 8: State = 9; Mode = CoreMode; _collision = false; break;
            case 9:
                if (_body!.State != 14) return;
                State = 10; _collision = Visible = true;
                ZIndex = ObjectDrawPriority.FromVisible(0x81);
                RestartAnimation(5);
                QueueRedraw();
                break;
            case 10:
                if (_body!.State == 13) { State = 9; _collision = Visible = false; }
                else if (_body._counter < 120)
                    Position += new Vector2(_data.CoreWiggleX(((_body._counter + 3) & 12) >> 2), 0);
                break;
        }
    }
    private void ResetHeadWait() => _counter = (_world.Random.Next().Value & 0x50) + 0x5a;
    private void UpdateHead(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (State == 8)
        {
            if (Decrement())
            {
                int direction = (SubId - 3) * 8;
                if (((direction - Toward(frame.EnemyTarget ?? frame.Player.Position)) & 0xff) < 0xf8)
                {
                    State = 9; Mode = HeadOpen; _counter = 120;
                    RestartAnimation(AnimationIndex + 1);
                }
                else ResetHeadWait();
            }
        }
        else if (Decrement())
        {
            RestartAnimation(AnimationIndex - 1);
            State = 8; Mode = HeadClosed; ResetHeadWait();
            return;
        }
        else if (_counter == 90)
            TrySpawnNativePart(new ZoraFireSpawn(Position.Floor(), PartId.GopongaProjectile), spawns);
        FollowBody();
    }
}

internal sealed class ManhandlaRoomEntity(ManhandlaCharacter actor, EnemyCombatSourceDescriptor source, RoomEntityManager world)
    : DungeonBossRoomEntity<ManhandlaCharacter>(actor, source, world, () => actor.ZHigh, actor.IsBody), IBoomerangCollisionRoomEntity
{
    private bool _shockLink;
    public override ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.InitializationPending) UpdateFrame(default, spawns);
        return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }
    public override int DimitriCollisionMode => Entity.Mode;
    public override int DimitriCollisionType => Entity.CollisionType;
    public override void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (_shockLink)
        {
            _shockLink = false;
            frame.Player.ApplyElectricShock(Entity.Position, NativeItemReactionFlags);
        }
        Entity.Update(frame, spawns);
    }
    public override bool ApplyMeleeItemCollision(int collisionType, Rect2 bounds, Vector2 origin, int damage,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (!Entity.NativeHitPending && WeaponCollisionEffect(collisionType, bounds) == CollisionEffect.ElectricShock)
        {
            Entity.Shock();
            _shockLink = true;
            MeleeReportsContact = true;
            return true;
        }
        bool wasPending = Entity.NativeHitPending;
        bool accepted = base.ApplyMeleeItemCollision(collisionType, bounds, origin, damage, spawns);
        if (!wasPending && Entity.NativeHitPending) Entity.RecordCollision(collisionType);
        return accepted;
    }
    public override bool TryTakeEnemyOutcome(out RoomEnemyOutcome outcome)
    {
        if (!base.TryTakeEnemyOutcome(out outcome)) return false;
        if (Entity.DiedWithPuff) outcome = RoomEnemyOutcome.EnemyDie(0);
        return true;
    }
    protected override void DamageByBoomerang(BoomerangItem item, int effect, ICollection<RoomEntitySpawn> spawns)
    {
        if (effect == CollisionEffect.SwordNoKnockback)
        {
            if (!Entity.TakeDeferredNoKnockbackHit(item.Position, item.Damage))
                throw new InvalidOperationException("Manhandla rejected eligible boomerang damage.");
            CombatDescriptor.RequestSound(SoundId.SndDamageEnemy);
        }
        else base.DamageByBoomerang(item, effect, spawns);
    }
    public override BoomerangCollisionResponse ApplyBoomerangCollision(BoomerangItem item, ICollection<RoomEntitySpawn> spawns)
    {
        // The bare body uses effect21 (direct damage and JUST_HIT),
        // whereas exposed heads use the common no-knockback weapon effect.
        if (item.CollisionEnabled && !GaleCaught && !Entity.NativeHitPending &&
            RoomEntityManager.ObjectCollisionZOverlaps(CollisionZ, item.ZHigh, 7) &&
            WeaponCollisionEffect(item.CollisionType, item.CollisionBounds) == CollisionEffect.Effect21)
        {
            if (!Entity.TakeSwordHit(item.Position, item.Damage))
                throw new InvalidOperationException("Manhandla rejected eligible body boomerang damage.");
            Entity.DeferNativeZeroKnockbackHit(item.Position);
            Entity.RecordCollision(item.CollisionType);
            CombatDescriptor.RequestSound(SoundId.SndBossDamage);
            return new(true, true);
        }
        bool wasPending = Entity.NativeHitPending;
        var response = base.ApplyBoomerangCollision(item, spawns);
        if (!wasPending && Entity.NativeHitPending) Entity.RecordCollision(item.CollisionType);
        return response;
    }
}

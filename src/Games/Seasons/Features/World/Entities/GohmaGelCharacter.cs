namespace Oracles;

// ENEMY $46 children consume enemy slots without holding the boss shutters.
internal sealed partial class GohmaGelCharacter : EnemyCharacter, ITerrainShadowSource
{
    private readonly GohmaCharacter _parent;
    private readonly RoomEntityManager _world;
        private readonly EnemyTerrainMovement _movement;
    private enum Phase { Spawn, Launch, Airborne, Landed, Hopping, Resting, Reorienting, Wandering, Chasing, Pausing }
    private const int HopSpeedZ = -0x180, HopGravity = 0x0c;
    internal int Variant { get; }
    private int _angle, _wait, _z, _speedZ, _stunCounter;
    private bool _collisionEnabled;
    private Phase _phase;
    private Vector2 _target;
    internal int ZHigh => _z >> 8;
    internal int ZFixed { get => _z; set => _z = value; }
    internal int StunCounter => _stunCounter;
    internal int NativeAngle => _angle;
    internal int NativeCounter1 => _wait;
    internal int? NativeState => _phase switch
    {
        Phase.Spawn => 0, Phase.Launch => 8, Phase.Airborne => 9,
        Phase.Landed => 10,
        Phase.Hopping or Phase.Reorienting => 11,
        Phase.Wandering => Variant == 1 ? 11 : 12,
        Phase.Resting or Phase.Chasing => 12, Phase.Pausing => 13, _ => null
    };
    internal override bool CollisionEnabled => _collisionEnabled && base.CollisionEnabled;
    internal override void ApplyBoomerangStun(int updates) => _stunCounter = updates;
    internal void BeginSeedStatus(bool ember, int damage)
    {
        _stunCounter = ApplySeedDamageStatus(ember, damage);
        if (ember && Health == 0) _collisionEnabled = false;
    }
    internal void KillForBossDeath() { Health = 0; _collisionEnabled = false; }
    internal bool IsOwnedBy(GohmaCharacter parent) => ReferenceEquals(_parent, parent);
    int? ITerrainShadowSource.TerrainShadowZHigh => _phase is Phase.Spawn or Phase.Resting ? null : ZHigh;
    internal override bool InitializationPending => _phase == Phase.Spawn;
    protected override Vector2 AnimationDrawOffset => base.AnimationDrawOffset + Vector2.Down * ZHigh;

    internal GohmaGelCharacter(GohmaCharacter parent, RoomEntityManager world, OracleRoomData room, int variant)
    {
        _parent = parent;
        _movement = new(this, room);
        _world = world;
        Variant = variant;
        var definition = EnemyDefinitionDatabase.For(world.AssetRoot).Get(SeasonsEnemyId.GohmaGel, variant);
        // objectCopyPosition transfers only the high coordinate bytes to a clean child slot.
        InitializeEnemy(parent.Position.Floor(), EnemyCharacterConfiguration.FromImported(definition), positionedOam: true,
            deferNativeInitialization: true);
        Visible = false;
        ConfigureSwordKnockback(room, EnemyKnockbackMotion.ScreenBoundary);
        ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex;
    }

    internal void Retire() => _parent.Children--;

    internal void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (IsDead) return;
        if (_phase == Phase.Spawn)
        {
            ConsumeNativeStandardInit(_world.Random);
            _collisionEnabled = Visible = true;
            _phase = Phase.Launch;
            return;
        }
        bool hit = NativeHitPending;
        if (BeginFrame(continueDuringHitAndKnockback: true)) return;
        if (!hit && Health == 0)
        {
            Finish();
            spawns.Add(new EnemyDeathPuffSpawn(Position, EnemyId: SeasonsEnemyId.GohmaGel,
                DropsItem: Variant != 1, ZHigh: ZHigh));
            return;
        }
        if (!hit && _stunCounter != 0)
        {
            Position = EnemyStunMotion.Update(Position, 8, frame.Counter, ref _stunCounter, ref _z, ref _speedZ);
            return;
        }
        if (_phase == Phase.Launch)
        {
            // state $08 draws the angle on the next visit and falls through to $09.
            _speedZ = -0x100;
            _angle = _world.Random.Next().Value & 31;
            _phase = Phase.Airborne;
        }
        if (_phase == Phase.Airborne)
        {
            if (OracleObjectMath.UpdateSpeedZ(ref _z, ref _speedZ, 14)) _phase = Phase.Landed;
            else _movement.MoveAtAngle(_angle, ObjectSpeed.Speedc0, allowHoles: false);
            return;
        }
        var target = frame.LinkTarget ?? frame.Player.EnemyContactPosition;
        if (Variant is 0 or 2)
        {
            if (_phase != Phase.Landed) AdvanceAnimation();
            if (_phase == Phase.Resting && --_wait != 0) return;
            if (_phase != Phase.Hopping)
            {
                // states $0a and $0c set up the hop. Only $0b advances its height.
                _phase = Phase.Hopping;
                ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex;
                _speedZ = HopSpeedZ;
                _angle = OracleObjectMovement.Shared.RelativeAngle(Position, target);
                return;
            }
            if (!OracleObjectMath.UpdateSpeedZ(ref _z, ref _speedZ, HopGravity))
                _movement.MoveBouncingOffWallsAndHoles(ref _angle, ObjectSpeed.Speed100);
            else
            {
                _phase = Phase.Resting;
                ZIndex = ObjectDrawPriority.BehindLinkZIndex;
                _wait = _parent.Data.GelHopWaits[_world.Random.Next().Value & 7];
            }
            return;
        }
        if (Variant == 3)
        {
            // State $0a falls through to $0b. They select the angle and
            // counter without moving; only the later $0c visits bounce and
            // apply speed, and its terminal visit merely returns to $0b.
            if (_phase is Phase.Landed or Phase.Reorienting)
            {
                _phase = Phase.Wandering;
                _wait = 90;
                _angle = (OracleObjectMovement.Shared.RelativeAngle(Position, target) +
                    (sbyte)_parent.Data.GelWanderOffsets[_world.Random.Next().Value & 1]) & 31;
            }
            else if (--_wait == 0) _phase = Phase.Reorienting;
            else _movement.MoveBouncingOffWallsAndHoles(ref _angle, ObjectSpeed.Speedc0);
            AdvanceAnimation();
            return;
        }
        // Variant 1 has a random walk, a sampled target, and a random
        // pause. These are native states $0b/$0c/$0d, not a homing shortcut.
        switch (_phase)
        {
            case Phase.Landed:
                _phase = Phase.Wandering;
                _angle = _world.Random.Next().Value & 31;
                _wait = 60;
                break;
            case Phase.Wandering:
                if (--_wait == 0) BeginChase(target);
                else _movement.MoveAtAngle(_angle, ObjectSpeed.Speedc0, allowHoles: false);
                break;
            case Phase.Chasing:
                if (Position.Floor() == _target)
                {
                    _phase = Phase.Pausing;
                    _wait = _parent.Data.GelChasePauses[_world.Random.Next().Value & 15];
                }
                else
                {
                    _angle = OracleObjectMovement.Shared.RelativeAngle(Position, _target);
                    if (!_movement.MoveAtAngle(_angle, ObjectSpeed.Speedc0, allowHoles: false) && --_wait == 0)
                        BeginChase(target);
                }
                break;
            case Phase.Pausing:
                if (--_wait == 0) BeginChase(target);
                break;
        }
        AdvanceAnimation();
    }

    private void BeginChase(Vector2 target)
    {
        _phase = Phase.Chasing;
        _wait = 8;
        _target = target.Floor();
    }

}

internal sealed class GohmaGelRoomEntity(GohmaGelCharacter actor, int variant, RoomEntityManager world)
    : CombatEnemyRoomEntityAdapter<GohmaGelCharacter>(actor, actor.SetTransitionDrawOffset,
        EnemyCombatDescriptor.WithContactDamage(new(world.AssetRoot, SeasonsEnemyId.GohmaGel, variant,
            ObjectCollisionDatabase.For(world.AssetRoot).EnemyMode(SeasonsEnemyId.GohmaGel),
            EnemyCombatSourceDescriptor.Uncounted, 0, "gohmaGel.s:enemyCode46"), actor,
            EnemyDefinitionDatabase.For(world.AssetRoot).Get(SeasonsEnemyId.GohmaGel, variant).DamageQuarters,
            actor.TakeDeferredNoKnockbackHit, actor.TakeBurnHit, actor.ApplySwordNoKnockback, world.OnSoundRequested,
            dropsItem: variant != 1, deathPuffZHigh: () => actor.ZHigh),
        collisionZ: () => actor.ZHigh), IFixedRoomEntity, IPostObjectLinkContactRoomEntity, ISeedCollisionTarget, IBurningEnemyTarget,
        IPostObjectMeleeCollisionRoomEntity, IPostObjectItemCollisionRoomEntity, ILinkSwordStateAwareRoomEntity
{
    private int _swordCollision = ItemCollisionType.L1Sword;
    public bool MeleeReportsContact { get; private set; }
    public void SetLinkSwordState(SwordActionState state, int level, int? itemCollisionType = null) =>
        _swordCollision = itemCollisionType ?? SwordCollision.Type(state, level);
    public override bool ApplySwordHit(Rect2 bounds, Vector2 origin, int damage, EnemyKnockbackStrength strength,
        ICollection<RoomEntitySpawn> spawns) => ApplyMeleeItemCollision(_swordCollision, bounds, origin, damage, spawns);
    public bool ApplyItemCollision(RoomEntityItemCollision collision, Rect2 bounds, Vector2 origin, int damage,
        ICollection<RoomEntitySpawn> spawns) => ApplyMeleeItemCollision(
            ObjectCollisionDatabase.For(world.AssetRoot).ItemColumn(collision), bounds, origin, damage, spawns);
    public override bool ApplyMeleeItemCollision(int collisionType, Rect2 bounds, Vector2 origin, int damage,
        ICollection<RoomEntitySpawn> spawns)
    {
        var effect = Entity.NativeHitPending ? null : WeaponCollisionEffect(collisionType, bounds);
        bool accepted = base.ApplyMeleeItemCollision(collisionType, bounds, origin, damage, spawns);
        MeleeReportsContact = accepted && effect is not null and not CollisionEffect.None;
        return accepted;
    }
    protected override bool Stunned => Entity.StunCounter != 0;
    public override void HandleLinkContact(Player player) => HandleNativeLinkContact(player,
        EnemyDefinitionDatabase.For(world.AssetRoot).Get(SeasonsEnemyId.GohmaGel, variant).DamageQuarters);
    public SeedCollisionResponse ApplySeedCollision(Rect2 bounds, Vector2 origin, SeedRecord seed, int collision,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (GaleCaught || Entity.NativeHitPending || WeaponCollisionEffect(collision, bounds) is not int effect) return default;
        if (effect == CollisionEffect.SwordNoKnockback)
        {
            ApplyNoKnockbackItemHit(origin, -unchecked((sbyte)seed.Damage));
            return new(true, SeedHitResult.Activate, false);
        }
        return ApplyNativeTableSeedCollision(bounds, origin, seed, collision, spawns, world);
    }
    protected override void BeginSeedStatus(bool ember, int damage) => Entity.BeginSeedStatus(ember, damage);
    protected override void CatchStatusGale(Vector2 origin, Func<byte> random) => BeginNativeGale(origin, random);
    public int BurnTargetId => SeasonsEnemyId.GohmaGel;
    public int BurnZFixed { get => Entity.ZFixed; set => Entity.ZFixed = value; }
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Entity.UpdateFrame(frame, spawns);
    public override void OnFinished(ICollection<RoomEntitySpawn> spawns)
    {
        Entity.Retire();
        base.OnFinished(spawns);
    }
}

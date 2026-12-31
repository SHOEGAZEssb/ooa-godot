
namespace Oracles;

internal sealed class StalfosRoomEntity
    : CombatEnemyRoomEntityAdapter<StalfosCharacter>, IFixedRoomEntity, IScreenTransitionPreloadRoomEntity,
        IPostObjectMeleeCollisionRoomEntity, ILinkSwordStateAwareRoomEntity, ISeedCollisionTarget, IBurningEnemyTarget
{
    private readonly RoomEntityManager _owner;
    protected override bool Stunned => Entity.StunCounter != 0;
    protected override bool SeedStatusDisablesCollision(int effect) =>
        effect is CollisionEffect.Burn or CollisionEffect.PegasusSeed || base.SeedStatusDisablesCollision(effect);
    private int _meleeCollision = ItemCollisionType.L1Sword;
    public bool MeleeReportsContact { get; private set; }

    public void SetLinkSwordState(SwordActionState state, int level, int? itemCollisionType = null) =>
        _meleeCollision = itemCollisionType ?? SwordCollision.Type(state, level);

    public override bool ApplySwordHit(Rect2 bounds, Vector2 origin, int damage, EnemyKnockbackStrength strength,
        ICollection<RoomEntitySpawn> spawns) => ApplyMeleeItemCollision(_meleeCollision, bounds, origin, damage, spawns);

    public override bool ApplyMeleeItemCollision(int collision, Rect2 bounds, Vector2 origin, int damage,
        ICollection<RoomEntitySpawn> spawns)
    {
        MeleeReportsContact = false;
        if (Entity.NativeHitPending || WeaponCollisionEffect(collision, bounds) is not int effect)
            return false;
        if (effect == CollisionEffect.None) return true;
        var recoil = CollisionKnockback(collision, effect);
        if (!CombatDescriptor.Combat.ApplyDamageAfterCollision(origin, damage, recoil, spawns, CombatDescriptor.CountsAsEnemy))
            return false;
        Entity.DeferNativeHitStatus();
        MeleeReportsContact = true;
        return true;
    }
    public StalfosRoomEntity(
        StalfosCharacter stalfos,
        EnemyCombatSourceDescriptor combatSource,
        Action<int> soundRequested,
        RoomEntityManager owner)
        : base(
            stalfos,
            stalfos.SetTransitionDrawOffset,
            EnemyCombatDescriptor.WithContactDamage(
                combatSource,
                stalfos,
                stalfos.Record.DamageQuarters,
                stalfos.TakeSwordHit,
                damage => stalfos.TakeSwordHit(Vector2.Zero, damage),
                stalfos.ApplySwordKnockback,
                soundRequested, deathPuffZHigh: () => stalfos.ZFixed >> 8, acceptedLinkContact: stalfos.DeferNativeHitStatus, nativeContactMask: 1), collisionZ: () => stalfos.ZFixed >> 8)
    { _owner = owner; }


    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        // the scroll dispatch admits state zero, but retains its first RNG and movement
        // decisions until the next eligible object pass. State zero needs no Link target.
        if (Entity.InitializationPending) Entity.UpdateFrame(Vector2.Zero);
        return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    public SeedCollisionResponse ApplySeedCollision(Rect2 bounds, Vector2 origin, SeedRecord seed,
        int collision, ICollection<RoomEntitySpawn> spawns) =>
        ApplyNativeTableSeedCollision(bounds, origin, seed, collision, spawns, _owner);

    protected override void BeginSeedStatus(bool ember, int damage) => Entity.BeginSeedStatus(ember, damage);
    protected override void CatchStatusGale(Vector2 origin, Func<byte> random)
    { Entity.EnterGaleState(); BeginNativeGale(origin, random); }
    public int BurnTargetId => Entity.Record.Id;
    public int BurnZFixed { get => Entity.ZFixed; set => Entity.ZFixed = value; }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.UpdateFrame(frame.Player.Position, frame.Player.StartedItemAnimationThisUpdate, () => _owner.PartSlotAvailable,
            frame.LinkTarget ?? frame.Player.EnemyContactPosition, frame.Counter))
            spawns.Add(new StalfosBoneSpawn(OracleObjectMath.ToPixelPosition(Entity.Position), Entity.ZFixed >> 8));
    }

}

internal sealed record StalfosBoneSpawn(Vector2 Position, int ZHigh = 0) : RoomEntitySpawn;

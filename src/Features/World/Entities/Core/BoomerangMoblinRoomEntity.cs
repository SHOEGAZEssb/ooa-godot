
namespace Oracles;

internal sealed class BoomerangMoblinRoomEntity
    : CombatEnemyRoomEntityAdapter<BoomerangMoblinCharacter>, IFixedRoomEntity, IScreenTransitionPreloadRoomEntity, ISeedCollisionTarget, IBurningEnemyTarget,
        IPostObjectMeleeCollisionRoomEntity
{
    private readonly RoomEntityManager _owner;
    public bool MeleeReportsContact => true;
    protected override bool Stunned => Entity.StunCounter != 0;
    protected override int SeedStatusBurnEffect => CollisionEffect.Effect34;
    protected override bool SeedStatusDisablesCollision(int effect) =>
        effect is CollisionEffect.Effect34 or CollisionEffect.PegasusSeed || base.SeedStatusDisablesCollision(effect);

    public BoomerangMoblinRoomEntity(
        BoomerangMoblinCharacter moblin,
        EnemyCombatSourceDescriptor combatSource,
        RoomEntityManager owner,
        Action<int> soundRequested)
        : base(
            moblin, moblin.SetTransitionDrawOffset,
            EnemyCombatDescriptor.WithContactDamage(
                combatSource,
                moblin,
                moblin.Record.DamageQuarters,
                moblin.TakeDeferredSwordHit,
                moblin.TakeBurnHit,
                moblin.ApplySwordKnockback,
                soundRequested), collisionZ: () => moblin.BurnZFixed >> 8)
    {
        _owner = owner;
    }

    public SeedCollisionResponse ApplySeedCollision(Rect2 bounds, Vector2 origin, SeedRecord seed,
        int collision, ICollection<RoomEntitySpawn> spawns)
    {
        if (GaleCaught || Entity.NativeHitPending || WeaponCollisionEffect(collision, bounds) is not int effect)
            return default;
        if (effect == CollisionEffect.Effect1c) return new(true, SeedHitResult.ActivateRandomSeed, false);
        if (effect is CollisionEffect.SwordLowKnockback or CollisionEffect.Sword or CollisionEffect.SwordHighKnockback)
        {
            ApplyMeleeItemCollision(collision, bounds, origin, -unchecked((sbyte)seed.Damage), spawns);
            return new(true, SeedHitResult.Activate, false);
        }
        return ApplyStatusSeedCollision(effect, collision, bounds, origin, seed, spawns,
            () => _owner.PartSlotAvailable, () => _owner.Random.Next().Value);
    }

    protected override void BeginSeedStatus(bool ember, int damage) => Entity.BeginSeedStatus(ember, damage);
    protected override void CatchStatusGale(Vector2 origin, Func<byte> random)
    {
        Entity.ClearSeedStun();
        BeginNativeGale(origin, random);
    }

    public int BurnTargetId => Entity.Record.Id;
    public int BurnZFixed { get => Entity.BurnZFixed; set => Entity.BurnZFixed = value; }
    public override void ReleaseBurn() => Entity.ReleaseBurn();

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        // The native scroll pass visits state zero once; its route and RNG
        // are already committed when normal movement resumes.
        if (Entity.InitializationPending) Entity.UpdateFrame(Vector2.Zero);
        return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        int angle = Entity.UpdateFrame(
            frame.LinkTarget ?? frame.Player.EnemyContactPosition, frame.ScentSeedTarget, frame.Counter);
        if (angle >= 0)
            spawns.Add(new MoblinBoomerangSpawn(Entity, Entity.Position, angle));
    }
}

internal sealed record EnemyDeathPuffSpawn(
    Vector2 Position,
    bool HighKnockback = false,
    int EnemyId = -1,
    bool DecrementsRoomCount = false,
    bool DropsItem = true,
    int ZHigh = 0)
    : RoomEntitySpawn;

internal sealed record MoblinBoomerangSpawn(
    BoomerangMoblinCharacter Owner,
    Vector2 Position,
    int Angle) : RoomEntitySpawn;

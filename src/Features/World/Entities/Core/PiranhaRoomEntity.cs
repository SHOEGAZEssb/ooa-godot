namespace Oracles;

internal sealed class PiranhaRoomEntity : CombatEnemyRoomEntityAdapter<PiranhaCharacter>,
    IFixedRoomEntity, IScreenTransitionPreloadRoomEntity, INativeEnemyCounter1RoomEntity,
    IPostObjectMeleeCollisionRoomEntity, IPostObjectItemCollisionRoomEntity, IPostObjectLinkContactRoomEntity,
    ISwordHittableRoomEntity, ILinkSwordStateAwareRoomEntity,
    IBoomerangCollisionRoomEntity, ISomariaBlockCollisionRoomEntity, ISeedCollisionTarget, IBurningEnemyTarget
{
    private readonly RoomEntityManager _owner;
    private int _swordColumn = ItemCollisionType.L1Sword;

    internal PiranhaRoomEntity(PiranhaCharacter fish, EnemyCombatSourceDescriptor source, RoomEntityManager owner)
        : base(fish, fish.SetTransitionDrawOffset,
            EnemyCombatDescriptor.WithContactDamage(source, fish, fish.Record.DamageQuarters,
                fish.TakeSwordHit, fish.TakeBurnHit, fish.ApplySwordKnockback, owner.OnSoundRequested,
                deathPuffZHigh: () => fish.ZHigh),
            collisionZ: () => fish.ZHigh) => _owner = owner;

    public int Counter1 { get => Entity.Counter; set => Entity.Counter = value; }
    public bool RetainsCounter1AfterDeletion => false;
    protected override bool Stunned => Entity.Stunned;
    public override int DimitriCollisionMode =>
        Entity.State == PiranhaState.Leaping ? Entity.AirMode : base.DimitriCollisionMode;
    public bool MeleeReportsContact => Entity.State == PiranhaState.Leaping;

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Entity.InitializeState();
        return ScreenTransitionPresentation.Visible;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        Entity.UpdateFrame(frame.Counter, frame.ScentSeedTarget.HasValue, spawns);
        if (Entity.IsDead && !Entity.HasCompletedKnockbackDeath && CombatDescriptor.Combat.CreateDeathPuff() is { } puff)
            spawns.Add(puff with { DecrementsRoomCount = CombatDescriptor.CountsAsEnemy });
    }

    public override void HandleLinkContact(Player player) => HandleNativeLinkContact(player, Entity.Record.DamageQuarters);

    public bool ApplyItemCollision(RoomEntityItemCollision collision, Rect2 bounds, Vector2 origin,
        int damage, ICollection<RoomEntitySpawn> spawns)
    {
        if (collision == RoomEntityItemCollision.SwordBeam &&
            !RoomEntityManager.ObjectCollisionZOverlaps(CollisionZ, 0, 7)) return false;
        int column = ItemColumn(collision);
        return ApplyMeleeItemCollision(column, bounds, origin, damage, spawns);
    }

    public void SetLinkSwordState(SwordActionState state, int level, int? itemCollisionType = null) =>
        _swordColumn = itemCollisionType ?? SwordCollision.Type(state, level);

    // route the ordinary sword through the same live mode and JUST_HIT publication as other items.
    bool ISwordHittableRoomEntity.ApplySwordHit(Rect2 bounds, Vector2 origin, int damage,
        EnemyKnockbackStrength strength, ICollection<RoomEntitySpawn> spawns) =>
        ApplyMeleeItemCollision(_swordColumn, bounds, origin, damage, spawns);

    public bool ApplySomariaBlockCollision(SomariaBlock block, ICollection<RoomEntitySpawn> spawns) =>
        ApplySomariaBlockCollision(block, Entity.Record.RawDamage, Entity.NativeHitPending, spawns);

    protected override bool TryApplySwitchHookEffect(int effect, SwitchHookItem hook, Vector2 linkPosition)
    {
        if (effect != CollisionEffect.SwordLowKnockback || Entity.NativeHitPending ||
            !Entity.TakeSwordHit(linkPosition, hook.HitDamage)) return false;
        Entity.ApplySwordKnockback(linkPosition, EnemyKnockbackStrength.Low);
        Entity.DeferNativeHitStatus();
        hook.NotifyObjectCollision();
        CombatDescriptor.RequestSound(SoundId.SndDamageEnemy);
        return true;
    }

    public SeedCollisionResponse ApplySeedCollision(Rect2 bounds, Vector2 origin, SeedRecord seed, int collision,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (GaleCaught || Entity.NativeHitPending || WeaponCollisionEffect(collision, bounds) is not int effect)
            return default;
        if (effect == CollisionEffect.Effect1c) return new(true, SeedHitResult.ActivateRandomSeed, false);
        return ApplyStatusSeedCollision(effect, collision, bounds, origin, seed, spawns,
            () => _owner.PartSlotAvailable, () => _owner.Random.Next().Value);
    }

    protected override void BeginSeedStatus(bool ember, int damage) => Entity.BeginSeedStatus(ember, damage);
    protected override void CatchStatusGale(Vector2 origin, Func<byte> random)
    {
        Entity.EnterGaleState();
        BeginNativeGale(origin, random);
    }

    public int BurnTargetId => Entity.Record.Id;
    public int BurnZFixed { get => Entity.ZFixed; set => Entity.ZFixed = value; }
    public override void ReleaseBurn()
    {
        base.ReleaseBurn();
        Entity.ApplyBoomerangStun(1);
    }
}

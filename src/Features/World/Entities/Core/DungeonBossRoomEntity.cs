namespace Oracles;

// collisionEffect21 deals direct boss damage for a weapon or an airborne seed.
internal abstract class DungeonBossRoomEntity<T>(T actor, EnemyCombatSourceDescriptor source,
    RoomEntityManager world, Func<int> height, bool ownsCount, int? definitionSubId = null, int? contactDamage = null)
    : CombatEnemyRoomEntityAdapter<T>(actor, actor.SetTransitionDrawOffset,
        EnemyCombatDescriptor.WithContactDamage(source, actor,
            contactDamage ?? EnemyDefinitionDatabase.For(source.AssetRoot).Get(source.Id, definitionSubId ?? source.SubId).DamageQuarters,
            actor.TakeSwordHit, actor.TakeBurnHit, actor.ApplySwordNoKnockback, world.OnSoundRequested,
            deathPuffAllowed: () => false, completedOutcome: () => ownsCount
                ? RoomEnemyOutcome.BossTeardown(source.KillableEnemyIndex) : RoomEnemyOutcome.SilentDeletion(false),
            acceptedHitSound: SoundId.SndBossDamage), collisionZ: height), ISeedCollisionTarget, IFixedRoomEntity,
        IScreenTransitionPreloadRoomEntity, IPostObjectMeleeCollisionRoomEntity, IPostObjectItemCollisionRoomEntity,
        IPostObjectLinkContactRoomEntity, ILinkSwordStateAwareRoomEntity where T : EnemyCharacter
{
    protected RoomEntityManager World { get; } = world;
    private int _swordCollision = ItemCollisionType.L1Sword;
    public bool MeleeReportsContact { get; protected set; }
    public void SetLinkSwordState(SwordActionState state, int level, int? itemCollisionType = null) =>
        _swordCollision = itemCollisionType ?? SwordCollision.Type(state, level);

    public override bool ApplySwordHit(Rect2 bounds, Vector2 origin, int damage, EnemyKnockbackStrength strength,
        ICollection<RoomEntitySpawn> spawns) =>
        // collisionEffects.s uses Link's coordinates for the reserved weapon item.
        ApplyMeleeItemCollision(_swordCollision, bounds, origin, damage, spawns);
    public bool ApplyItemCollision(RoomEntityItemCollision collision, Rect2 bounds, Vector2 origin, int damage,
        ICollection<RoomEntitySpawn> spawns) => ApplyMeleeItemCollision(
            ObjectCollisionDatabase.For(source.AssetRoot).ItemColumn(collision), bounds, origin, damage, spawns);
    public abstract void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns);
    public virtual ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.InitializationPending) UpdateFrame(default, spawns);
        return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    private bool Damage(Vector2 origin, int amount)
    {
        if (!Entity.TakeSwordHit(origin, amount)) return false;
        Entity.DeferNativeZeroKnockbackHit(origin);
        CombatDescriptor.RequestSound(SoundId.SndBossDamage);
        return true;
    }

    public override bool ApplyMeleeItemCollision(int collisionType, Rect2 bounds, Vector2 origin, int damage,
        ICollection<RoomEntitySpawn> spawns)
    {
        var effect = Entity.NativeHitPending ? null : WeaponCollisionEffect(collisionType, bounds);
        MeleeReportsContact = effect is not null and not CollisionEffect.None;
        switch (effect)
        {
            case null: return false;
            case CollisionEffect.None: return true;
            case CollisionEffect.SwordNoKnockback: return ApplyNoKnockbackItemHit(origin, damage);
            case CollisionEffect.Effect1b:
                // ENEMYDMG_28 deflects the weapon and publishes JUST_HIT without damage.
                Entity.InvincibilityCounter = EnemyDamageStatusDatabase.Shared.BoomerangDeflection.InvincibilityCounter;
                Entity.DeferNativeHitStatus();
                spawns.Add(new EnemyClinkSpawn(CollisionMidpoint(Entity.Position, origin), InitializeOnUpdate: true));
                return true;
            case CollisionEffect.Effect1c: Entity.DeferNativeHitStatus(); return true;
            case CollisionEffect.Effect21: return Damage(origin, damage);
            case CollisionEffect.Bump:
                return base.ApplyMeleeItemCollision(collisionType, bounds, origin, damage, spawns);
            default:
                // The normal adapter's virtual sword route returns here.
                // Keep the shared collision effect and publish its status once.
                bool accepted = base.ApplySwordHit(bounds, origin, damage, CollisionKnockback(collisionType, effect.Value), spawns);
                if (accepted) Entity.DeferNativeHitStatus();
                return accepted;
        }
    }

    public SeedCollisionResponse ApplySeedCollision(Rect2 bounds, Vector2 origin, SeedRecord seed, int collision,
        ICollection<RoomEntitySpawn> spawns)
    {
        switch (WeaponCollisionEffect(collision, bounds))
        {
            case null: return default;
            case CollisionEffect.None: return new(true, SeedHitResult.None, false);
            case CollisionEffect.Effect21:
                if (!Damage(origin, -unchecked((sbyte)seed.Damage))) return default;
                // Native effect21 publishes Item.var2a without clearing the
                // seed collision bit; later physical target slots still see it.
                return new(true, SeedHitResult.Activate, false);
            case CollisionEffect.Effect1c:
                Entity.DeferNativeHitStatus();
                return new(true, seed.SeedItem == ItemId.MysterySeed ? SeedHitResult.ActivateRandomSeed : SeedHitResult.Activate, false);
            case CollisionEffect.Effect20:
                Entity.DeferNativeZeroKnockbackHit(origin);
                return new(true, seed.SeedItem == ItemId.MysterySeed ? SeedHitResult.ActivateRandomSeed : SeedHitResult.Activate, true);
            default: throw new NotSupportedException($"ENEMY ${source.Id:x2} mode ${DimitriCollisionMode:x2}, seed ${collision:x2}.");
        }
    }
}

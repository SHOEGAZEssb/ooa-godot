
namespace Oracles;

internal abstract class CombatEnemyRoomEntityAdapter<T>(
    T entity,
    Action<Vector2> setTransitionDrawOffset,
    EnemyCombatDescriptor combatDescriptor,
    Action? finished = null,
    Func<int>? collisionZ = null)
    : RoomEntityAdapter<T>(entity, setTransitionDrawOffset, NativeObjectPool.Enemy),
        INativeEnemyCombatState, ILinkContactEntity, ISwordHittableRoomEntity, ISeedHittableRoomEntity,
        ISeedBurnTarget, IRoomEntityLifetime,
        IRoomEnemyCounterEntity, IRoomEnemyOutcomeSource,
        IObjectCollisionHeightRoomEntity, IDimitriMouthTarget, IGaleSeedTarget, ISwitchHookHittableRoomEntity,
        IMeleeItemCollisionRoomEntity, IBombchuTargetRoomEntity, IBombCollisionRoomEntity,
        INativeObjectGraphicsInitialization,
        IThrownObjectCollisionRoomEntity, INativeShovelCollisionRoomEntity, IMinecartCollisionRoomEntity, INativeGaleMotionSource
    where T : EnemyCharacter
{
    public virtual BombchuTarget BombchuTarget => new(combatDescriptor.Source?.Id ??
        throw new NotSupportedException($"{Entity.GetType().Name}: bombchuTargets requires the original ENEMY ID."),
        Entity.Visible, Entity.Position, Entity.CollisionBounds, Entity.Health);
    EnemyCombatSourceDescriptor? INativeEnemySlotIdentity.Source => combatDescriptor.Source;
    internal virtual int? NativeObjectId => combatDescriptor.Source?.Id;
    int? INativeEnemySlotIdentity.NativeObjectId => NativeObjectId;
    private bool _seedBurning;
    // updateEnemy always uses enemyStandardUpdate before dispatch. The live
    // state-zero visit owns the imported header, including in-room births.
    bool INativeObjectGraphicsInitialization.GraphicsOnlyOnRoomArrival => false;
    byte? INativeObjectGraphicsInitialization.PendingGraphicsHeader =>
        Entity.InitializationPending && combatDescriptor.Source is { } source
            ? EnemyDefinitionDatabase.For(source.AssetRoot).GraphicsHeader(source.Id) : null;
    // bank0.enemyStandardUpdate initializes var3e to $01.
    protected virtual int NativeItemReactionFlags => 1;
    int? INativeEnemyCombatState.NativeItemReactionByte => NativeItemReactionFlags;
    public virtual bool ApplyMinecartCollision(MinecartCollisionRoomEntity item, ICollection<RoomEntitySpawn> spawns)
    {
        if (!item.CollisionEnabled || !Entity.CollisionEnabled || Entity.NativeHitPending || Entity.InvincibilityCounter != 0 ||
            !RoomEntityManager.ObjectCollisionZOverlaps(CollisionZ, item.Z, 7) ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(Entity.CollisionBounds, item.Bounds)) return false;
        var data = ObjectCollisionDatabase.For(AssetRoot);
        int collision = item.CollisionType;
        if (DimitriCollisionType < 0)
            throw new NotSupportedException($"ITEM $1d versus {Entity.GetType().Name}: missing native ENEMY identity.");
        if (!data.EnemyEnabled(DimitriCollisionType, collision)) return false;
        int effect = data.Effect(DimitriCollisionMode, collision);
        if (effect == CollisionEffect.None) return true;
        if (effect == CollisionEffect.SwordNoKnockback)
        {
            bool hit = ApplyNoKnockbackItemHit(item.Position, item.Damage);
            if (hit) item.NotifyTargetFlags(NativeItemReactionFlags);
            return hit;
        }
        var strength = CollisionKnockback(collision, effect);
        // the item owns its fixed damage, independently of Link's sword/rings.
        bool accepted = combatDescriptor.Combat.ApplyDamageAfterCollision(item.Position, item.Damage,
            strength, spawns, combatDescriptor.CountsAsEnemy);
        if (accepted) { item.NotifyTargetFlags(NativeItemReactionFlags); Entity.DeferNativeHitStatus(); }
        return accepted;
    }
    public bool HasBombCollisionIdentity => DimitriCollisionType >= 0;
    public virtual bool ApplyBombCollision(IBombExplosionRoomEntity bomb, ICollection<RoomEntitySpawn> spawns)
    {
        var data = ObjectCollisionDatabase.For(AssetRoot);
        int collision = data.ItemType(ItemId.Bomb);
        if (!bomb.CollisionEnabled || !Entity.CollisionEnabled || Entity.NativeHitPending || Entity.InvincibilityCounter != 0 ||
            !RoomEntityManager.ObjectCollisionZOverlaps(CollisionZ, bomb.CollisionZ, bomb.CollisionZRadius) ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(Entity.CollisionBounds, bomb.CollisionBounds)) return false;
        if (!HasBombCollisionIdentity)
            throw new NotSupportedException($"{AssetRoot}: {Entity.GetType().Name}: Bomb collision ${collision:x2} requires its original ENEMY collision identity (collisionEffects.s:enemyCheckCollisions).");
        if (!data.EnemyEnabled(DimitriCollisionType, collision)) return false;
        int effect = data.Effect(DimitriCollisionMode, collision);
        if (effect == CollisionEffect.None) return true;
        // explicit species item handlers already own their non-sword Bomb row.
        if (this is IItemCollisionHittableRoomEntity native)
            return native.ApplyItemCollision(RoomEntityItemCollision.Bomb, bomb.CollisionBounds,
                bomb.CollisionBounds.GetCenter(), bomb.Damage, spawns);
        if (effect == CollisionEffect.SwordNoKnockback)
            return ApplyNoKnockbackItemHit(bomb.CollisionBounds.GetCenter(), bomb.Damage);
        var strength = CollisionKnockback(collision, effect);
        if (combatDescriptor.Source is null)
            throw new NotSupportedException($"ENEMY ${DimitriCollisionType:x2} mode ${DimitriCollisionMode:x2}: Bomb effect ${effect:x2} has no source-backed damage owner.");
        bool accepted = combatDescriptor.Combat.ApplyDamageAfterCollision(bomb.CollisionBounds.GetCenter(), bomb.Damage,
            strength, spawns, combatDescriptor.CountsAsEnemy);
        if (accepted) Entity.DeferNativeHitStatus();
        return accepted;
    }
    private bool _completedOutcomeTaken;
    protected virtual bool NativeShovelCollisionEnabled => Entity.CollisionEnabled;
    public bool HasShovelCollisionIdentity => DimitriCollisionType >= 0;
    public bool ApplyNativeShovelCollision(Rect2 bounds, Vector2 origin)
    {
        var data = ObjectCollisionDatabase.For(AssetRoot);
        int collision = data.ItemType(ItemId.Shovel);
        if (!NativeShovelCollisionEnabled || Entity.NativeHitPending || Entity.InvincibilityCounter != 0 ||
            !RoomEntityManager.ObjectCollisionZOverlaps(CollisionZ, 0, 7) ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(Entity.CollisionBounds, bounds)) return false;
        if (!HasShovelCollisionIdentity)
            throw new NotSupportedException($"{AssetRoot}: {Entity.GetType().Name}: Shovel collision ${collision:x2} requires its original ENEMY identity.");
        if (!data.EnemyEnabled(DimitriCollisionType, collision)) return false;
        int effect = data.Effect(DimitriCollisionMode, collision);
        if (effect == CollisionEffect.None) return true;
        if (this is IShovelHittableRoomEntity specialized) return specialized.ApplyShovelHit(bounds, origin);
        if (effect == CollisionEffect.SwordNoKnockback) return ApplyNoKnockbackItemHit(origin, 1);
        if (effect != CollisionEffect.Bump)
            throw new NotSupportedException($"{combatDescriptor.Source?.Source}: Shovel collision ${collision:x2}, mode ${DimitriCollisionMode:x2}, effect ${effect:x2} requires its native response.");
        return ApplyItemBump(bounds, origin);
    }
    public bool HasThrownObjectCollisionIdentity => DimitriCollisionType >= 0;
    public bool ApplyThrownObjectCollision(ReservedBraceletCollision thrown, ICollection<RoomEntitySpawn> spawns)
    {
        var data = ObjectCollisionDatabase.For(AssetRoot);
        int collision = data.ItemType(ItemId.Bracelet);
        if (!Entity.CollisionEnabled || Entity.NativeHitPending || Entity.InvincibilityCounter != 0 ||
            !RoomEntityManager.ObjectCollisionZOverlaps(CollisionZ, thrown.Z, thrown.Radius) ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(Entity.CollisionBounds, thrown.Bounds)) return false;
        if (!HasThrownObjectCollisionIdentity)
            throw new NotSupportedException($"{AssetRoot}: {Entity.GetType().Name}: thrown collision ${collision:x2} requires its original ENEMY identity.");
        if (!data.EnemyEnabled(DimitriCollisionType, collision)) return false;
        int effect = data.Effect(DimitriCollisionMode, collision);
        if (effect == CollisionEffect.None) return true;
        if (this is IItemCollisionHittableRoomEntity native)
            return native.ApplyItemCollision(RoomEntityItemCollision.ThrownObject, thrown.Bounds,
                thrown.Bounds.GetCenter(), thrown.Damage, spawns);
        if (effect == CollisionEffect.Effect1c)
        {
            // ENEMYDMG_1c publishes var2a without damage or recoil.
            Entity.DeferNativeHitStatus();
            return true;
        }
        if (effect == CollisionEffect.SwordNoKnockback)
            return ApplyNoKnockbackItemHit(thrown.Bounds.GetCenter(), thrown.Damage);
        if (effect == CollisionEffect.Bump)
            return ApplyItemBump(thrown.Bounds, thrown.Bounds.GetCenter());
        var strength = CollisionKnockback(collision, effect);
        bool accepted = combatDescriptor.Combat.ApplyDamageAfterCollision(thrown.Bounds.GetCenter(), thrown.Damage,
            strength, spawns, combatDescriptor.CountsAsEnemy);
        if (accepted) Entity.DeferNativeHitStatus();
        return accepted;
    }
    private bool ApplyItemBump(Rect2 bounds, Vector2 origin)
    {
        if (!Entity.TryApplyCollisionBump(bounds, origin, EnemyKnockbackStrength.Normal)) return false;
        Entity.DeferNativeHitStatus();
        return true;
    }
    private readonly GaleSeedEnemyMotion _gale = new(entity);
    public virtual bool GaleCaught => _gale.Active;
    GaleSeedEnemyMotion? INativeGaleMotionSource.NativeGaleMotion => _gale.Active ? _gale : null;
    protected virtual int GaleCollisionMode => DimitriCollisionMode;

    protected virtual bool BoomerangHitPending => Entity.NativeHitPending;
    protected virtual bool Stunned => false;
    protected virtual void MarkBoomerangHit() => Entity.DeferNativeHitStatus();
    protected virtual void TransformByBoomerang() => throw new NotSupportedException(
        $"Enemy${DimitriCollisionType:x2} mode${DimitriCollisionMode:x2}: boomerang effect$35 has no transformation owner.");
    protected virtual void DamageByBoomerang(BoomerangItem item, int effect, ICollection<RoomEntitySpawn> spawns)
    {
        var strength = effect == CollisionEffect.SwordLowKnockback ? EnemyKnockbackStrength.Low : effect == CollisionEffect.SwordHighKnockback ? EnemyKnockbackStrength.High : EnemyKnockbackStrength.Normal;
        if (!combatDescriptor.Combat.ApplyDamageAfterCollision(item.Position, item.Damage, strength, spawns, combatDescriptor.CountsAsEnemy))
            throw new InvalidOperationException($"Enemy${DimitriCollisionType:x2} rejected eligible boomerang damage effect${effect:x2}.");
        MarkBoomerangHit();
    }
    public virtual BoomerangCollisionResponse ApplyBoomerangCollision(BoomerangItem item, ICollection<RoomEntitySpawn> spawns)
    {
        var data = ObjectCollisionDatabase.For(AssetRoot);
        if (!item.CollisionEnabled || !data.EnemyEnabled(DimitriCollisionType, item.CollisionType) || GaleCaught ||
            !Entity.CollisionEnabled || BoomerangHitPending || Entity.InvincibilityCounter != 0 ||
            !RoomEntityManager.ObjectCollisionZOverlaps(CollisionZ, item.ZHigh, 7) ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(Entity.CollisionBounds, item.CollisionBounds)) return default;
        int effect = data.Effect(DimitriCollisionMode, item.CollisionType);
        switch (effect)
        {
            case CollisionEffect.None: return new(true, false);
            case CollisionEffect.SwordLowKnockback: case CollisionEffect.Sword: case CollisionEffect.SwordHighKnockback: case CollisionEffect.SwordNoKnockback:
                DamageByBoomerang(item, effect, spawns);
                break;
            case CollisionEffect.Effect1b:
                Entity.InvincibilityCounter = EnemyDamageStatusDatabase.Shared.BoomerangDeflection.InvincibilityCounter;
                MarkBoomerangHit();
                return new(true, true, BoomerangCollisionResponse.Midpoint(Entity.Position, item.Position));
            case CollisionEffect.Effect1c:
                MarkBoomerangHit();
                break;
            case CollisionEffect.Stun:
                var stun = EnemyDamageStatusDatabase.Shared.BoomerangStun;
                Entity.ApplyBoomerangStun(stun.StunCounter);
                Entity.InvincibilityCounter = stun.InvincibilityCounter;
                combatDescriptor.RequestSound(SoundId.SndDamageEnemy);
                break;
            case CollisionEffect.Effect35:
                TransformByBoomerang();
                break;
            default: throw new NotSupportedException($"Enemy${DimitriCollisionType:x2} mode${DimitriCollisionMode:x2}: " +
                $"objectCollisionTable column$17 effect${effect:x2} is not represented.");
        }
        return new(true, true);
    }

    public bool TryCatchGale(Rect2 hitbox, int seedZ, Func<byte> random)
    {
        if (GaleCaught || !Entity.CollisionEnabled || Entity.InvincibilityCounter != 0 ||
            !combatDescriptor.Combat.Intersects(hitbox) ||
            !RoomEntityManager.ObjectCollisionZOverlaps(CollisionZ, seedZ, 7)) return false;
        int effect = ObjectCollisionDatabase.For(AssetRoot).Effect(GaleCollisionMode, ItemCollisionType.GaleSeed);
        if (effect == CollisionEffect.Effect20) return true;
        if (effect != CollisionEffect.GaleSeed) return false;
        _seedBurning = false;
        _gale.Begin(hitbox.GetCenter(), CollisionZ, random);
        return true;
    }

    protected void BeginNativeGale(Vector2 position, Func<byte> random)
    {
        _gale.Begin(position, CollisionZ, random);
        // collisionEffect29 writes var2a=$9e. Native Gibdo/Fire Keese return
        // from that JUST_HIT dispatch before their state5 handler can run.
        Entity.DeferNativeHitStatus();
    }
    public void UpdateGale(int cameraY)
    {
        if (Entity.ConsumeNativeHitStatus()) return;
        _gale.Update(cameraY);
    }

    public bool Finished => combatDescriptor.Combat.Finished;
    public virtual bool ApplySwitchHookHit(SwitchHookItem hook, Vector2 linkPosition)
    {
        var collisions = ObjectCollisionDatabase.For(AssetRoot);
        if (!collisions.EnemyEnabled(DimitriCollisionType, ItemCollisionType.SwitchHook)) return false;
        if (!Entity.CollisionEnabled || Entity.InvincibilityCounter != 0 ||
            !RoomEntityManager.ObjectCollisionZOverlaps(CollisionZ, 0, 7) ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(Entity.CollisionBounds,hook.CollisionBounds)) return false;
        int effect = collisions.Effect(DimitriCollisionMode, ItemCollisionType.SwitchHook);
        // even a no-op collision returns out of this enemy's collision scan,
        // so Link contact is skipped for this enemy while later enemies run.
        if (effect == CollisionEffect.None) return true;
        if (effect == CollisionEffect.SwitchHook && Entity.Health > 0 && Entity is ISwitchHookEnemy target)
        {
            target.BeginSwitchHook(linkPosition);
            hook.LatchEnemy(target);
            return true;
        }
        if (TryApplySwitchHookEffect(effect, hook, linkPosition)) return true;
        throw new NotSupportedException($"Switch Hook collision for enemy ${combatDescriptor.Source?.Id:x2}:${combatDescriptor.Source?.SubId:x2} " +
            $"({combatDescriptor.Source?.Source}), effect ${effect:x2}, is not implemented; " +
            "data/ages/objectCollisionTable.s:ITEMCOLLISION_SWITCH_HOOK $0d / object_code/common/items/switchHook.s:state3.");
    }
    protected virtual bool TryApplySwitchHookEffect(int effect, SwitchHookItem hook, Vector2 linkPosition) => false;

    // collisionEffect08 applies ENEMYDMG_00 and passes the target reaction
    // bits to the hook. Keep each actor's existing JUST_HIT publication order.
    protected enum HookHitPublication
    {
        ActorOwned,
        ActorOwnedRejectPending,
        BeforeRecoil,
        AfterRecoil
    }

    protected bool ApplyLowKnockbackSwitchHookContact(int effect, SwitchHookItem hook,
        Vector2 linkPosition, HookHitPublication publication)
    {
        if (effect != CollisionEffect.SwordLowKnockback) return false;
        if ((publication is HookHitPublication.ActorOwnedRejectPending or HookHitPublication.AfterRecoil) &&
            Entity.NativeHitPending) return false;
        bool accepted = publication == HookHitPublication.BeforeRecoil
            ? Entity.TakeDeferredSwordHit(linkPosition, hook.HitDamage)
            : Entity.TakeSwordHit(linkPosition, hook.HitDamage);
        if (!accepted) return false;
        Entity.ApplySwordKnockback(linkPosition, EnemyKnockbackStrength.Low);
        if (publication == HookHitPublication.AfterRecoil) Entity.DeferNativeHitStatus();
        hook.NotifyObjectCollision();
        combatDescriptor.RequestSound(SoundId.SndDamageEnemy);
        return true;
    }

    protected bool ApplyNonDamagingSwitchHookContact(int effect, SwitchHookItem hook)
    {
        if (effect != CollisionEffect.Effect1c) return false;
        Entity.DeferNativeHitStatus();
        hook.NotifyObjectCollision();
        return true;
    }
    public virtual bool CountsAsEnemy =>
        combatDescriptor.CountsAsEnemy &&
        // enemyDie transfers its count to PART_ENEMY_DESTROYED. Preserve
        // that count until OnFinished installs the replacement; interactions
        // later in this update must not observe a temporary cleared room.
        (!combatDescriptor.Combat.Finished || Entity.HasCompletedKnockbackDeath);
    public bool IsSeedBurning => _seedBurning;
    public virtual bool FreezesDuringSeedBurn => true;
    public Vector2 SeedBurnPosition => Entity.Position;
    protected EnemyCombatDescriptor CombatDescriptor => combatDescriptor;
    // these members satisfy IBurningEnemyTarget only on adapters which already
    // opt into that interface. Do not enroll legacy enemies in the native scan.
    public virtual bool BurnTargetAlive => GodotObject.IsInstanceValid(Entity) && !Entity.IsDead;
    public Vector2 BurnPosition => Entity.Position;
    public int BurnHealth { get => Entity.Health; set => Entity.Health = value; }
    public virtual void ReleaseBurn()
    {
        // flame.s restores the live enemy's health, clears invincibility,
        // and replaces the stun duration with one final native status visit.
        Entity.InvincibilityCounter = 0;
        Entity.ApplyBoomerangStun(1);
    }

    protected bool NativeCollisionEligible(int collision, Rect2 bounds,
        IReadOnlyList<EnemyBehaviorValue> mask, bool pendingHit) =>
        !GaleCaught && !pendingHit && Entity.CollisionEnabled && Entity.InvincibilityCounter == 0 &&
        mask[collision].Value != 0 && RoomEntityManager.ObjectCollisionXYOverlaps(Entity.CollisionBounds, bounds);

    // collisionEffects.s shares status dispatch; species retain health/enable
    // bits, state-5/reservation writes and the item's collision-bit policy.
    protected virtual void BeginSeedStatus(bool ember, int damage) =>
        throw new NotSupportedException($"{combatDescriptor.Source?.Source}: ENEMY ${DimitriCollisionType:x2} has no native seed status owner.");
    protected virtual void CatchStatusGale(Vector2 origin, Func<byte> random) =>
        throw new NotSupportedException($"{combatDescriptor.Source?.Source}: ENEMY ${DimitriCollisionType:x2} has no native Gale status owner.");
    protected virtual bool SeedStatusDisablesCollision(int effect) =>
        effect is CollisionEffect.Effect20 or CollisionEffect.GaleSeed;
    protected virtual bool SeedStatusAcceptsStrongKnockback => false;
    protected virtual int SeedStatusBurnEffect => CollisionEffect.Burn;
    protected SeedCollisionResponse ApplyStatusSeedCollision(int effect, int collision,
        Rect2 bounds, Vector2 origin, SeedRecord seed, ICollection<RoomEntitySpawn> spawns,
        Func<bool> freePart, Func<byte> random)
    {
        switch (effect)
        {
            case CollisionEffect.None: return new(true, SeedHitResult.None, false);
            case CollisionEffect.Effect20: break;
            case CollisionEffect.SwordLowKnockback:
            case CollisionEffect.Sword when SeedStatusAcceptsStrongKnockback:
            case CollisionEffect.SwordHighKnockback when SeedStatusAcceptsStrongKnockback:
                ((IItemCollisionHittableRoomEntity)this).ApplyItemCollision(
                    (RoomEntityItemCollision)collision, bounds, origin, -unchecked((sbyte)seed.Damage), spawns);
                break;
            case CollisionEffect.Burn when SeedStatusBurnEffect == CollisionEffect.Burn:
            case CollisionEffect.Effect34 when SeedStatusBurnEffect == CollisionEffect.Effect34:
                BeginSeedStatus(ember: true, -unchecked((sbyte)seed.Damage));
                if (freePart()) spawns.Add(new BurningEnemySpawn((IBurningEnemyTarget)this));
                break;
            case CollisionEffect.PegasusSeed:
                BeginSeedStatus(ember: false, 0);
                combatDescriptor.RequestSound(SoundId.SndDamageEnemy);
                break;
            case CollisionEffect.GaleSeed: CatchStatusGale(origin, random); break;
            default: throw new NotSupportedException($"{combatDescriptor.Source?.Source}: ENEMY ${DimitriCollisionType:x2}:${combatDescriptor.Source?.SubId:x2}, seed collision ${collision:x2}, effect ${effect:x2} requires its native response.");
        }
        return new(true, seed.SeedItem == ItemId.MysterySeed ? SeedHitResult.ActivateRandomSeed : SeedHitResult.Activate,
            SeedStatusDisablesCollision(effect));
    }

    protected SeedCollisionResponse ApplyMaskedStatusSeedCollision(Rect2 bounds, Vector2 origin, SeedRecord seed,
        int collision, ICollection<RoomEntitySpawn> spawns, IReadOnlyList<EnemyBehaviorValue> mask,
        IReadOnlyList<EnemyBehaviorValue> effects, Func<bool> freePart, Func<byte> random)
    {
        if (!NativeCollisionEligible(collision, bounds, mask, Entity.NativeHitPending)) return default;
        return ApplyStatusSeedCollision(effects[collision].Value, collision, bounds, origin, seed, spawns, freePart, random);
    }

    protected bool TryCatchMaskedStatusGale(Rect2 bounds, int seedZ, Func<byte> random, IReadOnlyList<EnemyBehaviorValue> mask)
    {
        if (!NativeCollisionEligible(ItemCollisionType.GaleSeed, bounds, mask, Entity.NativeHitPending) ||
            !RoomEntityManager.ObjectCollisionZOverlaps(CollisionZ, seedZ, 7)) return false;
        CatchStatusGale(bounds.GetCenter(), random);
        return true;
    }

    protected SeedCollisionResponse ApplyIneffectiveSeedCollision(Rect2 bounds, SeedRecord seed, int collisionType)
    {
        if (WeaponCollisionEffect(collisionType, bounds) is not int effect) return default;
        return effect == 0 ? new(true, SeedHitResult.None, false) :
            new(true, seed.SeedItem == ItemId.MysterySeed ? SeedHitResult.ActivateRandomSeed : SeedHitResult.Activate, true);
    }

    // Moblin variants use the shared weapon collision table and
    // the same native status dispatcher; their AI retains its own stun motion.
    protected SeedCollisionResponse ApplyNativeTableSeedCollision(Rect2 bounds, Vector2 origin, SeedRecord seed,
        int collision, ICollection<RoomEntitySpawn> spawns, RoomEntityManager owner)
    {
        if (GaleCaught || Entity.NativeHitPending || WeaponCollisionEffect(collision, bounds) is not int effect)
            return default;
        if (effect == CollisionEffect.Effect1c) return new(true, SeedHitResult.ActivateRandomSeed, false);
        if (effect is CollisionEffect.SwordLowKnockback or CollisionEffect.Sword or CollisionEffect.SwordHighKnockback or CollisionEffect.SwordNoKnockback)
        {
            ApplyMeleeItemCollision(collision, bounds, origin, -unchecked((sbyte)seed.Damage), spawns);
            // The late hit writes Item.var2a. A Mystery projectile must
            // dispatch its selected seed on the next visit, like status hits.
            return new(true, seed.SeedItem == ItemId.MysterySeed ? SeedHitResult.ActivateRandomSeed : SeedHitResult.Activate, false);
        }
        return ApplyStatusSeedCollision(effect, collision, bounds, origin, seed, spawns,
            () => owner.PartSlotAvailable, () => owner.Random.Next().Value);
    }

    protected EnemyKnockbackStrength CollisionKnockback(int collision, int effect) => effect switch
    {
        // code/collisionEffects.s:collisionEffect08/09/0a select ENEMYDMG_00/04/08.
        CollisionEffect.SwordLowKnockback => EnemyKnockbackStrength.Low,
        CollisionEffect.Sword => EnemyKnockbackStrength.Normal,
        CollisionEffect.SwordHighKnockback => EnemyKnockbackStrength.High,
        _ => throw new NotSupportedException($"{combatDescriptor.Source?.Source}: ENEMY ${DimitriCollisionType:x2}:${combatDescriptor.Source?.SubId:x2}, collision ${collision:x2}, effect ${effect:x2} requires its native response.")
    };
    protected int? WeaponCollisionEffect(int collision, Rect2 bounds)
    {
        if (!Entity.CollisionEnabled || Entity.InvincibilityCounter != 0 ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(Entity.CollisionBounds, bounds)) return null;
        var data = ObjectCollisionDatabase.For(AssetRoot);
        return data.EnemyEnabled(DimitriCollisionType, collision) ? data.Effect(DimitriCollisionMode, collision) : null;
    }

    protected bool ApplyBoomerangTransformCollision(Rect2 bounds, Action hit)
    {
        int collision = ItemColumn(RoomEntityItemCollision.Boomerang);
        if (WeaponCollisionEffect(collision, bounds) is not int effect) return false;
        if (effect != CollisionEffect.Effect35)
            throw new NotSupportedException($"Enemy${DimitriCollisionType:x2} boomerang transformation requires collisionEffect35.");
        hit();
        return true;
    }
    protected bool ApplyIneffectiveWeaponCollision(int collision, Rect2 bounds, out bool reportsContact)
    {
        reportsContact = false;
        if (WeaponCollisionEffect(collision, bounds) is not int effect) return false;
        switch (effect)
        {
            case 0: return true;
            case 0x20: return true; // projectile owner consumes the hit; no enemy status changes.
            case 0x1c:
                // ENEMYDMG_1c publishes var2a (JUST_HIT) without changing
                // health, recoil, invincibility or sound. The species
                // dispatch decides whether motion continues on that visit.
                Entity.DeferNativeHitStatus();
                reportsContact = true;
                return true;
            default: throw new NotSupportedException($"Enemy${DimitriCollisionType:x2} ineffective weapon column${collision:x2}: effect${effect:x2} is not represented.");
        }
    }
    protected bool ApplySomariaBlockCollision(SomariaBlock block, int rawDamage,
        bool pendingHit, ICollection<RoomEntitySpawn> spawns, bool deferNativeStatus = true)
    {
        int type = DimitriCollisionType;
        var data = ObjectCollisionDatabase.For(AssetRoot);
        int collision = data.ItemType(0x18); // ITEM_18: the native Somaria block child.
        if (type < 0 || !block.CollisionEnabled || !Entity.CollisionEnabled ||
            pendingHit || Entity.InvincibilityCounter != 0 ||
            !data.EnemyEnabled(type, collision) ||
            !RoomEntityManager.ObjectCollisionZOverlaps(CollisionZ, block.ZHigh, 7) ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(Entity.CollisionBounds, block.CollisionBounds)) return false;
        int effect = data.Effect(DimitriCollisionMode, collision);
        switch (effect)
        {
            case CollisionEffect.None: return true;
            case CollisionEffect.Effect2d: block.Flags |= 0x20; return true;
            case CollisionEffect.Effect2f:
                // LINKDMG_30 precedes ENEMYDMG_04. Ordinary enemy initialization
                // sets var3e=$01; the block receives the enemy's raw damage,
                // without Link's ring or contact-damage policy.
                block.QueueEnemyDamage(rawDamage, 1, Entity.Position);
                ApplySomariaEnemyDamage(block, spawns);
                if (deferNativeStatus) Entity.DeferNativeHitStatus();
                return true;
            default: throw new NotSupportedException($"Enemy ${type:x2} mode ${DimitriCollisionMode:x2} Somaria effect ${effect:x2} is not represented (objectCollisionTable).");
        }
    }
    protected virtual void ApplySomariaEnemyDamage(SomariaBlock block, ICollection<RoomEntitySpawn> spawns)
    {
        if (!combatDescriptor.Combat.ApplyDamageAfterCollision(block.Position,
            -block.Damage, EnemyKnockbackStrength.Normal, spawns, combatDescriptor.CountsAsEnemy))
            throw new InvalidOperationException($"Enemy ${DimitriCollisionType:x2} rejected an eligible Somaria effect$2f damage exchange.");
    }
    protected bool SeedBurning => _seedBurning;
    protected int KillableEnemyIndex =>
        combatDescriptor.KillableEnemyIndex;
    public int CollisionZ => collisionZ?.Invoke() ?? 0;
    public virtual int DimitriCollisionMode => combatDescriptor.Source?.CollisionMode & 0x7f ?? 0;
    // special combat owners without a source collision identity are explicitly
    // excluded until they supply their native type, rather than borrowing $00.
    public virtual int DimitriCollisionType => combatDescriptor.Source?.Id ?? -1;
    // enemyLoadGraphicsAndProperties copies the species collision identity,
    // with bit7 independently owned by the live collision admission flag.
    int? INativeEnemyCombatState.NativeCollisionTypeByte => DimitriCollisionType is >= 0 and < 0x80
        ? DimitriCollisionType | (Entity.NativeCollisionEnabled ? 0x80 : 0) : null;
    public bool OverlapsMouth(Rect2 hitbox, int mouthZ) =>
        !GaleCaught && !Entity.NativeHitPending && Entity.CollisionEnabled && Entity.InvincibilityCounter == 0 &&
        RoomEntityManager.ObjectCollisionZOverlaps(CollisionZ, mouthZ, 7) &&
        RoomEntityManager.ObjectCollisionXYOverlaps(Entity.CollisionBounds, hitbox);
    public void QueueSwallow() => Entity.QueueSwallow();
    // collisionEffect1c signals both objects without damage, recoil or a sound.
    protected void HandleHarmlessLinkContact(Player player)
    {
        var collisions = ObjectCollisionDatabase.For(AssetRoot);
        if (!Entity.NativeHitPending && player.NativeObjectVulnerable &&
            collisions.EnemyEnabled(DimitriCollisionType, ItemCollisionType.Link) &&
            collisions.Effect(DimitriCollisionMode, ItemCollisionType.Link) == CollisionEffect.Effect1c &&
            player.OverlapsEnemyCollision(Entity.CollisionBounds, CollisionZ))
        {
            player.PublishNativeHarmlessContact(Entity.Position, NativeItemReactionFlags);
            OnNativeLinkHit();
        }
    }

    protected void HandleNativeLinkContact(Player player, int damageQuarters, int? contactEffect = null)
    {
        if (GaleCaught || Entity.NativeHitPending || !Entity.CollisionEnabled || !player.EnemyContactHeightOverlaps(CollisionZ)) return;
        if (player.IsUsingShield && RoomEntityManager.ObjectCollisionXYOverlaps(Entity.CollisionBounds, player.ShieldCollisionBounds))
        {
            int before = Entity.InvincibilityCounter;
            HandleLinkContactCore(player);
            if (before != Entity.InvincibilityCounter) Entity.DeferNativeHitStatus();
            return;
        }
        if (Stunned || !player.OverlapsEnemyCollision(Entity.CollisionBounds, CollisionZ)) return;
        if (contactEffect is not int effect) ApplyNativeLinkContactDamage(player, damageQuarters);
        else if (player.ApplyNativeLinkContactEffect(Entity.Position, damageQuarters, effect,
            nativeContactMask: NativeItemReactionFlags)) OnNativeLinkHit();
    }

    protected void ApplyNativeLinkContactDamage(Player player, int damageQuarters,
        RingDamageSource source = RingDamageSource.Generic)
    {
        if (player.ApplyEnemyContactDamage(Entity.Position, damageQuarters, source,
            nativeContactMask: NativeItemReactionFlags)) OnNativeLinkHit();
    }

    protected virtual void OnNativeLinkHit() => Entity.DeferNativeHitStatus();

    protected int ItemColumn(RoomEntityItemCollision item) => ObjectCollisionDatabase.For(AssetRoot).ItemColumn(item);

    protected bool ApplyNativeItemCollision(RoomEntityItemCollision collision, Rect2 bounds, Vector2 origin,
        int damage, ICollection<RoomEntitySpawn> spawns,
        IReadOnlyList<EnemyBehaviorValue> activeCollisions, IReadOnlyList<EnemyBehaviorValue> effects)
    {
        int column = ItemColumn(collision);
        if (!NativeCollisionEligible(column, bounds, activeCollisions, Entity.NativeHitPending)) return false;
        int effect = effects[column].Value;
        if (effect is CollisionEffect.None or CollisionEffect.Effect20) return true;
        var strength = CollisionKnockback(column, effect);
        return ApplySwordHit(bounds, origin, damage, strength, spawns);
    }

    public virtual void HandleLinkContact(Player player) => HandleLinkContactCore(player);

    private void HandleLinkContactCore(Player player)
    {
        if (!player.EnemyContactHeightOverlaps(CollisionZ))
            return;
        if (GaleCaught || _seedBurning && FreezesDuringSeedBurn)
            return;

        if (player.IsUsingShield &&
            combatDescriptor.Source is { } source &&
            source.ShieldBumpResponse(player.Inventory.ShieldLevel,DimitriCollisionMode,DimitriCollisionType) is
                { } response &&
            combatDescriptor.Combat.Intersects(player.ShieldCollisionBounds))
        {
            if (player.CanAcceptShieldCollision &&
                Entity.TryApplyCollisionBump(
                player.ShieldCollisionBounds,
                player.ShieldCollisionBounds.GetCenter(),
                response.EnemyStrength))
            {
                player.ApplyShieldCollisionRecoil(
                    Entity.Position,
                    response.LinkInvincibilityFrames,
                    response.LinkKnockbackFrames);
                combatDescriptor.RequestSound(SoundId.SndBombLand);
            }
            return;
        }

        // enemyCheckCollisions checks the shield before the stun byte, then
        // suppresses ordinary Link contact while the enemy remains stunned.
        if (!Stunned) combatDescriptor.Combat.HandleLinkContact(player);
    }
    protected bool ApplyNoKnockbackItemHit(Vector2 origin, int damage)
    {
        // collisionEffects.s:collisionEffect0b shares ENEMYDMG_0c across
        // item types: damage, JUST_HIT, $20 invincibility and zero recoil.
        if (!Entity.TakeDeferredNoKnockbackHit(origin, damage)) return false;
        Entity.DeferNativeHitStatus();
        combatDescriptor.RequestSound(SoundId.SndDamageEnemy);
        return true;
    }

    public virtual bool ApplyMeleeItemCollision(int collisionType, Rect2 bounds,Vector2 origin,int damage,ICollection<RoomEntitySpawn> spawns)
    {
        var data=ObjectCollisionDatabase.For(AssetRoot);
        if(!Entity.CollisionEnabled || Entity.InvincibilityCounter!=0 || Entity.NativeHitPending ||
            !data.EnemyEnabled(DimitriCollisionType, collisionType) || !combatDescriptor.Combat.Intersects(bounds)) return false;
        int effect=data.Effect(DimitriCollisionMode, collisionType);
        // even effect$00 ends this target's scan before its Link contact.
        if(effect==CollisionEffect.None) return true;
        if (effect == CollisionEffect.Bump)
            return ApplyItemBump(bounds, origin);
        if (effect == CollisionEffect.SwordNoKnockback)
            return ApplyNoKnockbackItemHit(origin, damage);
        // collisionEffect0d applies ENEMYDMG_14: zero damage, signed
        // invincibility and recoil, shared with the shovel and thrown objects.
        if (effect == CollisionEffect.Bump)
            return ApplyItemBump(bounds, origin);
        var strength = CollisionKnockback(collisionType, effect);
        bool accepted = ApplySwordHit(bounds, origin, damage, strength, spawns);
        // common damaging rows publish JUST_HIT for their status owner.
        // Species-specific responses retain their own signal lifetime.
        if (accepted) Entity.DeferNativeHitStatus();
        return accepted;
    }
    public virtual bool ApplySwordHit(
        Rect2 hitbox,
        Vector2 sourcePosition,
        int damage,
        EnemyKnockbackStrength knockbackStrength,
        ICollection<RoomEntitySpawn> spawns) =>
        (!_seedBurning || !FreezesDuringSeedBurn) &&
        combatDescriptor.Combat.ApplySwordHit(
            hitbox,
            sourcePosition,
            damage,
            knockbackStrength,
            spawns,
            deathPuffDecrementsRoomCount:
                combatDescriptor.CountsAsEnemy);
    public virtual SeedHitResult ApplySeedHit(
        Rect2 hitbox,
        Vector2 sourcePosition,
        int seedItem,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (this is ISeedCollisionTarget native)
        {
            // ITEM24 keeps its damage byte while changing collisionType. Only
            // non-Mystery seeds can reconstruct that identity from the item ID.
            if (seedItem == ItemId.MysterySeed)
                throw new InvalidOperationException($"{combatDescriptor.Source?.Source}: ENEMY ${DimitriCollisionType:x2}:${combatDescriptor.Source?.SubId:x2} requires Mystery Seed's live collision type.");
            return SeedSatchelDatabase.For(AssetRoot).TryGet(seedItem, out var seed)
                ? native.ApplySeedCollision(hitbox, sourcePosition, seed,
                    seed.Collision & ObjectCollisionFlags.TypeMask, spawns).Effect
                : SeedHitResult.None;
        }
        if (seedItem == ItemId.ScentSeed)
        {
            if (_seedBurning || !Entity.CollisionEnabled ||
                !combatDescriptor.Combat.Intersects(hitbox))
            {
                return SeedHitResult.None;
            }
            // ITEM_SCENT_SEED's standard collision-table entry is effect $08
            // with item damage $fe: two health units, normal knockback, then
            // the seed enters its non-attracting state-$03 effect.
            return combatDescriptor.Combat.ApplySwordHit(
                    hitbox,
                    sourcePosition,
                    2,
                    EnemyKnockbackStrength.Normal,
                    spawns,
                    deathPuffDecrementsRoomCount:
                        combatDescriptor.CountsAsEnemy)
                ? SeedHitResult.Activate
                : SeedHitResult.None;
        }
        return ApplySeedHit(hitbox, seedItem);
    }

    private SeedHitResult ApplySeedHit(Rect2 hitbox, int seedItem)
    {
        if (_seedBurning || !Entity.CollisionEnabled ||
            !combatDescriptor.Combat.Intersects(hitbox))
        {
            return SeedHitResult.None;
        }
        if (seedItem == ItemId.MysterySeed)
            return SeedHitResult.Activate;
        if (seedItem != ItemId.EmberSeed)
            return SeedHitResult.None;
        _seedBurning = true;
        return SeedHitResult.Ignite;
    }
    public virtual void CompleteSeedBurn(ICollection<RoomEntitySpawn> spawns)
    {
        if (!_seedBurning)
            return;
        _seedBurning = false;
        combatDescriptor.Combat.ApplyBurnHit(
            2,
            spawns,
            deathPuffDecrementsRoomCount:
                combatDescriptor.CountsAsEnemy);
    }

    protected void CancelSeedBurn() =>
        _seedBurning = false;

    protected static Vector2 CollisionMidpoint(
        Vector2 enemyPosition,
        Vector2 itemPosition)
    {
        // collisionEffects.s:createClinkInteraction uses SUB/SRA/ADD on
        // coordinate high bytes, including signed subtraction and wrapping.
        return BoomerangCollisionResponse.Midpoint(enemyPosition.Floor(), itemPosition.Floor());
    }

    public virtual bool TryTakeEnemyOutcome(out RoomEnemyOutcome outcome)
    {
        if (!combatDescriptor.Combat.Finished || _completedOutcomeTaken)
        {
            outcome = default;
            return false;
        }

        _completedOutcomeTaken = true;
        outcome = GaleCaught ? RoomEnemyOutcome.SilentDeletion(combatDescriptor.CountsAsEnemy)
            : combatDescriptor.CompletedOutcome(Entity);
        return true;
    }

    protected virtual ObjectFellInHoleKind? HoleEventKind => null;

    // enemyDie transfers the room's enemy count to the replacement part;
    // species continue to decide the exact lifecycle visit that creates it.
    protected void QueueCountedDeathPuff(ICollection<RoomEntitySpawn> spawns)
    {
        if (combatDescriptor.Combat.CreateDeathPuff() is { } puff)
            spawns.Add(puff with { DecrementsRoomCount = combatDescriptor.CountsAsEnemy });
    }

    public virtual void OnFinished(ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.TakeCompletedKnockbackDeath())
            QueueCountedDeathPuff(spawns);
        if (Entity.TakeHazardEffect() is { } hazardEffect)
        {
            spawns.Add(hazardEffect.Hazard switch
            {
                HazardType.Water or HazardType.Lava =>
                    new EnemySplashSpawn(
                        hazardEffect.Position, hazardEffect.Hazard),
                HazardType.Hole =>
                    new FallingDownHoleSpawn(hazardEffect.Position, ObjectKind: HoleEventKind),
                _ => throw new InvalidOperationException(
                    "A completed enemy hazard must be water, hole, or lava.")
            });
        }
        finished?.Invoke();
    }
}

internal enum SeedHitResult
{
    None,
    Ignite,
    Activate,
    ActivateRandomSeed,
    Consume,
    Bounce
}

internal abstract record RoomEntitySpawn(bool UpdateThisFrame = false);
internal abstract record EnemySlotSpawn() : RoomEntitySpawn
{
    internal virtual byte? NativeAllocationEnabled => null;
}
internal abstract record PartSlotSpawn() : RoomEntitySpawn;


namespace Oracles;

internal sealed class ArmosRoomEntity
    : CombatEnemyRoomEntityAdapter<ArmosCharacter>, IFixedRoomEntity,
        IItemCollisionHittableRoomEntity, ILinkSwordStateAwareRoomEntity,
        ISwordAttackerKnockbackRoomEntity, IPostObjectLinkContactRoomEntity
{
    private ArmoredSwordAttackerKnockbackProfile? _attackerKnockbackSourceCache;
    private ArmoredSwordAttackerKnockbackProfile _attackerKnockback => _attackerKnockbackSourceCache ??= BladeTrapDatabase.For(AssetRoot).ArmoredKnockback;
    private SwordActionState _swordState;
    private int _swordCollision=ItemCollisionType.L1Sword;

    public override int DimitriCollisionMode => Entity.StatueContactEnabled
        ? ObjectCollisionDatabase.For(AssetRoot).EnemyMode(EnemyId.Armos) : Entity.ActiveCollisionMode;
    public override int DimitriCollisionType => Entity.StatueContactEnabled ? EnemyId.Podoboo : EnemyId.Armos;
    public override BombchuTarget BombchuTarget => new(Entity.Record.Id, Entity.Visible, Entity.Position, Entity.CollisionBounds, Entity.Health);

    internal ArmosRoomEntity(ArmosCharacter armos, Action<int>? soundRequested = null)
        : base(
            armos,
            armos.SetTransitionDrawOffset,
            EnemyCombatDescriptor.Special(
                EnemyCombatComponent.WithContactDamage(
                    () => armos.IsDead,
                    () => armos.CollisionBounds,
                    armos.TakeDamageWithoutKnockback,
                    _ => false,
                    armos.OverlapsLink,
                    () => armos.Position,
                    armos.Record.DamageQuarters,
                    () => armos.IsDead && !armos.DiedInHazard
                        ? new EnemyDeathPuffSpawn(armos.Position, EnemyId: EnemyId.Armos, SourceEnemy: armos)
                        : null,
                    armos.ApplySwordKnockback),
                countsAsEnemy: true,
                killableEnemyIndex: 0,
                completedOutcome: RoomEnemyOutcome.EnemyDieUncounted,
                soundRequested: soundRequested,
                source: new(armos.AssetRoot, EnemyId.Armos, 0x80,
                    ObjectCollisionDatabase.For(armos.AssetRoot).EnemyMode(EnemyId.Armos), 0, 0,
                    "object_code/common/enemies/armos.s:armos_spawnArmosAtPosition")))
    {
    }

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns) => Entity.UpdateFrame();

    public override void HandleLinkContact(Player player)
    {
        if (!Entity.StatueContactEnabled)
        {
            HandleNativeLinkContact(player, Entity.Record.DamageQuarters);
            return;
        }

        // armos_uninitialized borrows the Podoboo mask but retains the original
        // Armos mode. Link-only contact publishes JUST_HIT with no damage,
        // even on invisible flicker frames.
        var collisions = ObjectCollisionDatabase.For(AssetRoot);
        if (!Entity.NativeHitPending && player.NativeObjectVulnerable &&
            collisions.EnemyEnabled(DimitriCollisionType, ItemCollisionType.Link) &&
            collisions.Effect(DimitriCollisionMode, ItemCollisionType.Link) == CollisionEffect.Effect1c &&
            player.OverlapsEnemyCollision(Entity.CollisionBounds, CollisionZ))
        {
            player.PublishNativeHarmlessContact(Entity.Position, NativeItemReactionFlags);
            Entity.MarkNativeLinkContact();
        }
    }

    protected override void OnNativeLinkHit() => Entity.MarkNativeLinkContact();

    public void SetLinkSwordState(SwordActionState state, int swordLevel,int? itemCollisionType=null)
    {
        _swordState = state;
        _swordCollision = itemCollisionType??SwordCollision.Type(state,swordLevel);
    }

    public override bool ApplySwordHit(
        Rect2 hitbox,
        Vector2 sourcePosition,
        int damage,
        EnemyKnockbackStrength knockbackStrength,
        ICollection<RoomEntitySpawn> spawns)
    {
        int collisionType = _swordCollision;
        if (collisionType == ItemCollisionType.BiggoronSword)
        {
            RequireCollisionEffect(collisionType, CollisionEffect.SwordLowKnockback);
            bool accepted = base.ApplySwordHit(hitbox, sourcePosition, damage,
                EnemyKnockbackStrength.Low, spawns);
            if (accepted)
            {
                Entity.DeferNativeHitStatus();
                CombatDescriptor.RequestSound(SoundId.SndDamageEnemy);
            }
            return accepted;
        }
        int expectedEffect = _swordState == SwordActionState.Spin
            ? CollisionEffect.Effect16
            : CollisionEffect.Effect15;
        RequireCollisionEffect(collisionType, expectedEffect);
        if (!Entity.CollisionEnabled ||
            !hitbox.Intersects(Entity.CollisionBounds) ||
            !Entity.TakeArmoredHit())
        {
            return false;
        }
        spawns.Add(new EnemyClinkSpawn(CollisionMidpoint(
            Entity.Position, sourcePosition)));
        return true;
    }

    public bool TryGetSwordAttackerKnockback(
        EnemyKnockbackStrength strength,
        out SwordAttackerKnockback response)
    {
        int frames = strength switch
        {
            EnemyKnockbackStrength.Low => _attackerKnockback.LowFrames,
            EnemyKnockbackStrength.Normal => _attackerKnockback.NormalFrames,
            EnemyKnockbackStrength.High => _attackerKnockback.HighFrames,
            _ => 0
        };
        response = new SwordAttackerKnockback(Entity.Position, frames);
        return frames != 0;
    }

    public bool ApplyItemCollision(
        RoomEntityItemCollision collision,
        Rect2 hitbox,
        Vector2 sourcePosition,
        int damage,
        ICollection<RoomEntitySpawn> spawns)
    {
        return collision switch
        {
            RoomEntityItemCollision.Bomb => ApplyDamage(
                ItemColumn(collision), CollisionEffect.SwordNoKnockback, hitbox, sourcePosition, damage, spawns),
            RoomEntityItemCollision.ThrownObject => ApplyHarmless(
                collision, CollisionEffect.Effect1c, hitbox),
            RoomEntityItemCollision.SwordBeam => ApplyHarmless(
                collision, CollisionEffect.Effect20, hitbox),
            RoomEntityItemCollision.ExpertPunch => ApplyHarmless(
                collision, CollisionEffect.None, hitbox),
            _ => false
        };
    }

    public override SeedHitResult ApplySeedHit(
        Rect2 hitbox,
        Vector2 sourcePosition,
        int seedItem,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (!Entity.CollisionEnabled ||
            !hitbox.Intersects(Entity.CollisionBounds))
        {
            return SeedHitResult.None;
        }
        switch (seedItem)
        {
            case ItemId.EmberSeed:
                RequireCollisionEffect(ItemCollisionType.EmberSeed, CollisionEffect.Effect20);
                return Entity.InvincibilityCounter == 0
                    ? SeedHitResult.Activate
                    : SeedHitResult.None;
            case ItemId.ScentSeed:
                return ApplyDamage(
                    ItemCollisionType.ScentSeed,
                    CollisionEffect.SwordNoKnockback,
                    hitbox,
                    sourcePosition,
                    damage: 2,
                    spawns)
                        ? SeedHitResult.Activate
                        : SeedHitResult.None;
            case ItemId.MysterySeed:
                return ApplyDamage(
                    ItemCollisionType.MysterySeed,
                    CollisionEffect.Effect35,
                    hitbox,
                    sourcePosition,
                    damage: 0x7f,
                    spawns)
                        ? SeedHitResult.Activate
                        : SeedHitResult.None;
            default:
                return SeedHitResult.None;
        }
    }

    private bool ApplyDamage(
        int collisionType,
        int expectedEffect,
        Rect2 hitbox,
        Vector2 sourcePosition,
        int damage,
        ICollection<RoomEntitySpawn> spawns)
    {
        RequireCollisionEffect(collisionType, expectedEffect);
        if (expectedEffect == CollisionEffect.SwordNoKnockback)
        {
            if (!RoomEntityManager.ObjectCollisionXYOverlaps(hitbox, Entity.CollisionBounds) ||
                !Entity.TakeDeferredNoKnockbackHit(sourcePosition, damage)) return false;
            Entity.DeferNativeHitStatus();
            CombatDescriptor.RequestSound(SoundId.SndDamageEnemy);
            return true;
        }
        return CombatDescriptor.Combat.ApplySwordHit(
            hitbox,
            sourcePosition,
            damage,
            EnemyKnockbackStrength.None,
            spawns,
            deathPuffDecrementsRoomCount: true);
    }

    private bool ApplyHarmless(
        RoomEntityItemCollision collision,
        int expectedEffect,
        Rect2 hitbox)
    {
        RequireCollisionEffect(ItemColumn(collision), expectedEffect);
        return Entity.CollisionEnabled &&
            Entity.InvincibilityCounter == 0 &&
            hitbox.Intersects(Entity.CollisionBounds) &&
            collision == RoomEntityItemCollision.SwordBeam;
    }

    private void RequireCollisionEffect(int collisionType, int expectedEffect)
    {
        int effect = ObjectCollisionDatabase.For(AssetRoot).Effect(Entity.ActiveCollisionMode, collisionType);
        if (effect != expectedEffect)
            throw new InvalidOperationException(
                $"{AssetRoot}: ENEMYCOLLISION_ACTIVE_RED_ARMOS ${Entity.ActiveCollisionMode:x2} " +
                $"item collision ${collisionType:x2} maps to effect ${effect:x2}; runtime requires ${expectedEffect:x2}.");
    }
}

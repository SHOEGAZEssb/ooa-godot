
namespace Oracles;

internal sealed class ArmMimicRoomEntity
    : CombatEnemyRoomEntityAdapter<ArmMimicCharacter>, IFixedRoomEntity,
        IScreenTransitionPreloadRoomEntity, IItemCollisionHittableRoomEntity,
        IExpertPunchHittableRoomEntity, IPostObjectMeleeCollisionRoomEntity
{
    public bool MeleeReportsContact => true;


    internal ArmMimicRoomEntity(
        ArmMimicCharacter mimic,
        EnemyCombatSourceDescriptor combatSource,
        Action<int> soundRequested)
        : base(
            mimic,
            mimic.SetTransitionDrawOffset,
            EnemyCombatDescriptor.WithContactDamage(
                combatSource,
                mimic,
                mimic.Record.DamageQuarters,
                mimic.TakeDeferredSwordHit,
                mimic.TakeBurnHit,
                mimic.ApplySwordKnockback,
                soundRequested))
    { }

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame(
            frame.Player.LinkMovementAngle,
            frame.Player.FacingVector);

    public ScreenTransitionPresentation PrepareForScreenTransition(
        ICollection<RoomEntitySpawn> spawns) =>
        Entity.PrepareForScreenTransition();

    public bool ApplyExpertPunch(
        Rect2 hitbox,
        Vector2 sourcePosition,
        int damage,
        ICollection<RoomEntitySpawn> spawns)
    {
        RequireCollisionEffect(ItemCollisionType.ExpertPunch, CollisionEffect.SwordHighKnockback);
        return ApplyDamage(
            hitbox,
            sourcePosition,
            damage,
            EnemyKnockbackStrength.High,
            spawns);
    }

    public bool ApplyItemCollision(
        RoomEntityItemCollision collision,
        Rect2 hitbox,
        Vector2 sourcePosition,
        int damage,
        ICollection<RoomEntitySpawn> spawns)
    {
        (int effect, EnemyKnockbackStrength strength) = collision switch
        {
            RoomEntityItemCollision.ExpertPunch =>
                (0x0a, EnemyKnockbackStrength.High),
            RoomEntityItemCollision.ThrownObject =>
                (0x09, EnemyKnockbackStrength.Normal),
            RoomEntityItemCollision.Bomb =>
                (0x0a, EnemyKnockbackStrength.High),
            RoomEntityItemCollision.SwordBeam =>
                (0x08, EnemyKnockbackStrength.Low),
            _ => throw new ArgumentOutOfRangeException(
                nameof(collision), collision,
                "Arm Mimic received an unknown direct item collision.")
        };
        RequireCollisionEffect(ItemColumn(collision), effect);
        return ApplyDamage(
            hitbox, sourcePosition, damage, strength, spawns);
    }

    public override SeedHitResult ApplySeedHit(
        Rect2 hitbox,
        Vector2 sourcePosition,
        int seedItem,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (!Entity.CollisionEnabled || Entity.InvincibilityCounter != 0 ||
            !CombatDescriptor.Combat.Intersects(hitbox))
        {
            return SeedHitResult.None;
        }

        switch (seedItem)
        {
            case ItemId.EmberSeed: // Ember Seed -> collisionEffect27 / burn.
                RequireCollisionEffect(ItemCollisionType.EmberSeed, CollisionEffect.Burn);
                return base.ApplySeedHit(
                    hitbox, sourcePosition, seedItem, spawns);
            case ItemId.ScentSeed: // Scent Seed -> collisionEffect08 / low recoil.
                RequireCollisionEffect(ItemCollisionType.ScentSeed, CollisionEffect.SwordLowKnockback);
                return ApplyDamage(
                    hitbox,
                    sourcePosition,
                    damage: 2,
                    EnemyKnockbackStrength.Low,
                    spawns)
                        ? SeedHitResult.Activate
                        : SeedHitResult.None;
            case ItemId.MysterySeed: // Mystery Seed -> collisionEffect35 / forced death.
                RequireCollisionEffect(ItemCollisionType.MysterySeed, CollisionEffect.Effect35);
                return ApplyDamage(
                    hitbox,
                    sourcePosition,
                    damage: 0x7f,
                    EnemyKnockbackStrength.None,
                    spawns)
                        ? SeedHitResult.Activate
                        : SeedHitResult.None;
            default:
                return SeedHitResult.None;
        }
    }

    private bool ApplyDamage(
        Rect2 hitbox,
        Vector2 sourcePosition,
        int damage,
        EnemyKnockbackStrength strength,
        ICollection<RoomEntitySpawn> spawns) =>
        CombatDescriptor.Combat.ApplySwordHit(
            hitbox,
            sourcePosition,
            damage,
            strength,
            spawns,
            deathPuffDecrementsRoomCount:
                CombatDescriptor.CountsAsEnemy);

    private void RequireCollisionEffect(int collisionType, int expectedEffect)
    {
        var table = ObjectCollisionDatabase.For(AssetRoot);
        int mode = table.EnemyMode(EnemyId.ArmMimic);
        int effect = table.Effect(mode, collisionType);
        if (effect != expectedEffect)
            throw new InvalidOperationException($"{AssetRoot} ArmMimic mode ${mode:x2} item ${collisionType:x2} maps to ${effect:x2}, expected ${expectedEffect:x2}.");
    }
}

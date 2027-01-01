
namespace Oracles;

internal sealed class ArrowDarknutRoomEntity(ArrowDarknutCharacter enemy,
    EnemyCombatSourceDescriptor source, Action<int> soundRequested)
    : CombatEnemyRoomEntityAdapter<ArrowDarknutCharacter>(enemy, enemy.SetTransitionDrawOffset,
        EnemyCombatDescriptor.WithContactDamage(source, enemy, enemy.Record.DamageQuarters,
            enemy.TakeDeferredSwordHit, enemy.TakeBurnHit, enemy.ApplySwordKnockback,
            soundRequested), collisionZ: () => enemy.ZFixed >> 8),
        IFixedRoomEntity, IPostObjectMeleeCollisionRoomEntity, ILinkSwordStateAwareRoomEntity, IScreenTransitionPreloadRoomEntity,
        IItemCollisionHittableRoomEntity, IExpertPunchHittableRoomEntity, ISomariaBlockCollisionRoomEntity, IBoomerangCollisionRoomEntity
{
    public bool MeleeReportsContact => true;
    private int _swordCollision = ItemCollisionType.L1Sword;
    public override void HandleLinkContact(Player player) => HandleNativeLinkContact(player, Entity.Record.DamageQuarters);
    public bool ApplySomariaBlockCollision(SomariaBlock block, ICollection<RoomEntitySpawn> spawns) =>
        ApplySomariaBlockCollision(block, Entity.Record.RawDamage, Entity.NativeHitPending, spawns);
    public void SetLinkSwordState(SwordActionState state, int level,int? itemCollisionType=null) => _swordCollision = itemCollisionType??SwordCollision.Type(state, level);
    public override bool ApplySwordHit(Rect2 hitbox, Vector2 origin, int damage,
        EnemyKnockbackStrength strength, ICollection<RoomEntitySpawn> spawns) =>
        Hit(_swordCollision, hitbox, origin, damage, spawns);
    public bool ApplyItemCollision(RoomEntityItemCollision collision, Rect2 hitbox, Vector2 origin,
        int damage, ICollection<RoomEntitySpawn> spawns) => Hit(ItemColumn(collision), hitbox, origin, damage, spawns);
    public bool ApplyExpertPunch(Rect2 hitbox, Vector2 origin, int damage, ICollection<RoomEntitySpawn> spawns) =>
        Hit(ItemCollisionType.ExpertPunch, hitbox, origin, damage, spawns);

    private bool Hit(int collision, Rect2 hitbox, Vector2 origin, int damage, ICollection<RoomEntitySpawn> spawns)
    {
        int effect = EnemyWeaponTables.For(AssetRoot).ArrowDarknutCollisionEffects[collision].Value;
        EnemyKnockbackStrength strength = effect switch
        {
            CollisionEffect.SwordLowKnockback => EnemyKnockbackStrength.Low,
            CollisionEffect.Sword => EnemyKnockbackStrength.Normal,
            CollisionEffect.SwordHighKnockback => EnemyKnockbackStrength.High,
            _ => throw new InvalidOperationException($"arrowDarknut.s: collision ${collision:x2} effect ${effect:x2} is unsupported.")
        };
        return base.ApplySwordHit(hitbox, origin, damage, strength, spawns);
    }

    public override SeedHitResult ApplySeedHit(Rect2 hitbox, Vector2 origin, int seed,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (!Entity.CollisionEnabled || Entity.InvincibilityCounter != 0 || !hitbox.Intersects(Entity.CollisionBounds))
            return SeedHitResult.None;
        if (seed == 0x21)
            return Hit(ItemCollisionType.ScentSeed, hitbox, origin, 2, spawns) ? SeedHitResult.Activate : SeedHitResult.None;
        // collision row $20 ignores fire; mystery seeds retain the shared effect.
        return seed == 0x24 ? SeedHitResult.Activate : SeedHitResult.None;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        int angle = Entity.UpdateFrame(frame.Player.Position, frame.ScentSeedTarget, frame.Counter, magneticTarget: frame.Player);
        if (angle >= 0) spawns.Add(new EnemyArrowSpawn(Entity.Position, angle));
    }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.State == ArrowMoblinState.Uninitialized) Entity.UpdateFrame(Vector2.Zero);
        return ScreenTransitionPresentation.Visible;
    }
}

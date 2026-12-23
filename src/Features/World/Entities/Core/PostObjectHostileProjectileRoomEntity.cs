namespace Oracles;

// PART $18/$1a share the source collision masks and defer their bounce
// until the next eligible PART dispatch after a sword or shield contact.
internal class PostObjectHostileProjectileRoomEntity<TProjectile>(TProjectile projectile, int partId)
    : HostileProjectileRoomEntity<TProjectile>(projectile), IPostObjectLinkContactRoomEntity,
        IPostObjectMeleeCollisionRoomEntity, ILinkSwordStateAwareRoomEntity
    where TProjectile : TransitionOffsetNode2D, IHostileProjectile, ILinkContactEntity
{
    private int _swordCollision = ItemCollisionType.L1Sword;
    public bool MeleeReportsContact => true;
    public SwordContactFlags MeleeContactFlags => SwordContactFlags.Part;
    public void HandleLinkContact(Player player) => Entity.HandleLinkContact(player);

    public void SetLinkSwordState(SwordActionState state, int swordLevel, int? itemCollisionType = null) =>
        _swordCollision = itemCollisionType ?? SwordCollision.Type(state, swordLevel);

    public override bool ApplySwordHit(Rect2 hitbox, Vector2 sourcePosition, int damage,
        EnemyKnockbackStrength strength, ICollection<RoomEntitySpawn> spawns) =>
        ObjectCollisionDatabase.For(AssetRoot).PartEnabled(partId, _swordCollision) &&
        RoomEntityManager.ObjectCollisionXYOverlaps(Entity.CollisionBounds, hitbox) &&
        Entity.DeflectWithSword();
}

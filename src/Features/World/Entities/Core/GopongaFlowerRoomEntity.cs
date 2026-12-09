
namespace Oracles;

internal sealed class GopongaFlowerRoomEntity(GopongaFlowerCharacter enemy,
    EnemyCombatSourceDescriptor source, Action<int> soundRequested)
    : CombatEnemyRoomEntityAdapter<GopongaFlowerCharacter>(enemy, enemy.SetTransitionDrawOffset,
        EnemyCombatDescriptor.WithContactDamage(source, enemy, enemy.Record.DamageQuarters,
            enemy.TakeSwordHit, enemy.TakeBurnHit, enemy.ApplySwordNoKnockback,
            soundRequested)),
        IFixedRoomEntity, IScreenTransitionPreloadRoomEntity, ILinkSwordStateAwareRoomEntity,
        IItemCollisionHittableRoomEntity, IExpertPunchHittableRoomEntity, IPostObjectMeleeCollisionRoomEntity
{
    public bool MeleeReportsContact => true;
    public bool RequiresFirstScrollUpdate => Entity.InitializationPending;
    private int _swordCollision = ItemCollisionType.L1Sword;
    public void SetLinkSwordState(SwordActionState state, int level,int? itemCollisionType=null) => _swordCollision = itemCollisionType??SwordCollision.Type(state, level);
    public override bool ApplySwordHit(Rect2 hitbox, Vector2 origin, int damage,
        EnemyKnockbackStrength strength, ICollection<RoomEntitySpawn> spawns) =>
        Hit(_swordCollision, hitbox, origin, damage);
    public bool ApplyItemCollision(RoomEntityItemCollision collision, Rect2 hitbox, Vector2 origin,
        int damage, ICollection<RoomEntitySpawn> spawns) => Hit(ItemColumn(collision), hitbox, origin, damage);
    public bool ApplyExpertPunch(Rect2 hitbox, Vector2 origin, int damage, ICollection<RoomEntitySpawn> spawns) =>
        Hit(ItemCollisionType.ExpertPunch, hitbox, origin, damage);

    private bool Hit(int collision, Rect2 hitbox, Vector2 origin, int damage)
    {
        if (!Entity.CollisionEnabled || Entity.NativeHitPending || Entity.InvincibilityCounter != 0 || !hitbox.Intersects(Entity.CollisionBounds)) return false;
        int effect = ObjectCollisionDatabase.For(AssetRoot).Effect(DimitriCollisionMode, collision);
        if (effect == CollisionEffect.SwordNoKnockback) return ApplyNoKnockbackItemHit(origin, damage);
        if (effect == CollisionEffect.Effect1c)
        {
            // ENEMYDMG_1c publishes contact without damage, sound or a clink interaction.
            Entity.DeferNativeHitStatus();
            return true;
        }
        if (effect is CollisionEffect.None or CollisionEffect.Effect20) return false;
        throw new InvalidOperationException($"gopongaFlower.s collision ${collision:x2}: unsupported effect ${effect:x2}.");
    }

    public override SeedHitResult ApplySeedHit(Rect2 hitbox, Vector2 origin, int seed,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (!Entity.CollisionEnabled || Entity.InvincibilityCounter != 0 || !hitbox.Intersects(Entity.CollisionBounds)) return SeedHitResult.None;
        // $23's satchel entries are no-op ($20); only a fire projectile uses
        // effect $34. Shooter flames use the same free-flame owner as Zoras.
        if (seed != 0x20) return SeedHitResult.None;
        base.ApplySwordHit(hitbox, origin, 0x7f, EnemyKnockbackStrength.None, spawns);
        return SeedHitResult.Activate;
    }
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Entity.UpdateFrame(spawns);
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Entity.PrepareForScreenTransition();
        return ScreenTransitionPresentation.Visible;
    }
}

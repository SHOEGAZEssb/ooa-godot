
namespace Oracles;

internal sealed class SubterrorBossRoomEntity(SubterrorBoss boss, RoomEntityManager world)
    : DungeonBossRoomEntity<SubterrorBoss>(boss,
        new(boss.AssetRoot, boss.Record.Id, boss.Record.SubId,
            ObjectCollisionDatabase.For(boss.AssetRoot).EnemyMode(boss.Record.Id), 0, 0,
            "subterror.s:enemyCode72"), world, () => boss.ZFixed >> 8, true,
        contactDamage: boss.Record.DamageQuarters), IShovelHittableRoomEntity, IPlayerRestriction
{
    public override int DimitriCollisionMode => Entity.NativeCollisionMode;
    protected override bool NativeShovelCollisionEnabled => Entity.ShovelCollisionModeActive;

    // enemyBoss_dead sets wDisableLinkCollisionsAndMenu, not wDisabledObjects.
    // The global death owner already handles the menu; Link can still move/use items.
    public bool DisablesSword => Entity.IntroActive;
    public bool DisablesItems => DisablesSword;
    public bool DisablesMovement => DisablesSword;
    public bool DisablesMenus => DisablesSword;

    public override void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns)
    {
        Entity.UpdateFrame(frame.Player, spawns);
    }


    public override void HandleLinkContact(Player player) =>
        HandleNativeLinkContact(player, Entity.Record.DamageQuarters);

    public bool ApplyShovelHit(Rect2 hitbox, Vector2 sourcePosition) =>
        Entity.TryApplyShovelHit(hitbox, sourcePosition);
}

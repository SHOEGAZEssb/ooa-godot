namespace Oracles;

internal sealed class ShadowHagBossRoomEntity(ShadowHagBoss boss, RoomEntityManager world)
    : DungeonBossRoomEntity<ShadowHagBoss>(boss,
        new(boss.AssetRoot, boss.Record.Id, boss.Record.SubId,
            ObjectCollisionDatabase.For(boss.AssetRoot).EnemyMode(boss.Record.Id), 0, 0,
            "shadowHag.s:enemyCode7a"), world, () => boss.ZFixed >> 8, true,
        contactDamage: boss.Record.DamageQuarters), IPlayerRestriction, IRoomEntity
{
    public override int DimitriCollisionType => Entity.Vulnerable ? Entity.Record.Id : EnemyId.Podoboo;
    public override int DimitriCollisionMode => ObjectCollisionDatabase.For(Entity.AssetRoot).EnemyMode(DimitriCollisionType);

    // The source wDisabledObjects=$01 freezes the entire Link update, including animation.
    public bool FreezesPlayerUpdates => Entity.IntroActive;
    public bool DisablesSword => Entity.IntroActive;
    public bool DisablesItems => DisablesSword;
    public bool DisablesMovement => DisablesSword;
    public bool DisablesMenus => DisablesSword;
    void IRoomEntity.OnRetired() => Entity.RetireIntroInput();

    public override void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame(frame.Player, frame.Counter, spawns, frame.LinkTarget ?? frame.Player.EnemyContactPosition, World);

    public override ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Entity.PrepareForScreenTransition();
        return ScreenTransitionPresentation.Hidden;
    }

    public override void HandleLinkContact(Player player) => HandleNativeLinkContact(player, Entity.Record.DamageQuarters);
}

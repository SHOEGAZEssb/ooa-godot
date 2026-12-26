
namespace Oracles;

internal sealed class SwoopBossRoomEntity(SwoopBoss boss)
    : DungeonBossRoomEntity<SwoopBoss>(boss,
        new(boss.AssetRoot, boss.Record.Id, boss.Record.SubId,
            ObjectCollisionDatabase.For(boss.AssetRoot).EnemyMode(boss.Record.Id), 0, 0,
            "swoop.s:enemyCode71"), boss.World, () => boss.ZFixed >> 8, true,
        contactDamage: boss.Record.DamageQuarters), IPlayerRestriction
{
    // enemyBoss_beginMiniboss clears wDisabledObjects and wMenuDisabled
    // as soon as the introductory text closes, before the first wing flap.
    public bool DisablesSword => Entity.IntroControlsLocked;
    public bool DisablesItems => DisablesSword;
    public bool DisablesMovement => DisablesSword;
    public bool DisablesMenus => DisablesSword;

    public override void HandleLinkContact(Player player) =>
        HandleNativeLinkContact(player, Entity.Record.DamageQuarters);

    public override void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame(frame.Player, spawns);
}

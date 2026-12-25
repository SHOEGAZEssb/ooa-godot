namespace Oracles;

internal sealed class GiantGhiniBossRoomEntity(GiantGhiniBoss boss)
    : DungeonBossRoomEntity<GiantGhiniBoss>(boss,
        new(boss.AssetRoot, boss.Record.Id, boss.Record.SubId,
            ObjectCollisionDatabase.For(boss.AssetRoot).EnemyMode(boss.Record.Id), 0, 0,
            "giantGhini.s:enemyCode70"), boss.World, () => boss.ZHigh, true, contactDamage: boss.Record.DamageQuarters), IPlayerRestriction
{
    public bool DisablesSword => false;
    public bool DisablesItems => Entity.State is GiantGhiniBossBossState.IntroWait or
        GiantGhiniBossBossState.IntroFlicker;
    public bool DisablesMovement => DisablesItems;
    public bool DisablesMenus => DisablesItems;

    public override void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame(frame.Player, spawns);
}

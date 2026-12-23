namespace Oracles;

// mode $0e ignores normal weapon damage. Only PART $3f decrements health.
internal sealed class SeasonsKingMoblinRoomEntity(SeasonsKingMoblin actor, EnemyCombatSourceDescriptor source,
    RoomEntityManager world) : DungeonBossRoomEntity<SeasonsKingMoblin>(actor, source, world, () => 0, true),
    IBoomerangCollisionRoomEntity
{
    public override void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame(frame, spawns);
}

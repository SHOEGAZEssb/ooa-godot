
namespace Oracles;

internal sealed class KingMoblinMinionRoomEntity(KingMoblinMinion actor)
    : RoomEntityAdapter<KingMoblinMinion>(actor,actor.SetTransitionDrawOffset, NativeObjectPool.Enemy), IFixedRoomEntity, IRoomEntityLifetime, IRoomEnemyCounterEntity, INativeObjectGraphicsInitialization
{
    public bool Finished => Entity.IsDead;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => Entity.InitializationPending
        ? EnemyDefinitionDatabase.For(AgesGameContent.AssetRoot).GraphicsHeader(0x56) : null;
    public bool CountsAsEnemy => false;
    public void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns) => Entity.UpdateFrame(frame,spawns);
}

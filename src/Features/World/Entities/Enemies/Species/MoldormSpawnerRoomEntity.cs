
namespace Oracles;

internal sealed class MoldormSpawnerRoomEntity(MoldormSpawnerCharacter spawner, RoomEntityManager owner)
    : RoomEntityAdapter<MoldormSpawnerCharacter>(spawner, spawner.SetTransitionDrawOffset, NativeObjectPool.Enemy),
        IFixedRoomEntity, IRoomEntityLifetime, IRoomEnemyCounterEntity,
        IScreenTransitionPreloadRoomEntity, IUpdatesDuringDialogueRoomEntity,
        IUpdatesDuringRoomEntityFreeze, INativeEnemySlotIdentity
{
    EnemyCombatSourceDescriptor? INativeEnemySlotIdentity.Source => Entity.Source;
    public bool Finished => Entity.IsDead;
    public bool CountsAsEnemy => Entity.CountsAsEnemy;
    public bool UpdatesDuringDialogue => Entity.State == 0;
    public bool UpdatesDuringRoomEntityFreeze => Entity.State == 0;
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Entity.UpdateFrame(spawns, owner.EnemySlots.ReadPublishedEnabled(this));
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.State == 0) Entity.UpdateFrame(spawns, owner.EnemySlots.ReadPublishedEnabled(this));
        return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }
}


namespace Oracles;

// Declared INTERACTION allocation; dispatch orchestration stays in validation.
internal sealed class InteractionSlotValidationEntity(StationaryDebrisEffect actor,
    Action<InteractionSlotValidationEntity> dispatch)
    : RoomEntityAdapter<StationaryDebrisEffect>(actor, actor.SetTransitionDrawOffset, NativeObjectPool.Interaction),
        IFixedRoomEntity, IRoomEntityLifetime, IUpdatesDuringDialogueRoomEntity
{
    internal int Updates { get; private set; }
    public bool Finished { get; set; }
    public bool UpdatesDuringDialogue => Updates == 0;
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        Updates++;
        dispatch(this);
    }
}

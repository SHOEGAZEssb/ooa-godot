
namespace Oracles;

internal sealed class EraOrSeasonInfoRoomEntity(EraOrSeasonInfoDisplay display)
    : RoomEntityAdapter<EraOrSeasonInfoDisplay>(
        display,
        display.SetTransitionDrawOffset, NativeObjectPool.Interaction),
        INativeInteractionRoomEntity,
        IFixedRoomEntity,
        IRoomEntityLifetime,
        IAlwaysUpdateDuringScreenTransitionRoomEntity,
        IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, INativeObjectGraphicsInitialization
{
    public bool Finished => Entity.Finished;
    public byte? PendingGraphicsHeader => Entity.PendingGraphicsHeader;

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame();

    public void UpdateDuringScreenTransition(RoomEntityFrame frame) => Entity.UpdateFrame();

}

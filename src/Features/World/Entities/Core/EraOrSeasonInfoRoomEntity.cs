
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
    // Source state zero requests graphics at its physical slot visit even when
    // the banner was allocated after the arrival flag was consumed.
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => Entity.PendingGraphicsHeader;

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame();

    public void UpdateDuringScreenTransition(RoomEntityFrame frame) => Entity.UpdateFrame();

}

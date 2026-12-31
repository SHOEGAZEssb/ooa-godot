
namespace Oracles;

internal sealed class StatueEyeballRoomEntity(StatueEyeball eye, RoomEntityManager owner)
    : RoomEntityAdapter<StatueEyeball>(eye, eye.SetTransitionDrawOffset, NativeObjectPool.Interaction),
        IFixedRoomEntity, IScreenTransitionPreloadRoomEntity, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
        INativeObjectGraphicsInitialization, INativeInteractionRoomEntity
{
    private NativeInteractionState? _slot;

    public bool NativeInitializationPending => !Entity.Initialized;
    public void BindNativeInteractionSlot(int slot)
    {
        _slot = new(owner.RuntimeState, slot);
        // statueEyeball.s @spawnChild obtains a free slot before writing ID.
        _slot[0x40] = 1;
    }

    public void ReleaseNativeInteractionSlot()
    {
        _slot?.Clear();
        _slot = null;
    }

    bool INativeObjectGraphicsInitialization.GraphicsOnlyOnRoomArrival => false;
    byte? INativeObjectGraphicsInitialization.PendingGraphicsHeader => Entity.PendingGraphicsHeader;

    public bool UpdatesDuringDialogue => !Entity.Initialized;
    public bool UpdatesDuringRoomEntityFreeze => !Entity.Initialized;
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        // statueEyeball.s:$e2:$02 admits state zero but only tracks during
        // ordinary scroll mode. Fade/loading passes keep the native pupil XY.
        if (!Entity.Initialized || (owner.RuntimeState.ReadField("wScrollMode") & 1) != 0)
            Entity.UpdateFrame(frame.Player);
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(
        ICollection<RoomEntitySpawn> spawns)
    {
        Entity.PrepareForScreenTransition();
        return ScreenTransitionPresentation.Visible;
    }
}

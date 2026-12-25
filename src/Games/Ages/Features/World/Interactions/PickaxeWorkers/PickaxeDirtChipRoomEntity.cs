namespace Oracles;

// fallingRock.s:$92:$06 initializes the always-update bit and still
// integrates its flight when an ordinary room dispatch is suspended.
internal sealed class PickaxeDirtChipRoomEntity(PickaxeDirtChip chip)
    : FixedEffectRoomEntityAdapter<PickaxeDirtChip>(chip, NativeObjectPool.Interaction),
        INativeInteractionRoomEntity, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
        IAlwaysUpdateDuringScreenTransitionRoomEntity, IScreenTransitionPreloadRoomEntity
{
    public bool NativeInitializationPending => !Entity.StateInitialized;
    public void UpdateDuringScreenTransition(RoomEntityFrame frame) => Entity.UpdateFrame();
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) Entity.UpdateFrame();
        return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }
}

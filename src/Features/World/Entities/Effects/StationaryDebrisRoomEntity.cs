
namespace Oracles;

// breakTileDebris.s sets the always-update bit for INTERAC$05 subids with
// bit 1 clear. Spark/Whisp use subid$02, which has ordinary eligibility. Outgoing
// enabled=$02 does not delete this interaction before its terminal frame.
internal sealed class StationaryDebrisRoomEntity(StationaryDebrisEffect effect)
    : FixedEffectRoomEntityAdapter<StationaryDebrisEffect>(effect, NativeObjectPool.Interaction),
        IUpdatesDuringDialogueRoomEntity,
        IUpdatesDuringRoomEntityFreeze,
        IAlwaysUpdateDuringScreenTransitionRoomEntity,
        IScreenTransitionPreloadRoomEntity, INativeInteractionCounter2RoomEntity
{
    public bool UpdatesDuringDialogue => !Entity.Initialized || Entity.AlwaysUpdates;
    public bool UpdatesDuringRoomEntityFreeze => UpdatesDuringDialogue;
    // smog.s can write Interaction.counter2 ($47) on this puff's page.
    // breakTileDebris.s never reads it: lifetime uses animParameter instead.
    internal byte Counter2Alias { get; private set; }
    public void WriteCounter2Alias(int value) => Counter2Alias = unchecked((byte)value);

    public void UpdateDuringScreenTransition(RoomEntityFrame frame)
    {
        if (UpdatesDuringDialogue) Entity.UpdateFrame();
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(
        ICollection<RoomEntitySpawn> spawns)
    {
        if (!Entity.Initialized)
            Entity.UpdateFrame();
        return Entity.Visible
            ? ScreenTransitionPresentation.Visible
            : ScreenTransitionPresentation.Hidden;
    }
}


namespace Oracles;

internal sealed class GashaSpotRoomEntity(GashaSpotInteraction interaction)
    : RoomEntityAdapter<GashaSpotInteraction>(
        interaction, interaction.SetTransitionDrawOffset, NativeObjectPool.Interaction),
        IFixedRoomEntity, INativeInteractionRoomEntity, INativeAButtonRoomEntity,
        IPlayerRestriction, IRoomEntityLifetime,
        IScreenTransitionPreloadRoomEntity
{
    public bool DisablesSword => Entity.RestrictsPlayer;
    public bool DisablesItems => Entity.RestrictsPlayer;
    public bool DisablesMovement => Entity.RestrictsPlayer;
    public bool DisablesMenus => Entity.RestrictsPlayer;
    public bool DisablesRingTransformations => Entity.RestrictsPlayer;
    public bool Finished => Entity.Finished;
    public bool NativeInitializationPending => Entity.State == InteractionState.Initializing;
    public void BindNativeInteractionSlot(int slot) => Entity.BindSlot(slot);
    public void ReleaseNativeInteractionSlot() => Entity.ReleaseSlot();

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame(frame.Player);

    public ScreenTransitionPresentation PrepareForScreenTransition(
        ICollection<RoomEntitySpawn> spawns) =>
        Entity.PrepareForScreenTransition();

    public bool TryQueueAButton(Player player) => Entity.TryQueueAButton(player);
}

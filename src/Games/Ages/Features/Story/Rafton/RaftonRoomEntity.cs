
namespace Oracles;

internal sealed class RaftonRoomEntity : NpcTalkRoomEntity, IScreenTransitionPreloadRoomEntity
{
    internal RaftonRoomEntity(RaftonCharacter rafton) : base(rafton, NativeObjectPool.Interaction, scriptSensitive: true) =>
        NpcCharacterRoomEntityAdapter.InitializePresentation(rafton);

    public ScreenTransitionPresentation PrepareForScreenTransition(
        ICollection<RoomEntitySpawn> spawns) =>
        NpcCharacterRoomEntityAdapter.PreparePresentation(Npc);
}

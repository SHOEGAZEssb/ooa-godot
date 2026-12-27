namespace Oracles;

// impaNpc.s:$01 uses the shared native state-zero admission and generic
// conversation; its facing update has no cooldown.
internal sealed class PastImpaRoomEntity(NpcCharacter npc) : NpcRoomEntity(npc, deleteInactiveScripted: true)
{
    public override void CompleteStoryInitialization()
    {
        base.CompleteStoryInitialization();
        Entity.ShowInitializedPresentation();
    }

    protected override void AdvanceNpc(RoomEntityFrame frame) =>
        Entity.FaceLinkImmediatelyAndAnimateAsNpcOneUpdate(frame.Player);
}

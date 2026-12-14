namespace Oracles;

internal sealed class FamilyNpcRoomEntity(NpcCharacter npc) : FamilyActorRoomEntity(npc)
{
    protected override void AdvanceActor(RoomEntityFrame frame)
    {
        Script?.Advance(frame.Player);
        Entity.AdvanceAnimationUpdates(1);
        Entity.PreventPlayerPassing(frame.Player);
        Entity.UpdateDrawPriority(frame.Player.Position, withTerrainEffects: true);
    }
}


namespace Oracles;

// script-created character interactions animate with the normal NPC renderer.
// Solidity and talking are opt-in because objectSetVisible82-only actors and
// followers do neither, while initialized NPC scripts call objectMarkSolidPosition.
internal class CutsceneNpcRoomEntity(NpcCharacter npc, bool talkable, bool solid,
    Func<NpcCharacter, TasNpcSlotSnapshot>? diagnostics = null)
    : NpcCharacterRoomEntityAdapter(npc, npc.SetTransitionDrawOffset),
        IVariableRoomEntity, IRoomBlocker, ITalkTarget, ITasNpcSlotState
{
    TasNpcSlotSnapshot? ITasNpcSlotState.CaptureNativeNpcSlot() => diagnostics?.Invoke(Entity);
    public virtual void Update(double delta, Player player) => Entity.UpdateNpc(delta, player.Position);
    public bool BlocksLink(Vector2 linkCenter) => solid && Entity.BlocksLinkCenter(linkCenter);
    public NpcCharacter? FindTalkTarget(Player player) =>
        talkable && Entity.CanTalkTo(player) ? Entity : null;
}

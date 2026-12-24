namespace Oracles;

/// <summary>Native interaction allocation without graphics, animation or NPC conversation.</summary>
internal class NativeLogicOnlyRoomEntity(NpcCharacter npc, OracleRuntimeState memory, Player player,
    Action<NativeNpcRoomEntity, Player>? initialize = null)
    : NativeNpcRoomEntity(npc, memory, player,
        _ => throw new InvalidOperationException("Logic-only interaction has no animation."),
        _ => throw new InvalidOperationException("Logic-only interaction has no NPC dialogue."), initialize)
{
    protected override void AdvanceNpc(RoomEntityFrame frame) { }
}

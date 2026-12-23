namespace Oracles;

/// <summary>
/// A graphics-free interaction that polls its original state-zero condition
/// until it deletes itself. The physical slot remains owned while waiting.
/// </summary>
internal sealed class NativeStateZeroInteractionRoomEntity(
    NpcCharacter npc, OracleRuntimeState memory, Player player, Func<bool> complete)
    : NativeNpcRoomEntity(npc, memory, player,
        _ => throw new InvalidOperationException("State-zero logic has no animation."),
        _ => throw new InvalidOperationException("State-zero logic has no dialogue."))
{
    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (complete()) Delete();
        else Initialized = false;
        return false;
    }

    protected override void AdvanceNpc(RoomEntityFrame frame) { }
}

namespace Oracles;

/// <summary>
/// Dispatches an event-owned script through its original physical NPC slot,
/// respecting the shared graphics, state-zero, dialogue and object-pass gates.
/// Source-specific initialization and script tails are supplied by the host.
/// </summary>
internal sealed class NativeEventScriptNpcRoomEntity : NativeNpcRoomEntity
{
    private readonly Func<NativeEventScriptNpcRoomEntity, bool> _initialize;
    private readonly Action<NativeEventScriptNpcRoomEntity> _advance;

    internal NativeEventScriptNpcRoomEntity(NpcCharacter npc, OracleRuntimeState memory, Player player,
        Func<byte?> graphics, Func<NativeEventScriptNpcRoomEntity, bool> initialize,
        Action<NativeEventScriptNpcRoomEntity> advance)
        : base(npc, memory, player, _ => npc.Record.DownAnimation, _ => npc.Message)
    {
        _initialize = initialize;
        _advance = advance;
        InitializationGraphics = graphics;
        npc.ClearNativeVisibility();
    }

    protected override int InitialNativeTextId => 0;

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
        => _initialize(this);

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        _advance(this);
        return true;
    }
}

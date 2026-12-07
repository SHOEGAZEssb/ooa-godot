namespace Oracles;

// miscellaneous1.s:d4MinibossRoom ($6b:$1d) parses the door and dark-room part once.
internal sealed class SeasonsTorchPuzzleRoomEntity(RoomSession rooms, OracleRoomData room,
    NativeObjectInstruction source, Func<DarkRoomState> initialize) : INativeInteractionRoomEntity,
    IFixedRoomEntity, IRoomEntityLifetime,
        IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, IScreenTransitionPreloadRoomEntity
{
    private DarkRoomState? _torches;
    private NativeInteractionState _state = null!;
    public bool Finished { get; private set; }
    public bool NativeInitializationPending => !Finished && _state[0x44] == 0;
    public bool UpdatesDuringDialogue => NativeInitializationPending;
    public bool UpdatesDuringRoomEntityFreeze => NativeInitializationPending;
    public Node2D? PresentationNode => null;
    public void SetTransitionDrawOffset(Vector2 offset) { }

    public void BindNativeInteractionSlot(int slot)
    {
        _state = new(rooms.RuntimeState, slot);
        _state.Clear();
        _state[0x40] = 1;
        _state[0x41] = source.Id;
        _state[0x42] = source.SubId;
        _state.Position = new(source.X, source.Y);
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Initialize();
        return ScreenTransitionPresentation.Hidden;
    }

    private void Initialize()
    {
        if (!NativeInitializationPending) return;
        _state[0x44] = 1;
        if (rooms.SaveData.HasRoomFlag(room.Group, room.Id, OracleSaveData.RoomFlag80))
            Finished = true;
        else
            _torches = initialize();
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) { Initialize(); return; }
        if (_torches?.LitCount != 2) return;
        rooms.SaveData.SetRoomFlag(room.Group, room.Id, OracleSaveData.RoomFlag80);
        Finished = true;
    }
}

namespace Oracles;

// miscellaneous1.s:permanentlyRemovableObjects uses yh as a packed layout index and xh as a room flag.
internal sealed class SeasonsRemovableObject(SeasonsGameplaySession session, OracleRoomData room,
    NativeObjectInstruction source) : INativeInteractionRoomEntity, IFixedRoomEntity,
    IScreenTransitionPreloadRoomEntity, IRoomEntityLifetime
{
    internal const byte SubId = 0x0b;
    private const int Enabled = 0x40, Id = 0x41, Variant = 0x42, OriginalTile = 0x43, State = 0x44;
    private const int ScrollMode01 = 0x01;
    private NativeInteractionState _state = null!;
    private readonly byte _position = checked((byte)source.Y), _mask = checked((byte)source.X);
    public bool Finished { get; private set; }
    public bool NativeInitializationPending => !Finished && _state[State] == 0;
    public Node2D? PresentationNode => null;
    public void SetTransitionDrawOffset(Vector2 offset) { }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns) =>
        ScreenTransitionPresentation.Hidden;

    public void BindNativeInteractionSlot(int slot)
    {
        _state = new(session.Memory, slot);
        _state.Clear();
        _state[Enabled] = 1;
        _state[Id] = source.Id;
        _state[Variant] = source.SubId;
        _state.Position = new(_mask, _position);
    }

    public void ReleaseNativeInteractionSlot()
    {
        if (!Finished) Delete();
    }

    private void Delete()
    {
        // A later interaction can reuse this page before end-of-frame cleanup.
        _state.Clear();
        Finished = true;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if ((session.Memory.ReadField("wScrollMode") & ScrollMode01) == 0)
        {
            if (!NativeInitializationPending) Delete();
            return;
        }
        if (NativeInitializationPending)
        {
            if (session.Save.HasRoomFlag(room.Group, room.Id, _mask))
            {
                Delete();
                return;
            }
            _state[OriginalTile] = room.ReadNativeLayoutByte(_position, session.Memory);
            _state[State] = 1;
            return;
        }
        if (room.ReadNativeLayoutByte(_position, session.Memory) == _state[OriginalTile]) return;
        session.Save.SetRoomFlag(room.Group, room.Id, _mask);
        Delete();
    }
}

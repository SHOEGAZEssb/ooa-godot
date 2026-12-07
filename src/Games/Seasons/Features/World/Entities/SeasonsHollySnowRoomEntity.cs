namespace Oracles;

// holly.s:$70:$01 stays in state zero and examines the live exterior layout.
internal sealed class SeasonsHollySnowRoomEntity(SeasonsGameplaySession session, OracleRoomData room,
    NativeObjectInstruction source) : INativeInteractionRoomEntity, IFixedRoomEntity,
    IScreenTransitionPreloadRoomEntity, IRoomEntityLifetime
{
    private NativeInteractionState _state = null!;
    public bool Finished { get; private set; }
    public bool NativeInitializationPending => !Finished;
    public Node2D? PresentationNode => null;
    public void SetTransitionDrawOffset(Vector2 offset) { }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns) =>
        ScreenTransitionPresentation.Hidden;

    public void BindNativeInteractionSlot(int slot)
    {
        _state = new(session.Memory, slot);
        _state.Clear();
        _state[0x40] = 1;
        _state[0x41] = source.Id;
        _state[0x42] = source.SubId;
        _state.Position = new(source.X, source.Y);
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if ((session.Memory.ReadField("wScrollMode") & 1) == 0) return;
        if ((_state[0x40] & 3) == 2 || session.Entities.IsOutgoingEntity(this))
        {
            Finished = true;
            return;
        }
        // findTileInRoom/backwardsSearch: exactly four $d9 tiles clears the flag.
        session.Save.SetGlobalFlag(SeasonsGlobalFlag.AllHollysSnowShovelled, room.Layout.AsSpan().Count((byte)0xd9) != 4);
    }
}

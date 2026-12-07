namespace Oracles;

// specialWarp.s:specialWarp_subid0 uses the stump jump and then the tile warp.
internal sealed class SeasonsChimneyRoomEntity(OracleRuntimeState memory, OracleRoomData room,
    NativeObjectInstruction source) : INativeInteractionRoomEntity, IFixedRoomEntity,
    IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity
{
    private NativeInteractionState _state = null!;
    public bool Finished { get; private set; }
    public bool NativeInitializationPending => !Finished && _state[0x44] == 0;
    public Node2D? PresentationNode => null;
    public void SetTransitionDrawOffset(Vector2 offset) { }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns) =>
        ScreenTransitionPresentation.Hidden;

    public void BindNativeInteractionSlot(int slot)
    {
        _state = new(memory, slot);
        _state.Clear();
        _state[0x40] = 1;
        _state[0x41] = source.Id;
        _state[0x42] = source.SubId;
        _state.Position = new(source.X, source.Y);
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        byte position = (byte)room.GetPackedPosition(_state.Position);
        if (_state[0x44] == 0)
        {
            if ((memory.ReadField("wScrollMode") & 1) == 0) return;
            _state[0x44] = 1;
            // Both native writes touch only wRoomLayout. Keep the roof graphics and collision.
            byte collision = room.GetTerrainInfo(_state.Position).Collision;
            room.SetPackedLayoutWithoutGraphics(position, 0x20);
            room.SetPackedTileCollision(position, collision);
        }
        if (memory.ReadField("wActiveTilePos") != position || memory.ReadField("wLinkInAir") != 0 ||
            frame.Player.TopDownAirborne || frame.Player.LedgeJumpPhase != LedgeJumpState.None) return;
        room.SetPackedLayoutWithoutGraphics(position, 0xeb);
        memory.SetField("wDisabledObjects", 0x81);
        Finished = true;
    }
}

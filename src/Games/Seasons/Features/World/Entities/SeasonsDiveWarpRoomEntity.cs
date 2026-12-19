namespace Oracles;

// specialWarp_subidD writes a fixed falling destination outside table_52a4.
internal sealed class SeasonsDiveWarpRoomEntity(OracleRuntimeState memory, OracleRoomData room,
    NativeObjectInstruction source, Action<Warp> requestWarp) : INativeInteractionRoomEntity,
    IFixedRoomEntity, IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity
{
    internal const int SubId = 0x0d;
    private const int RadiusPixels = 2, DestinationGroup = 5, DestinationRoom = 0x12, DestinationTile = 0x29;
    private NativeInteractionState _state = null!;
    public bool Finished { get; private set; }
    public bool NativeInitializationPending => !Finished && _state[0x44] == 0;
    public Node2D? PresentationNode => null;
    public void SetTransitionDrawOffset(Vector2 offset) { }

    public void BindNativeInteractionSlot(int slot)
    {
        _state = new(memory, slot);
        _state.Clear();
        _state[0x40] = 1;
        _state[0x41] = source.Id;
        _state[0x42] = source.SubId;
        _state.Position = new(source.X, source.Y);
    }

    public void ReleaseNativeInteractionSlot() => _state.Clear();

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Initialize();
        return ScreenTransitionPresentation.Hidden;
    }

    private void Initialize()
    {
        _state[0x44] = 1;
        _state[0x66] = _state[0x67] = RadiusPixels;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        // unlike Ages $1f:$00, state zero falls through to the dive check.
        if (NativeInitializationPending) Initialize();
        if (!frame.Player.CanTriggerDiveWarp) return;
        Vector2 radius = new(_state[0x67], _state[0x66]);
        if (!Player.EnemyCollisionOverlaps(frame.Player.Position, new Rect2(_state.Position - radius, radius * 2))) return;
        requestWarp(new(room.Group, room.Id, room.GetPackedPosition(_state.Position), 0, WarpSourceTransition.FadeOut,
            DestinationGroup, DestinationRoom, DestinationTile, 0, WarpDestinationTransition.Fall,
            DirectFadeOut: true, NativeSource: source.Source));
        Finished = true;
    }
}

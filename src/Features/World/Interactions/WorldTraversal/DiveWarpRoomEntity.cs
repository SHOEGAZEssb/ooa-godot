namespace Oracles;

// Both games' $1f diving handlers allocate a physical interaction and use
// the same contact test. Ages additionally unpacks its source coordinates
// and route index during state zero, then returns before checking contact.
internal sealed class DiveWarpRoomEntity(OracleRuntimeState memory, int id, int subId,
    Vector2 birthPosition, int radiusPixels, Vector2? unpackedPosition,
    Func<Vector2, Warp> destination, Action<Warp> requestWarp) : INativeInteractionRoomEntity,
    IFixedRoomEntity, IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity
{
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
        _state[0x41] = id;
        _state[0x42] = subId;
        _state.Position = birthPosition;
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
        _state[0x66] = _state[0x67] = radiusPixels;
        if (unpackedPosition is Vector2 center)
        {
            _state[0x43] = _state[0x4d]; // source xh stores the Ages route index.
            _state.SetPositionHighBytes(center);
        }
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        // unlike Ages $1f:$00, state zero falls through to the dive check.
        if (NativeInitializationPending)
        {
            Initialize();
            if (unpackedPosition is not null) return;
        }
        if (!frame.Player.CanTriggerDiveWarp) return;
        Vector2 radius = new(_state[0x67], _state[0x66]);
        if (!Player.EnemyCollisionOverlaps(frame.Player.Position, new Rect2(_state.Position - radius, radius * 2))) return;
        requestWarp(destination(_state.Position));
        Finished = true;
    }
}

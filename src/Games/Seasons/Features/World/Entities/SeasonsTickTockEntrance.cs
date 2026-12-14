namespace Oracles;

// miscellaneous1.s: tickTockSecretEntrance ($6b:$1b). The live tile
// determines when the stairs appear. wccaa controls the breakable drop.
internal sealed class SeasonsTickTockEntrance(SeasonsGameplaySession session, OracleRoomData room,
    NativeObjectInstruction source) : INativeInteractionRoomEntity, IFixedRoomEntity,
    IScreenTransitionPreloadRoomEntity, IRoomEntityLifetime
{
    internal const byte SubId = 0x1b;
    private const byte Soil = 0x04, Stairs = 0xe7;
    private readonly Vector2 _position = new(source.X, source.Y);
    public bool NativeInitializationPending { get; private set; } = true;
    public bool Finished { get; private set; }
    public Node2D? PresentationNode => null;
    public void SetTransitionDrawOffset(Vector2 offset) { }

    private void Initialize()
    {
        if (room.GetMetatile(_position) != Soil) return;
        session.Memory.SetField("wccaa", (byte)room.GetPackedPosition(_position));
        NativeInitializationPending = false;
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Initialize();
        return ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending)
        {
            Initialize();
            return;
        }
        if ((session.Memory.ReadField("wScrollMode") & 1) == 0 || room.GetMetatile(_position) == Soil) return;

        byte packed = (byte)room.GetPackedPosition(_position);
        session.Memory.SetField("wEnteredWarpPosition", packed);
        if (session.Rooms.TrySetTile(packed, Stairs)) session.Entities.OnRoomTileChanged();
        session.Entities.OnSoundRequested(SoundId.SndSolvePuzzle);
        Finished = true;
    }
}

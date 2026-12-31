
namespace Oracles;

/// <summary>INTERAC_TILE_FILLER $25, walking the yellow endpoint over blue floor.</summary>
internal sealed partial class TileFillerRoomEntity : Node2D, IRoomEntity, IFixedRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    private readonly OracleRoomData _room;
    private readonly DungeonInteractionDatabase _data;
    private readonly Action<int> _playSound;
    private readonly Func<byte, byte, bool> _setTile;
    private readonly Func<Vector2, bool> _createPuff;
    private bool _initialized;
    private int _endpoint;

    public Node2D Node => this;
    public bool UpdatesDuringDialogue => !_initialized;
    public bool UpdatesDuringRoomEntityFreeze => !_initialized;
    internal int Endpoint => _endpoint;
    internal int NativeState => _initialized ? 1 : 0;

    internal TileFillerRoomEntity(DungeonObjectRecord record, OracleRoomData room, DungeonInteractionDatabase data,
        Action<int> playSound, Func<byte, byte, bool> setTile, Func<Vector2, bool> createPuff)
    {
        _room = room;
        _data = data;
        _playSound = playSound;
        _setTile = setTile;
        _createPuff = createPuff;
        Position = record.Position;
        _endpoint = room.GetPackedPosition(Position);
        Name = "TileFiller";
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        // RoomEntityManager supplies the SCROLLMODE_01 gameplay boundary;
        // this handler must not initialize in a destination preload.
        if (!_initialized)
        {
            _initialized = true;
            SetTile(_endpoint, _data.Constant("yellow-floor"));
            // getFreeInteractionSlot runs before state1 fallthrough; failure
            // leaves the initialized owner alive without retrying the puff.
            _createPuff(Position);
        }
        Vector2 link = OracleObjectMath.ToPixelPosition(frame.Player.Position);
        int packed = (((int)link.Y + 5) & 0xf0) | (((int)link.X >> 4) & 15);
        int delta = (packed - _endpoint) & 0xff;
        if (delta is not (1 or 0xff or 0x10 or 0xf0) || _room.GetMetatile(Point(packed)) != _data.Constant("blue-floor"))
            return;
        int previous = _endpoint;
        _endpoint = packed;
        SetTile(previous, _data.Constant("red-floor"));
        SetTile(packed, _data.Constant("yellow-floor"));
        _playSound(SoundId.SndGetSeed);
    }

    private void SetTile(int packed, int tile)
    {
        _setTile((byte)packed, (byte)tile);
    }

    private static Vector2 Point(int packed) => new((packed & 15) * 16 + 8, (packed >> 4) * 16 + 8);
    public void SetTransitionDrawOffset(Vector2 offset) { }
}

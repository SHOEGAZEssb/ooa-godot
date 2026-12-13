namespace Oracles;

// PART_HOLES_FLOORTRAP $0a:$00. Probe up/down before left/right, using
// var30 even after the tile at the current position has been replaced.
internal sealed partial class HallwayFloorTrap(RoomEntityManager world, RoomSession rooms, OracleRoomData room)
    : Node2D, IRoomEntity, IFixedRoomEntity, IRoomEntityLifetime
{
    internal const int StartSignal = 0xccbf;
    private const int Interval = 8, Stride = 16;
    private const byte Cracked = 0x4d, Hole = 0xf3, BlankHole = 0xf4;
    private byte _position = 0x72, _floor;
    private int _counter;
    public Node2D Node => this;
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    public bool Finished { get; private set; }
    public void SetTransitionDrawOffset(Vector2 offset) { }
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (_counter == 0)
        {
            _floor = room.GetPackedStorageMetatile(_position);
            _counter = Interval;
            return;
        }
        if (world.RuntimeState.ReadWramByte(StartSignal) == 0 || --_counter != 0) return;
        _counter = Interval;
        world.BreakCrackedFloor(rooms, _position, _floor == Cracked ? Hole : BlankHole);
        Finished = !(Probe(-Stride) || Probe(Stride) || Probe(-1) || Probe(1));
    }

    private bool Probe(int delta)
    {
        byte next = unchecked((byte)(_position + delta));
        if (room.ReadNativeLayoutByte(next, world.RuntimeState) != _floor) return false;
        _position = next;
        return true;
    }
}

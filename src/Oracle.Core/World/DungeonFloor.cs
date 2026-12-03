namespace Oracle.Core;

/// <summary>A native 8×8 dungeon floor. Empty cells do not connect rooms.</summary>
public sealed class DungeonFloor
{
    private const int Width = 8;
    public const int CellCount = Width * Width;
    private readonly byte[] _rooms;

    public DungeonFloor(ReadOnlySpan<byte> rooms)
    {
        if (rooms.Length != CellCount)
            throw new InvalidDataException("A dungeon floor needs 64 room cells.");
        _rooms = rooms.ToArray();
    }

    public ReadOnlySpan<byte> Rooms => _rooms;
    internal int Occurrences(byte room) => Rooms.Count(room);

    /// <summary>Resolve a room's neighbor by floor position, not by room number.</summary>
    public byte? Neighbor(byte room, ScreenEdge direction)
    {
        var index = room == 0 ? -1 : Array.IndexOf(_rooms, room);
        if (index < 0)
            return null;
        var (x, y) = (index % Width, index / Width);
        (x, y) = direction switch
        {
            ScreenEdge.Up => (x, y - 1),
            ScreenEdge.Right => (x + 1, y),
            ScreenEdge.Down => (x, y + 1),
            ScreenEdge.Left => (x - 1, y),
            _ => throw new ArgumentOutOfRangeException(nameof(direction)),
        };
        if ((uint)x >= Width || (uint)y >= Width)
            return null;
        var neighbor = _rooms[y * Width + x];
        return neighbor == 0 ? null : neighbor;
    }
}

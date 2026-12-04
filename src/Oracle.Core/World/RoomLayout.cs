namespace Oracle.Core;

/// <summary>Immutable source metatile indices, including the original large-room row stride.</summary>
public sealed class RoomLayout
{
    public const int MetatileSize = 16;
    public const int LargeColumns = 15;
    public const int LargeRows = 11;
    public const int LargePixelWidth = LargeColumns * MetatileSize;
    public const int LargePixelHeight = LargeRows * MetatileSize;

    private readonly byte[] _tiles;

    public RoomLayout(bool large, ReadOnlySpan<byte> tiles)
    {
        IsLarge = large;
        if (tiles.Length != Stride * Height)
            throw new InvalidDataException($"Layout has {tiles.Length} bytes; expected {Stride * Height}.");

        _tiles = tiles.ToArray();
    }

    public bool IsLarge { get; }
    public int Width => IsLarge ? LargeColumns : 10;
    public int Stride => IsLarge ? 16 : 10;
    public int Height => IsLarge ? LargeRows : 8;

    public byte TileAt(int x, int y)
    {
        if ((uint)x >= Width)
            throw new ArgumentOutOfRangeException(nameof(x));
        if ((uint)y >= Height)
            throw new ArgumentOutOfRangeException(nameof(y));

        return _tiles[y * Stride + x];
    }

    internal RoomLayout ReplaceRun(int x, int y, int count, byte metatile)
    {
        if (x < 0 || x + count > Width || (uint)y >= Height || count <= 0)
            throw new InvalidDataException("A room-load tile run would extend outside the room.");
        var tiles = _tiles.ToArray();
        tiles.AsSpan(y * Stride + x, count).Fill(metatile);
        return new RoomLayout(IsLarge, tiles);
    }

    internal byte TileAtStored(int x, int y) => _tiles[y * Stride + x];

    internal void WriteStorage(BinaryWriter writer) => writer.Write(_tiles);
}

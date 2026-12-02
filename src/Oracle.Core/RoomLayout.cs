namespace Oracle.Core;

/// <summary>Immutable source metatile indices, including the original large-room row stride.</summary>
public sealed class RoomLayout
{
    private readonly byte[] _tiles;

    public RoomLayout(bool large, ReadOnlySpan<byte> tiles)
    {
        IsLarge = large;
        if (tiles.Length != Stride * Height)
            throw new InvalidDataException($"Layout has {tiles.Length} bytes; expected {Stride * Height}.");

        _tiles = tiles.ToArray();
    }

    public bool IsLarge { get; }
    public int Width => IsLarge ? 15 : 10;
    public int Stride => IsLarge ? 16 : 10;
    public int Height => IsLarge ? 11 : 8;

    public byte TileAt(int x, int y)
    {
        if ((uint)x >= Width)
            throw new ArgumentOutOfRangeException(nameof(x));
        if ((uint)y >= Height)
            throw new ArgumentOutOfRangeException(nameof(y));

        return _tiles[y * Stride + x];
    }

    internal void WriteStorage(BinaryWriter writer) => writer.Write(_tiles);
}

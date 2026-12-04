namespace Oracle.Core;

/// <summary>Native Link tile classifications, independent of wall collision bytes.</summary>
public sealed class RoomTerrain
{
    private readonly byte[] _tiles;

    private RoomTerrain(byte[] tiles) => _tiles = tiles;

    internal static RoomTerrain FromTiles(byte[] tiles)
    {
        if (tiles.Length != 192)
            throw new ArgumentException("Expected 192 native room cells.", nameof(tiles));
        return new(tiles);
    }

    public ReadOnlySpan<byte> Types => _tiles;

    /// <summary>Link checks the tile five pixels below his origin.</summary>
    internal static int TileUnder(WalkingPosition position) => TileAt(position, yOffset: 5);

    internal static int TileAt(WalkingPosition position, int yOffset = 0)
        => (((position.Y >> 8) + yOffset) & 0xf0) | (position.X >> 12);

    internal LinkTerrain At(int tile) => (LinkTerrain)TypeAt(tile);

    internal byte TypeAt(int tile) => (uint)tile < 192 ? _tiles[tile] : (byte)0;

    internal RoomTerrain Replace(int tile, LinkTerrain surface)
    {
        var copy = (byte[])_tiles.Clone();
        copy[tile] = (byte)surface;
        return new(copy);
    }

    public static RoomTerrain Read(Stream source, Game game, RoomEntry entry)
    {
        var bytes = new byte[12 + 192];
        try
        {
            source.ReadExactly(bytes);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated room terrain.", error);
        }

        if (source.ReadByte() != -1 || !bytes.AsSpan(0, 4).SequenceEqual("ORTR"u8) || bytes[4] != 1)
            throw new InvalidDataException("Invalid room terrain format or size.");

        if (bytes[5] != (byte)game || bytes[6] != entry.Layout.Group || bytes[7] != entry.Layout.Index ||
            bytes[8] != entry.Variant || bytes[9] != entry.Tileset.Mapping ||
            bytes[10] != entry.Tileset.Graphics || bytes[11] != entry.Tileset.Palette)
            throw new InvalidDataException("Room terrain does not match the resolved entrance.");
        return new RoomTerrain(bytes[12..]);
    }
}


internal enum LinkTerrain : byte
{
    Normal = 0,
    Pit = 1,
    WarpPit = 2,
    CrackedFloor = 3,
    Vines = 4,
    Grass = 5,
    Stairs = 6,
    Water = 7,
    ConveyorUp = 9,
    ConveyorRight = 10,
    ConveyorDown = 11,
    ConveyorLeft = 12,
    Spikes = 0x0d,
    Ice = 0x0f,
    Lava = 0x10,
    SeaWater = 0x17,
    Whirlpool = 0x18,
}

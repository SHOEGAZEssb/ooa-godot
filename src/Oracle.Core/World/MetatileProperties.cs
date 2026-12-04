namespace Oracle.Core;

/// <summary>Reusable native collision and terrain classifications for a tileset's metatile IDs.</summary>
public sealed class MetatileProperties
{
    private readonly byte[] _values;

    private MetatileProperties(byte[] values) => _values = values;

    public static string Key(RoomTilesetSelection selection) => $"{selection.Tileset.Mapping:x2}{selection.CollisionIndex:x2}";

    public static MetatileProperties Read(Stream source, Game game, RoomTilesetSelection selection)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(4).AsSpan().SequenceEqual("ORMT"u8) || reader.ReadByte() != 1
            || reader.ReadByte() != (byte)game || reader.ReadByte() != selection.Tileset.Mapping
            || reader.ReadByte() != selection.CollisionIndex)
            throw new InvalidDataException("This metatile table does not match the selected tileset.");
        var values = reader.ReadBytes(512);
        if (values.Length != 512 || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid metatile property table length.");
        return new(values);
    }

    /// <summary>Resolve the native collision bits when a script changes a metatile.</summary>
    public byte CollisionFor(byte metatile) => _values[metatile];

    /// <summary>Resolve the native terrain classification for a metatile.</summary>
    public byte TerrainFor(byte metatile) => _values[256 + metatile];

    /// <summary>Compose the native 16-column working buffers from an imported layout.</summary>
    public (RoomCollision Collision, RoomTerrain Terrain) Compose(RoomLayout layout, bool largeLogicalGroup)
    {
        var collisions = new byte[192];
        var terrain = new byte[192];
        for (var y = 0; y < 12; y++)
        for (var x = 0; x < 16; x++)
        {
            var tile = x < layout.Stride && y < layout.Height ? layout.TileAtStored(x, y) : (byte)0;
            var slot = y * 16 + x;
            terrain[slot] = _values[256 + tile];
            if (y < 11)
                collisions[slot] = CollisionFor(tile);
            if (y < 11 && x == 15 || largeLogicalGroup && y == 11 ||
                !largeLogicalGroup && (y == 8 || y < 11 && x == 10))
                collisions[slot] = 0xff;
        }
        return (RoomCollision.FromTiles(collisions), RoomTerrain.FromTiles(terrain));
    }
}

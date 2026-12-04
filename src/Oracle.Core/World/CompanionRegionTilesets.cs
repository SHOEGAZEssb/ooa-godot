namespace Oracle.Core;

/// <summary>Ages region tilesets and physical layouts selected by the chosen animal.</summary>
public sealed class CompanionRegionTilesets
{
    private readonly Dictionary<(byte Room, byte Companion), TilesetFields> _rows;

    private CompanionRegionTilesets(Dictionary<(byte Room, byte Companion), TilesetFields> rows) => _rows = rows;

    public static CompanionRegionTilesets Read(Stream source)
    {
        using var pack = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!pack.ReadBytes(5).AsSpan().SequenceEqual("ORCX\x01"u8))
            throw new InvalidDataException("Invalid companion region tilesets.");
        var rows = new Dictionary<(byte, byte), TilesetFields>();
        for (var room = source.ReadByte(); room >= 0; room = source.ReadByte())
        {
            var companion = pack.ReadByte();
            if (companion is < 0x0b or > 0x0d ||
                !rows.TryAdd(((byte)room, companion), TilesetFields.Decode(pack.ReadBytes(8))))
                throw new InvalidDataException("Invalid companion region tileset record.");
        }
        return new(rows);
    }

    /// <summary>Return the companion-specific native selection only for an admitted region room.</summary>
    public RoomTilesetSelection? Select(LayoutAddress room, byte companion)
        => room.Group == 0 && _rows.TryGetValue((room.Index, companion), out var tileset)
            ? new(new(tileset.LayoutGroup, room.Index), tileset, (byte)(tileset.DungeonAndCollision >> 4), 0xff)
            : null;

    public byte ObjectMode(LayoutAddress room, byte companion) => Select(room, companion) is not null ? (byte)(companion - 0x0b) : (byte)0;
}

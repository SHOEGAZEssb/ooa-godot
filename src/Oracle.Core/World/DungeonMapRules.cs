namespace Oracle.Core;

/// <summary>Original room map properties and the native selection rules for one dungeon cell.</summary>
public sealed class DungeonMapRules
{
    public const byte VisitedFlag = 0x10;
    public const byte Blank = 0xac;
    private readonly byte[] _properties;
    private DungeonMapRules(byte[] properties) => _properties = properties;

    public byte Glyph(LayoutAddress room, byte flags, bool map, bool compass)
    {
        if (room.Index == 0 || room.Group is not (4 or 5))
            return Blank;
        var properties = _properties[(room.Group - 4) * 256 + room.Index];
        if (properties is 0x60 or 0x70)
            return Blank;

        if (compass)
        {
            var marker = properties & 0x70;
            if (marker == 0x40)
                return 0x83;
            if (marker is 0x20 or 0x30 && (flags & 0x20) == 0)
                return 0xae;
        }

        return (flags & VisitedFlag) != 0 ? (byte)(0xb0 | ((flags | properties) & 15))
            : map ? (byte)0xaf : Blank;
    }

    public static DungeonMapRules Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[6];
        source.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORDM\x01"u8) || header[5] != (byte)game)
            throw new InvalidDataException("Invalid dungeon map rules header.");
        var values = new byte[512];
        source.ReadExactly(values);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the dungeon map properties.");
        return new(values);
    }
}

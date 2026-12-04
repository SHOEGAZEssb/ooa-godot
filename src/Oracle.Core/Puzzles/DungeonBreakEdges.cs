namespace Oracle.Core;

/// <summary>Native cracked door metatiles whose break updates a reciprocal floor edge.</summary>
public sealed class DungeonBreakEdges
{
    private readonly byte[] _flags;
    private DungeonBreakEdges(byte[] flags) => _flags = flags;

    public static DungeonBreakEdges Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[6];
        source.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORBE\x01"u8) || header[5] != (byte)game)
            throw new InvalidDataException("Invalid native dungeon break edge header.");
        var data = new byte[6 * 256];
        source.ReadExactly(data);
        if (source.ReadByte() != -1 || data.Any(value => value is not (0 or 0x80 or 0x84 or 0x88 or 0x8c)))
            throw new InvalidDataException("Invalid native dungeon break edges.");
        return new(data);
    }

    internal ScreenEdge? Find(byte collision, byte tile)
    {
        var flag = collision < 6 ? _flags[collision * 256 + tile] : 0;
        return flag == 0 ? null : (ScreenEdge)((flag & 15) / 4);
    }
}

namespace Oracle.Core;

/// <summary>ROM-derived hit location relative to Link, in each facing.</summary>
public sealed class ShovelRules
{
    private readonly byte[] _offsets;

    private ShovelRules(byte[] offsets) => _offsets = offsets;

    public static ShovelRules Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[6];
        source.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORSJ\x01"u8) || header[5] != (byte)game)
            throw new InvalidDataException("Invalid shovel rule pack.");
        var offsets = new byte[8];
        source.ReadExactly(offsets);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the shovel rule pack.");
        return new(offsets);
    }

    internal int Target(WalkingPosition origin, int facing)
    {
        var y = (origin.Y >> 8) + (sbyte)_offsets[facing * 2];
        var x = (origin.X >> 8) + (sbyte)_offsets[facing * 2 + 1];
        return (y & 0xf0) | ((x & 255) >> 4);
    }
}

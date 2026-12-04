namespace Oracle.Core;

/// <summary>Original map offsets for the virtual Oracle bomb item's release and terrain update.</summary>
public sealed class OracleBombRules
{
    private readonly byte[] _values;
    private OracleBombRules(byte[] values) => _values = values;
    internal byte Gravity => _values[6];
    internal ReadOnlySpan<byte> ContactAngles => _values.AsSpan(77, 64);
    internal byte RadiusAt(int burstAge) => _values[42 + burstAge];

    public static OracleBombRules Read(Stream source, Game game)
    {
        var data = new byte[42 + 35 + 64];
        source.ReadExactly(data);
        if (!data.AsSpan(0, 5).SequenceEqual("ORBU\x02"u8) || data[5] != (byte)game ||
            data[6] == 0 || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid Oracle bomb item rules.");
        return new(data);
    }

    internal WalkingPosition Release(WalkingPosition link, int facing)
        => new(unchecked((ushort)((link.X & 0xff00) + ((sbyte)_values[8 + facing * 2] << 8))),
            unchecked((ushort)((link.Y & 0xff00) + ((sbyte)_values[7 + facing * 2] << 8))));

    internal byte? TerrainCell(WalkingPosition origin, short height, int step)
    {
        if ((uint)step >= 9)
            return null;
        var at = 15 + (8 - step) * 3;
        if (unchecked((byte)((height >> 8) - 2)) < _values[at])
            return null;
        var y = (origin.Y >> 8) + (sbyte)_values[at + 1];
        var x = (origin.X >> 8) + (sbyte)_values[at + 2];
        return (uint)y < 256 && (uint)x < 256 ? (byte)((y & 0xf0) | (x >> 4)) : null;
    }
}

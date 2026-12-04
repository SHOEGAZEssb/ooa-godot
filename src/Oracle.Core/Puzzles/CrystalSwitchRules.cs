namespace Oracle.Core;

/// <summary>Native crystal-switch contact radii and linked metatile replacements.</summary>
public sealed class CrystalSwitchRules
{
    private readonly byte[] _values;
    private CrystalSwitchRules(byte[] values) => _values = values;

    internal byte Off => _values[6];
    internal byte On => (byte)(Off + 1);
    internal int RadiusY => (_values[7] >> 4) + (_values[8] >> 4);
    internal int RadiusX => (_values[7] & 15) + (_values[8] & 15);
    internal int PatternCount => (_values.Length - 9) / 2;

    internal byte Metatile(byte pattern, bool active)
        => _values[9 + pattern * 2 + (active ? 1 : 0)];

    public static CrystalSwitchRules Read(Stream source, Game game)
    {
        var data = new byte[9 + 24 * 2];
        source.ReadExactly(data);
        if (!data.AsSpan(0, 5).SequenceEqual("ORCS\x01"u8) || data[5] != (byte)game ||
            data[6] == 255 || data[7] == 0 || data[8] == 0 || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid crystal-switch rules.");
        return new(data);
    }
}

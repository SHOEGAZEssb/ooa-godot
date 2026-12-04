using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>ROM-derived offsets, elevation and contact geometry for an ordinary Satchel Ember Seed.</summary>
public sealed class EmberSeedRules
{
    private readonly byte[] _values;
    private EmberSeedRules(byte[] values) => _values = values;

    internal short LaunchVerticalSpeed => BinaryPrimitives.ReadInt16LittleEndian(_values.AsSpan(12, 2));
    internal byte Gravity => _values[14];
    internal int ContactY => (_values[15] >> 4) + (_values[16] >> 4);
    internal int ContactX => (_values[15] & 15) + (_values[16] & 15);

    internal (WalkingPosition Position, short Z) Launch(WalkingPosition origin, int direction)
    {
        var offset = direction * 3;
        var dy = (sbyte)_values[offset];
        var dx = (sbyte)_values[offset + 1];
        var z = (sbyte)_values[offset + 2];
        return (new(unchecked((ushort)(origin.X + (dx << 8))), unchecked((ushort)(origin.Y + (dy << 8)))), (short)(z << 8));
    }

    public static EmberSeedRules Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[6];
        source.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORET\x01"u8) || header[5] != (byte)game)
            throw new InvalidDataException("Invalid Ember Seed Satchel rules.");
        var data = new byte[17];
        source.ReadExactly(data);
        if (source.ReadByte() != -1 || data[14] == 0 || data[15] == 0 || data[16] == 0)
            throw new InvalidDataException("Invalid native Ember Seed contact or elevation data.");
        return new(data);
    }
}

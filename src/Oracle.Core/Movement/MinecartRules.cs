using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Native mount thresholds and compiled rail continuations, shared by both games.</summary>
public sealed class MinecartRules
{
    private readonly byte[] _values;
    private MinecartRules(byte[] values) => _values = values;
    internal int PushUpdates => _values[6];
    internal int Radius => _values[7];
    internal byte Platform => _values[8];
    internal short Impulse => BinaryPrimitives.ReadInt16LittleEndian(_values.AsSpan(9));
    internal short LandThreshold => (short)((sbyte)_values[11] << 8);
    internal byte Gravity => _values[12];
    internal bool IsDoor(byte metatile) => (uint)(metatile - _values[13]) < _values[14];
    internal ReadOnlySpan<byte> Track(int direction) => _values.AsSpan(15 + direction * 16, 16);

    public static MinecartRules Read(Stream source, Game game)
    {
        var data = new byte[15 + 64];
        source.ReadExactly(data);
        if (!data.AsSpan(0, 5).SequenceEqual("ORMC\x02"u8) || data[5] != (byte)game ||
            data[6] == 0 || data[7] == 0 || data[8] < 6 || (sbyte)data[10] >= 0 || (sbyte)data[11] >= 0 || data[12] == 0 || data[14] == 0 ||
            source.ReadByte() >= 0)
            throw new InvalidDataException("Invalid native minecart rules.");
        for (var direction = 0; direction < 4; direction++)
            if (data[15 + direction * 16 + 15] != 0)
                throw new InvalidDataException("Invalid native minecart track termination.");
        return new(data);
    }
}

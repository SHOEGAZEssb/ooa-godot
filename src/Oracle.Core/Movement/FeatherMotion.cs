using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>ROM-derived elevation for the ordinary Level 1 Roc's Feather jump.</summary>
public sealed class FeatherMotion
{
    private const int RowSize = 32 * 4;
    private readonly byte[] _velocities;
    internal short Impulse { get; }
    internal byte Gravity { get; }

    private FeatherMotion(short impulse, byte gravity, byte[] velocities)
        => (Impulse, Gravity, _velocities) = (impulse, gravity, velocities);

    internal ReadOnlySpan<byte> Velocity(int speed) => _velocities.AsSpan((speed - 1) * RowSize, RowSize);

    public static FeatherMotion Read(Stream source, Game game)
    {
        Span<byte> data = stackalloc byte[9];
        source.ReadExactly(data);
        if (!data[..5].SequenceEqual("ORJM\x02"u8) || data[5] != (byte)game ||
            data[8] == 0)
            throw new InvalidDataException("Invalid Roc's Feather movement data.");
        var speed = BinaryPrimitives.ReadInt16LittleEndian(data[6..]);
        if (speed >= 0)
            throw new InvalidDataException("A feather jump must go up.");
        var velocities = new byte[12 * RowSize];
        source.ReadExactly(velocities);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the Roc's Feather data.");
        return new(speed, data[8], velocities);
    }
}

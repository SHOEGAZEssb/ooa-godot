using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Native Pegasus duration and movement on ordinary floor, grass and steps.</summary>
public sealed class PegasusMotion
{
    private const int RowSize = 32 * 4;
    private readonly byte[] _velocities;
    internal ushort Duration { get; }

    // One cardinal eastward step records the exact 8.8 native running speed.
    internal int RunningSpeedSteps => BinaryPrimitives.ReadInt16LittleEndian(_velocities.AsSpan(2 * RowSize + 8 * 4 + 2, 2)) >> 5;

    private PegasusMotion(ushort duration, byte[] velocities) => (Duration, _velocities) = (duration, velocities);

    public static PegasusMotion Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[8];
        source.ReadExactly(header);
        var duration = BinaryPrimitives.ReadUInt16LittleEndian(header[6..]);
        if (!header[..5].SequenceEqual("ORPG\x01"u8) || header[5] != (byte)game || duration is 0 or > 0x7fff)
            throw new InvalidDataException("Invalid Pegasus Seed movement data.");
        var velocities = new byte[3 * RowSize];
        source.ReadExactly(velocities);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the Pegasus Seed data.");
        return new(duration, velocities);
    }

    internal ReadOnlySpan<byte> Velocity(LinkTerrain terrain) => terrain switch
    {
        LinkTerrain.Pit or LinkTerrain.WarpPit or LinkTerrain.Water => [],
        LinkTerrain.Grass => _velocities.AsSpan(0, RowSize),
        LinkTerrain.Stairs or LinkTerrain.Vines => _velocities.AsSpan(RowSize, RowSize),
        _ => _velocities.AsSpan(2 * RowSize, RowSize),
    };
}

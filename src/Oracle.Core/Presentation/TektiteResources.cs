using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Native Tektite pose data, body contact profiles and leap velocity.</summary>
public sealed class TektiteResources
{
    public const int Size = 32;
    private const int VelocityBytes = 32 * 4;
    private const int PoseBytes = Size * Size * 4;
    private const int SubtypeBytes = 4 + PoseBytes * 2;
    private readonly byte[] _tables;

    private TektiteResources(byte[] tables) => _tables = tables;

    public static TektiteResources Read(Stream source, Game game)
    {
        var header = new byte[6];
        source.ReadExactly(header);
        if (!header.AsSpan(0, 4).SequenceEqual("ORTK"u8) || header[4] != 1 || header[5] != (byte)game)
            throw new InvalidDataException("Invalid Tektite resources.");
        var tables = new byte[VelocityBytes + 2 * SubtypeBytes];
        source.ReadExactly(tables);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the Tektite resource.");
        return new(tables);
    }

    private ReadOnlySpan<byte> ForSubtype(int subtype)
        => (uint)subtype < 2 ? _tables.AsSpan(VelocityBytes + subtype * SubtypeBytes, SubtypeBytes)
            : throw new ArgumentOutOfRangeException(nameof(subtype));

    public byte[] Pose(int subtype, bool extended)
        => ForSubtype(subtype).Slice(4 + (extended ? PoseBytes : 0), PoseBytes).ToArray();

    internal BodyContact Body(int subtype)
    {
        var entry = ForSubtype(subtype);
        return new(entry[0], entry[1], entry[2], 0x22, 0x0f);
    }

    internal int Health(int subtype) => ForSubtype(subtype)[3];

    internal WalkingPosition Step(WalkingPosition from, int angle)
    {
        var speeds = _tables.AsSpan(angle * 4, 4);
        var y = BinaryPrimitives.ReadInt16LittleEndian(speeds);
        var x = BinaryPrimitives.ReadInt16LittleEndian(speeds[2..]);
        return new(unchecked((ushort)(from.X + x)), unchecked((ushort)(from.Y + y)));
    }
}

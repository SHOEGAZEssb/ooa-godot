using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Original walking inputs and room/position updates through an exterior doorway.</summary>
public sealed class DoorwayCapture
{
    private const int LegacyFrames = 40;
    private const int RowBytes = 8;
    private readonly byte[] _data;
    private int _step;
    private DoorwayCapture(byte[] data) => _data = data;

    public DPad Input => (DPad)_data[_step * RowBytes];
    public bool Complete => _step * RowBytes == _data.Length;

    public static DoorwayCapture Read(Stream source)
    {
        Span<byte> header = stackalloc byte[5];
        source.ReadExactly(header);
        if (!header[..4].SequenceEqual("ORDE"u8) || header[4] is not (1 or 2))
            throw new InvalidDataException("Invalid native doorway capture.");
        var frames = LegacyFrames;
        if (header[4] == 2)
        {
            Span<byte> count = stackalloc byte[2];
            source.ReadExactly(count);
            frames = BinaryPrimitives.ReadUInt16LittleEndian(count);
            if (frames is 0 or > 4096)
                throw new InvalidDataException("Invalid native doorway frame count.");
        }
        var data = new byte[frames * RowBytes];
        source.ReadExactly(data);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Trailing data in native doorway capture.");
        return new DoorwayCapture(data);
    }

    public void Verify(byte room, WalkingPosition position, int facing, bool locked)
    {
        var row = _data.AsSpan(_step++ * RowBytes, RowBytes);
        var expected = new WalkingPosition(BinaryPrimitives.ReadUInt16LittleEndian(row[4..]), BinaryPrimitives.ReadUInt16LittleEndian(row[2..]));
        if (room != row[1] || position != expected || facing != row[6] || locked != (row[7] != 0))
            throw new InvalidDataException($"Native doorway update {_step}: room {room:x2}/{row[1]:x2}, {position}/{expected}, facing {facing}/{row[6]}, lock {locked}/{row[7] != 0}.");
    }
}

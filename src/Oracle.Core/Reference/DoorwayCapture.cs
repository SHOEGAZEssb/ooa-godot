using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Original walking inputs and room/position updates through an exterior doorway.</summary>
public sealed class DoorwayCapture
{
    private const int Frames = 40;
    private const int RowBytes = 8;
    private readonly byte[] _data;
    private int _step;
    private DoorwayCapture(byte[] data) => _data = data;

    public DPad Input => (DPad)_data[5 + _step * RowBytes];
    public bool Complete => _step == Frames;

    public static DoorwayCapture Read(Stream source)
    {
        var data = new byte[5 + Frames * RowBytes];
        source.ReadExactly(data);
        if (!data.AsSpan(0, 5).SequenceEqual("ORDE\x01"u8) || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid native doorway capture.");
        return new DoorwayCapture(data);
    }

    public void Verify(byte room, WalkingPosition position, int facing, bool locked)
    {
        var row = _data.AsSpan(5 + _step++ * RowBytes, RowBytes);
        var expected = new WalkingPosition(BinaryPrimitives.ReadUInt16LittleEndian(row[4..]), BinaryPrimitives.ReadUInt16LittleEndian(row[2..]));
        if (room != row[1] || position != expected || facing != row[6] || locked != (row[7] != 0))
            throw new InvalidDataException($"Native doorway update {_step}: room {room:x2}/{row[1]:x2}, {position}/{expected}, facing {facing}/{row[6]}, lock {locked}/{row[7] != 0}.");
    }
}

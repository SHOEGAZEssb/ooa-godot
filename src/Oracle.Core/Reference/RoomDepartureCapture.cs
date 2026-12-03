using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Native movement, dialogue interlock and arrival after the scene has ended.</summary>
public sealed class RoomDepartureCapture
{
    public const int Frames = 112;
    private const int RowBytes = 13;
    private readonly byte[] _data;
    private int _step;

    private RoomDepartureCapture(byte[] data) => _data = data;

    public bool Complete => _step == Frames;
    public DPad Direction => (DPad)_data[5 + _step * RowBytes];

    public static RoomDepartureCapture Read(Stream source)
    {
        var data = new byte[5 + Frames * RowBytes];
        source.ReadExactly(data);
        if (!data.AsSpan(0, 5).SequenceEqual("ORRE\x01"u8) || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid room departure capture.");
        return new RoomDepartureCapture(data);
    }

    public void VerifyTick(MakuWalk walk)
    {
        var row = _data.AsSpan(5 + _step++ * RowBytes, RowBytes);
        var position = new WalkingPosition(BinaryPrimitives.ReadUInt16LittleEndian(row[5..]),
            BinaryPrimitives.ReadUInt16LittleEndian(row[3..]));
        var text = walk.EncounterText is { } line ? (byte)line : 0;
        if (walk.RoomGroup != row[1] || walk.Room != row[2] || walk.Position != position ||
            walk.Camera != new RoomCamera(row[7], row[8]) || walk.Facing != row[9] ||
            (byte)walk.Phase != row[10] || walk.TransitionsLocked != (row[11] != 0) || text != row[12])
            throw new InvalidDataException($"Native departure update {_step}: room {walk.RoomGroup:x2}{walk.Room:x2}/{row[1]:x2}{row[2]:x2}, " +
                $"position {walk.Position}/{position}, phase {(byte)walk.Phase}/{row[10]}, facing {walk.Facing}/{row[9]}, " +
                $"lock {walk.TransitionsLocked}/{row[11]}, text {text:x2}/{row[12]:x2}.");
    }
}

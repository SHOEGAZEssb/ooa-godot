using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Original NPC artwork and an independent trace of the native observer.</summary>
public sealed class EncounterObserverCapture
{
    public const int PoseCount = 6;
    public const int Size = 24;
    private const int PoseBytes = Size * Size * 4;
    private const int RowBytes = 11;
    private readonly byte[] _data;
    private int _step;

    private EncounterObserverCapture(byte[] data) => _data = data;

    public byte[] PosePixels(int index) => _data.AsSpan(index * PoseBytes, PoseBytes).ToArray();

    public static EncounterObserverCapture Read(Stream source)
    {
        Span<byte> header = stackalloc byte[6];
        source.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORSP\x01"u8) || header[5] != PoseCount)
            throw new InvalidDataException("Invalid encounter NPC capture.");
        var data = new byte[PoseCount * PoseBytes + ContinuousRescueCapture.Frames * RowBytes];
        source.ReadExactly(data);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected trailing encounter NPC data.");
        return new EncounterObserverCapture(data);
    }

    public void VerifyTick(EncounterObserver? actor)
    {
        var row = _data.AsSpan(PoseCount * PoseBytes + _step++ * RowBytes, RowBytes);
        var position = new WalkingPosition(BinaryPrimitives.ReadUInt16LittleEndian(row[7..]),
            BinaryPrimitives.ReadUInt16LittleEndian(row[5..]));
        if ((actor is not null) != (row[0] != 0) || (actor is not null &&
            (actor.Pose != row[1] || actor.Position != position || actor.Recipe.RadiusY != row[2] || actor.Recipe.RadiusX != row[3])))
            throw new InvalidDataException($"Native encounter NPC update {_step + 381}: " +
                $"present {actor is not null}/{row[0]}, pose {actor?.Pose}/{row[1]}, position {actor?.Position}/{position}.");
    }
}

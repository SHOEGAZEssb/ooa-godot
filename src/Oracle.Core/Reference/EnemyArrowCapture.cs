using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Native enemy arrow artwork and replay rows for flight, contact, and deflection.</summary>
public sealed class EnemyArrowCapture
{
    public const int Frames = 100;
    public const int Size = 24;
    private const int PoseBytes = Size * Size * 4;
    public const int PoseCount = 8;
    private const int ArrowBytes = 10;
    private const int RowBytes = 7 + 2 * ArrowBytes;
    private readonly byte[] _data;
    private EnemyArrowCapture(byte[] data) => _data = data;

    public byte[] PosePixels(int pose) => _data.AsSpan(5 + pose * PoseBytes, PoseBytes).ToArray();
    public byte Input(int scenario, int frame) => Row(scenario, frame)[0];

    public static EnemyArrowCapture Read(Stream source)
    {
        var data = new byte[5 + PoseCount * PoseBytes + 3 * Frames * RowBytes];
        source.ReadExactly(data);
        if (!data.AsSpan(0, 5).SequenceEqual("ORAR\x02"u8) || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid enemy arrow capture.");
        return new EnemyArrowCapture(data);
    }

    private ReadOnlySpan<byte> Row(int scenario, int frame)
        => _data.AsSpan(5 + PoseCount * PoseBytes + (scenario * Frames + frame) * RowBytes, RowBytes);

    public void Verify(int scenario, int frame, WalkingPosition link, int health, IEnumerable<EnemyArrow> arrows)
    {
        var row = Row(scenario, frame);
        var target = PositionAt(row[1..]);
        if (link != target || health != row[5])
            throw new InvalidDataException($"Native arrow replay {scenario} update {frame + 1}: Link {link}/{target}, health {health}/{row[5]}.");
        var actual = arrows.ToArray();
        if (actual.Length != row[6])
            throw new InvalidDataException($"Native arrow replay {scenario} update {frame + 1}: count {actual.Length}/{row[6]}.");
        for (var index = 0; index < actual.Length; index++)
        {
            var arrow = actual[index];
            var native = row.Slice(7 + index * ArrowBytes, ArrowBytes);
            var position = PositionAt(native);
            var z = BinaryPrimitives.ReadInt16LittleEndian(native[4..]);
            if (arrow.Position != position || arrow.Z != z || arrow.Angle != native[6] || arrow.BounceRemaining != native[7] ||
                arrow.PendingImpact != native[8] || arrow.Pose != native[9])
                throw new InvalidDataException($"Native arrow replay {scenario} update {frame + 1}, arrow {index + 1}: " +
                    $"position {arrow.Position}/{position}, z {arrow.Z}/{z}, angle {arrow.Angle}/{native[6]}, " +
                    $"timer {arrow.BounceRemaining}/{native[7]}, impact {arrow.PendingImpact}/{native[8]}, pose {arrow.Pose}/{native[9]}.");
        }
    }

    private static WalkingPosition PositionAt(ReadOnlySpan<byte> row)
        => new(BinaryPrimitives.ReadUInt16LittleEndian(row[2..]), BinaryPrimitives.ReadUInt16LittleEndian(row));
}

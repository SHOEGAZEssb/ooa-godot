namespace Oracle.Core;

/// <summary>Original east-facing Level 1 Roc's Feather jump sprites.</summary>
public sealed class FeatherArtwork
{
    public const int Size = 24;
    private const int PoseBytes = Size * Size * 4;
    private const int SampleUpdates = 30;
    private readonly byte[] _sequence;
    private readonly byte[] _poses;

    private FeatherArtwork(byte[] sequence, byte[] poses) => (_sequence, _poses) = (sequence, poses);

    public static FeatherArtwork Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[7];
        source.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORJF\x01"u8) || header[5] != (byte)game || header[6] == 0)
            throw new InvalidDataException("Invalid Roc's Feather artwork header.");
        var updates = new byte[SampleUpdates];
        var poses = new byte[header[6] * PoseBytes];
        source.ReadExactly(updates);
        source.ReadExactly(poses);
        if (((ReadOnlySpan<byte>)updates).ContainsAnyExceptInRange((byte)0, (byte)(header[6] - 1)) ||
            source.ReadByte() != -1)
            throw new InvalidDataException("Invalid Roc's Feather animation sequence.");
        return new(updates, poses);
    }

    public int PoseCount => _poses.Length / PoseBytes;
    public int AtUpdate(int update) => _sequence[Math.Min(update, SampleUpdates - 1)];
    public ReadOnlySpan<byte> Pose(int index) => _poses.AsSpan(index * PoseBytes, PoseBytes);
}

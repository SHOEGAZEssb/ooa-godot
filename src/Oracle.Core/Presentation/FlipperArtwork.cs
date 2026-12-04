namespace Oracle.Core;

/// <summary>Original east-facing flipper animation sequence.</summary>
public sealed class FlipperArtwork
{
    public const int Size = 24;
    private const int PoseBytes = Size * Size * 4;
    private const int SampleUpdates = 65;
    private const int Loop = 12;
    private readonly byte[] _sequence;
    private readonly byte[] _poses;

    private FlipperArtwork(byte[] sequence, byte[] poses) => (_sequence, _poses) = (sequence, poses);

    public static FlipperArtwork Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[7];
        source.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORFW\x01"u8) || header[5] != (byte)game || header[6] == 0)
            throw new InvalidDataException("Invalid flipper artwork header.");
        var updates = new byte[SampleUpdates];
        var poses = new byte[header[6] * PoseBytes];
        source.ReadExactly(updates);
        source.ReadExactly(poses);
        if (((ReadOnlySpan<byte>)updates).ContainsAnyExceptInRange((byte)0, (byte)(header[6] - 1)) ||
            source.ReadByte() != -1)
            throw new InvalidDataException("Invalid flipper animation sequence.");
        return new(updates, poses);
    }

    public int PoseCount => _poses.Length / PoseBytes;
    public int AtUpdate(int update)
        => _sequence[update < SampleUpdates ? update : SampleUpdates - Loop + (update - SampleUpdates) % Loop];
    public ReadOnlySpan<byte> Pose(int index) => _poses.AsSpan(index * PoseBytes, PoseBytes);
}

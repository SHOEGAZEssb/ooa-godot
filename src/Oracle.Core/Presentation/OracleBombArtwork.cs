namespace Oracle.Core;

/// <summary>Original per-update OBJ frames for the Oracle inventory bomb.</summary>
public sealed class OracleBombArtwork
{
    public const int Size = 48;
    private const int PoseBytes = Size * Size * 4;
    private const int ActiveUpdates = OracleBomb.EndUpdate - 1;
    private readonly byte[] _sequence;
    private readonly byte[] _poses;

    private OracleBombArtwork(byte[] sequence, byte[] poses) => (_sequence, _poses) = (sequence, poses);

    public static OracleBombArtwork Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[7];
        source.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORBV\x01"u8) || header[5] != (byte)game || header[6] == 0)
            throw new InvalidDataException("Invalid Oracle bomb artwork header.");
        var sequence = new byte[ActiveUpdates];
        var pixels = new byte[header[6] * PoseBytes];
        source.ReadExactly(sequence);
        source.ReadExactly(pixels);
        if (((ReadOnlySpan<byte>)sequence).ContainsAnyExceptInRange((byte)0, (byte)(header[6] - 1)) || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid Oracle bomb artwork sequence.");
        return new(sequence, pixels);
    }

    public int PoseCount => _poses.Length / PoseBytes;
    public int FrameAt(int update) => _sequence[update - 1];
    public ReadOnlySpan<byte> Frame(int pose) => _poses.AsSpan(pose * PoseBytes, PoseBytes);
    public ReadOnlySpan<byte> Pose(int update) => Frame(FrameAt(update));
}

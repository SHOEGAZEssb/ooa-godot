namespace Oracle.Core;

/// <summary>Original activation cloud frames of the Pegasus Seed Satchel item.</summary>
public sealed class PegasusStartArtwork
{
    public const int Size = 32;
    public const int Frames = 16;
    private const int PoseBytes = Size * Size * 4;
    private readonly byte[] _poses;

    private PegasusStartArtwork(byte[] poses) => _poses = poses;

    public static PegasusStartArtwork Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[6];
        source.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORPX\x01"u8) || header[5] != (byte)game)
            throw new InvalidDataException("Invalid Pegasus Seed artwork header.");
        var poses = new byte[Frames * PoseBytes];
        source.ReadExactly(poses);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the Pegasus Seed artwork.");
        return new(poses);
    }

    public ReadOnlySpan<byte> Pose(int frame) => _poses.AsSpan(frame * PoseBytes, PoseBytes);
}

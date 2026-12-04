namespace Oracle.Core;

/// <summary>One complete cycle of the original Level 1 boomerang's object artwork.</summary>
public sealed class BoomerangArtwork
{
    public const int Size = 24;
    private const int PoseBytes = Size * Size * 4;
    private readonly byte[] _poses;
    public int Frames => _poses.Length / PoseBytes;

    private BoomerangArtwork(byte[] poses) => _poses = poses;

    public static BoomerangArtwork Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[7];
        source.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORBS\x01"u8) || header[5] != (byte)game || header[6] is 0 or > 20)
            throw new InvalidDataException("Invalid Level 1 boomerang artwork header.");
        var poses = new byte[header[6] * PoseBytes];
        source.ReadExactly(poses);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the boomerang artwork.");
        return new(poses);
    }

    public ReadOnlySpan<byte> Pose(int frame) => _poses.AsSpan(frame * PoseBytes, PoseBytes);
}

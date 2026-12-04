namespace Oracle.Core;

/// <summary>Native sprite pixels for a thrown Ember Seed and its ignition effect.</summary>
public sealed class EmberSeedArtwork
{
    public const int Size = 24;
    private const int PoseBytes = Size * Size * 4;
    private readonly byte[] _poses;
    private EmberSeedArtwork(byte[] poses) => _poses = poses;

    public static EmberSeedArtwork Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[6];
        source.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORSE\x01"u8) || header[5] != (byte)game)
            throw new InvalidDataException("Invalid Ember Seed artwork.");
        var pixels = new byte[PoseBytes * 2];
        source.ReadExactly(pixels);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the Ember Seed artwork.");
        return new(pixels);
    }

    public byte[] Pose(bool flame) => _poses.AsSpan(flame ? PoseBytes : 0, PoseBytes).ToArray();
}

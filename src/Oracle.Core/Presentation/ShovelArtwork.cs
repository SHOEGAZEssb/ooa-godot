namespace Oracle.Core;

/// <summary>Native shovel poses for the supported facing and ordinary dirt-puff frames.</summary>
public sealed class ShovelArtwork
{
    public const int Size = 40;
    public const int DigFrames = ShovelAction.Frames;
    public const int DirtFrames = 15;
    private const int PoseBytes = Size * Size * 4;
    private readonly byte[] _poses;

    private ShovelArtwork(byte[] poses) => _poses = poses;

    public static ShovelArtwork Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[6];
        source.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORSK\x01"u8) || header[5] != (byte)game)
            throw new InvalidDataException("Invalid shovel artwork header.");
        var pixels = new byte[(DigFrames + DirtFrames) * PoseBytes];
        source.ReadExactly(pixels);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the shovel artwork.");
        return new(pixels);
    }

    public ReadOnlySpan<byte> DigNorth(int frame) => Pose(frame);
    public ReadOnlySpan<byte> Dirt(int frame) => Pose(DigFrames + frame);

    private ReadOnlySpan<byte> Pose(int frame) => _poses.AsSpan(frame * PoseBytes, PoseBytes);
}

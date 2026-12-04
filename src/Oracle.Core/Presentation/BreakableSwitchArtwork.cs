namespace Oracle.Core;

/// <summary>The intact and broken part poses and collision radii captured from the native engine.</summary>
public sealed class BreakableSwitchArtwork
{
    public const int Size = 24;
    private const int PoseBytes = Size * Size * 4;
    private readonly byte[] _poses;
    public byte RadiusY { get; }
    public byte RadiusX { get; }

    private BreakableSwitchArtwork(byte y, byte x, byte[] poses) => (RadiusY, RadiusX, _poses) = (y, x, poses);

    public static BreakableSwitchArtwork Read(Stream source)
    {
        Span<byte> header = stackalloc byte[7];
        source.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORCA\x01"u8) || header[5] == 0 || header[6] == 0)
            throw new InvalidDataException("Invalid breakable switch artwork.");
        var pixels = new byte[PoseBytes * 2];
        source.ReadExactly(pixels);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected breakable switch artwork bytes.");
        return new(header[5], header[6], pixels);
    }

    public byte[] Pose(bool broken) => _poses.AsSpan(broken ? PoseBytes : 0, PoseBytes).ToArray();
}

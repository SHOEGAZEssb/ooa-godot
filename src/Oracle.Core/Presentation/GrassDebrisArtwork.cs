namespace Oracle.Core;

/// <summary>Native 8×16 OBJ composition captured at each cut-grass animation pose.</summary>
public sealed class GrassDebrisArtwork
{
    public const int Size = 32;
    public const int PoseCount = 8;
    private const int PoseBytes = Size * Size * 4;
    private readonly byte[] _poses;

    private GrassDebrisArtwork(byte[] poses) => _poses = poses;

    /// <summary>Get one transparent pose, centered on the source metatile.</summary>
    public byte[] Pose(int index) => _poses.AsSpan(index * PoseBytes, PoseBytes).ToArray();

    /// <summary>Read a capture for the selected game and season without accepting other palettes.</summary>
    public static GrassDebrisArtwork Read(Stream source, Game game, Season season)
    {
        Span<byte> header = stackalloc byte[7];
        var poses = new byte[PoseCount * PoseBytes];
        try
        {
            source.ReadExactly(header);
            if (!header[..4].SequenceEqual("ORDB"u8) || header[4] != 1 ||
                header[5] != (byte)game || header[6] != (byte)season)
                throw new InvalidDataException("This grass debris pack does not match the game or season.");
            source.ReadExactly(poses);
            if (source.ReadByte() != -1)
                throw new InvalidDataException("Trailing data in grass debris pack.");
            return new(poses);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated grass debris pack.", error);
        }
    }
}

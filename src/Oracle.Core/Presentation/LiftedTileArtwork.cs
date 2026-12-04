namespace Oracle.Core;

/// <summary>Native poses for lifting, carrying, or dropping one imported tile material.</summary>
public sealed class LiftedTileArtwork
{
    public const int Size = 48;
    private const int PoseBytes = Size * Size * 4;
    private readonly byte[] _poses;

    public byte Metatile { get; }

    private LiftedTileArtwork(byte tile, byte[] poses) => (Metatile, _poses) = (tile, poses);

    public static LiftedTileArtwork Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[8];
        source.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORLU\x02"u8) || header[5] != (byte)game || header[6] == 0 || header[7] != Size)
            throw new InvalidDataException("Invalid lifted tile artwork header.");
        var pixels = new byte[(BraceletArtwork.LiftFrames + 2 + BraceletArtwork.DebrisFrames) * PoseBytes];
        source.ReadExactly(pixels);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the lifted tile artwork.");
        return new(header[6], pixels);
    }

    public ReadOnlySpan<byte> Lift(int frame) => Pose(frame);
    public ReadOnlySpan<byte> HoldingSouth => Pose(BraceletArtwork.LiftFrames);
    public ReadOnlySpan<byte> Tile => Pose(BraceletArtwork.LiftFrames + 1);

    public ReadOnlySpan<byte> Debris(int frame) => Pose(BraceletArtwork.LiftFrames + 2 + frame);

    private ReadOnlySpan<byte> Pose(int frame) => _poses.AsSpan(frame * PoseBytes, PoseBytes);
}

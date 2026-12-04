namespace Oracle.Core;

/// <summary>Native sprite poses of the turning arm and its linked direction arrow.</summary>
public sealed class DungeonSpinnerArtwork
{
    public const int Size = 48;
    public const int PoseCount = 7;
    private const int PoseBytes = Size * Size * 4;
    private readonly byte[] _poses;

    private DungeonSpinnerArtwork(byte[] poses) => _poses = poses;

    public static DungeonSpinnerArtwork Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[6];
        source.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORSV\x01"u8) || header[5] != (byte)game)
            throw new InvalidDataException("Invalid native dungeon spinner artwork.");
        var pixels = new byte[PoseBytes * PoseCount * 2];
        source.ReadExactly(pixels);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the dungeon spinner art.");
        return new(pixels);
    }

    public byte[] Pose(bool red, int frame)
        => _poses.AsSpan(((red ? PoseCount : 0) + frame) * PoseBytes, PoseBytes).ToArray();
}

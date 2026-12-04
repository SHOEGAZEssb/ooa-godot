namespace Oracle.Core;

/// <summary>Original walking poses and stone artwork captured from fixed ordinary red Octoroks.</summary>
public sealed class GroundOctorokArtwork
{
    public const int Size = 24;
    private const int PoseBytes = Size * Size * 4;
    private const int PoseCount = 8;
    private readonly byte[] _poses;
    private readonly byte[] _keys;
    public ReadOnlySpan<byte> Stone => _poses.AsSpan(PoseCount * PoseBytes, PoseBytes);

    private GroundOctorokArtwork(byte[] poses, byte[] keys) => (_poses, _keys) = (poses, keys);

    public byte Key(int facing, int frame) => _keys[facing * 2 + frame];

    public ReadOnlySpan<byte> Pose(int facing, int frame)
        => _poses.AsSpan((facing * 2 + frame) * PoseBytes, PoseBytes);

    public static GroundOctorokArtwork Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("OROK\x01"u8) || reader.ReadByte() != (byte)game)
            throw new InvalidDataException("Invalid ground Octorok artwork.");
        var keys = new byte[PoseCount];
        var pixels = new byte[(PoseCount + 1) * PoseBytes];
        for (var index = 0; index < keys.Length; index++)
        {
            keys[index] = reader.ReadByte();
            if (reader.ReadByte() != 8)
                throw new InvalidDataException("Unexpected ground Octorok animation duration.");
            source.ReadExactly(pixels.AsSpan(index * PoseBytes, PoseBytes));
        }
        source.ReadExactly(pixels.AsSpan(PoseCount * PoseBytes, PoseBytes));
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the ground Octorok artwork.");
        return new(pixels, keys);
    }
}

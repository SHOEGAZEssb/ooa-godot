namespace Oracle.Core;

/// <summary>Original ordinary Moldorm head profile and sprite artwork.</summary>
public sealed class MoldormResources
{
    public const int Size = 24;
    public const int PoseCount = 10;
    private const int PoseBytes = Size * Size * 4;
    private readonly byte[] _poses;

    internal BodyContact Body { get; }
    internal int Health { get; }

    private MoldormResources(byte[] poses, BodyContact body, int health)
        => (_poses, Body, Health) = (poses, body, health);

    public static MoldormResources Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[6];
        source.ReadExactly(header);
        if (!header[..4].SequenceEqual("ORMO"u8) || header[4] != 1 || header[5] != (byte)game)
            throw new InvalidDataException("Invalid ordinary Moldorm artwork.");
        Span<byte> profile = stackalloc byte[4];
        source.ReadExactly(profile);
        var poses = new byte[PoseCount * PoseBytes];
        source.ReadExactly(poses);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the ordinary Moldorm artwork.");
        return new(poses, new(profile[0], profile[1], profile[2], 0x22, 0x0f), profile[3]);
    }

    public byte[] Pose(int index) => _poses.AsSpan(index * PoseBytes, PoseBytes).ToArray();
}

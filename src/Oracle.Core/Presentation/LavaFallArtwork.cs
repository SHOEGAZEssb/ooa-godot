namespace Oracle.Core;

/// <summary>Synchronized native splash and Link poses.</summary>
public sealed class LavaFallArtwork
{
    public const int Size = 32;
    private const int PoseBytes = Size * Size * 4;
    private readonly byte[] _poses;
    private readonly byte[] _sequence;
    private LavaFallArtwork(byte[] poses, byte[] sequence) => (_poses, _sequence) = (poses, sequence);

    public int Updates => _sequence.Length;

    public int PoseCount => _poses.Length / PoseBytes;
    public int PoseForUpdate(int update) => _sequence[update];
    public ReadOnlySpan<byte> Pose(int frame) => _poses.AsSpan(frame * PoseBytes, PoseBytes);

    public static LavaFallArtwork Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[8];
        source.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORLV\x02"u8) || header[5] != (byte)game ||
            header[6..].Contains((byte)0))
            throw new InvalidDataException("Invalid lava fall artwork or timing.");
        var sequence = new byte[header[6]];
        source.ReadExactly(sequence);
        var poses = new byte[header[7] * PoseBytes];
        source.ReadExactly(poses);
        foreach (var frame in sequence)
            if (frame >= header[7])
                throw new InvalidDataException("Invalid lava pose index.");
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the lava fall art.");
        return new(poses, sequence);
    }
}

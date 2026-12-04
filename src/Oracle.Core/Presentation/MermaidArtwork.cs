namespace Oracle.Core;

/// <summary>Four directions of original Ages underwater standing and propulsion art.</summary>
public sealed class MermaidArtwork
{
    private const int PoseBytes = FlipperArtwork.Size * FlipperArtwork.Size * 4;
    private const int Updates = 24;
    private readonly byte[] _timeline;
    private readonly byte[] _poses;

    private MermaidArtwork(byte[] timeline, byte[] poses) => (_timeline, _poses) = (timeline, poses);

    public int PoseCount => _poses.Length / PoseBytes;
    public ReadOnlySpan<byte> Pose(int index) => _poses.AsSpan(index * PoseBytes, PoseBytes);
    public byte At(int facing, int advance) => _timeline[facing * (Updates + 1) + (advance < 0 ? 0 : 1 + advance % Updates)];

    public static MermaidArtwork Read(Stream source)
    {
        Span<byte> header = stackalloc byte[6];
        source.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORMA\x01"u8) || header[5] == 0)
            throw new InvalidDataException("Invalid underwater Mermaid artwork.");
        var timeline = new byte[4 * (Updates + 1)];
        var poses = new byte[header[5] * PoseBytes];
        source.ReadExactly(timeline);
        source.ReadExactly(poses);
        if (((ReadOnlySpan<byte>)timeline).ContainsAnyExceptInRange((byte)0, (byte)(header[5] - 1)) || source.ReadByte() >= 0)
            throw new InvalidDataException("Invalid Mermaid pose indices.");
        return new(timeline, poses);
    }
}

namespace Oracle.Core;

/// <summary>Native bubble, splash and directional surface animation samples.</summary>
public sealed class FlipperDiveArtwork
{
    private const int PoseBytes = FlipperArtwork.Size * FlipperArtwork.Size * 4;
    private const int DiveUpdates = 64;
    private const int DiveLoop = 32;
    private const int SwimUpdates = 48;
    private const int SwimLoop = 12;
    private const int SplashUpdates = 13;
    private readonly byte[] _timeline;
    private readonly byte[] _poses;

    private FlipperDiveArtwork(byte[] timeline, byte[] poses) => (_timeline, _poses) = (timeline, poses);

    public int PoseCount => _poses.Length / PoseBytes;
    public ReadOnlySpan<byte> Pose(int index) => _poses.AsSpan(index * PoseBytes, PoseBytes);
    public byte Dive(int facing, int update) => _timeline[facing * DiveUpdates + update % DiveLoop];
    public byte Swim(int facing, int update) => _timeline[4 * DiveUpdates + facing * SwimUpdates + update % SwimLoop];
    public byte Splash(int update) => _timeline[4 * (DiveUpdates + SwimUpdates) + update];

    public static FlipperDiveArtwork Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[8];
        source.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORDA\x01"u8) || header[5] != (byte)game ||
            header[6] == 0 || header[7] != SplashUpdates)
            throw new InvalidDataException("Invalid flipper dive artwork.");
        var timeline = new byte[4 * (DiveUpdates + SwimUpdates) + SplashUpdates];
        var poses = new byte[header[6] * PoseBytes];
        source.ReadExactly(timeline);
        source.ReadExactly(poses);
        if (((ReadOnlySpan<byte>)timeline).ContainsAnyExceptInRange((byte)0, (byte)(header[6] - 1)) || source.ReadByte() >= 0)
            throw new InvalidDataException("Invalid flipper dive animation sequence.");
        for (var facing = 0; facing < 4; facing++)
        {
            var dive = timeline.AsSpan(facing * DiveUpdates, DiveUpdates);
            var swim = timeline.AsSpan(4 * DiveUpdates + facing * SwimUpdates, SwimUpdates);
            if (!dive[..DiveLoop].SequenceEqual(dive[DiveLoop..]) ||
                !swim[..(SwimUpdates - SwimLoop)].SequenceEqual(swim[SwimLoop..]))
                throw new InvalidDataException("Native dive or swim animation did not loop at the observed boundary.");
        }
        return new(timeline, poses);
    }
}

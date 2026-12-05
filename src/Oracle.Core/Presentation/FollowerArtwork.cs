namespace Oracle.Core;

/// <summary>Four directions of original sprite artwork for a follower rig.</summary>
public sealed class FollowerArtwork
{
    private readonly SpritePoseTimeline[] _animations;
    public const int Size = 24;
    public IReadOnlyList<byte[][]> Poses { get; }

    /// <summary>The native movement-driven animation clock, absent from legacy artwork.</summary>
    public FollowerAnimationCadence? Cadence { get; }

    private FollowerArtwork(byte[][][] poses, SpritePoseTimeline[] animations, FollowerAnimationCadence? cadence)
        => (Poses, _animations, Cadence) = (poses, animations, cadence);

    public int PoseAt(int facing, int age) => _animations[facing].PoseAt(age);

    public static FollowerArtwork Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(4).AsSpan().SequenceEqual("ORFA"u8))
            throw new InvalidDataException("Invalid follower artwork.");
        FollowerAnimationCadence? cadence = reader.ReadByte() switch
        {
            1 => null,
            2 => new FollowerAnimationCadence(reader.ReadByte(), reader.ReadByte(),
                reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte()),
            _ => throw new InvalidDataException("Unsupported follower artwork version."),
        };
        if (cadence is { StepsPerMotionUpdate: 0 or > 8 })
            throw new InvalidDataException("Invalid follower animation cadence.");
        var poses = new byte[4][][];
        var animations = new SpritePoseTimeline[4];
        for (var direction = 0; direction < 4; direction++)
        {
            var loop = reader.ReadByte();
            var frames = reader.ReadByte();
            var count = reader.ReadByte();
            if (count is 0 || count > frames || loop >= frames)
                throw new InvalidDataException("Invalid follower animation timeline.");
            var sequence = reader.ReadBytes(frames);
            if (sequence.Length != frames || sequence.Any(index => index >= count))
                throw new InvalidDataException("Invalid follower animation pose index.");
            animations[direction] = new(sequence, loop);
            poses[direction] = new byte[count][];
            for (var pose = 0; pose < count; pose++)
            {
                poses[direction][pose] = new byte[Size * Size * 4];
                source.ReadExactly(poses[direction][pose]);
            }
        }
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected follower artwork payload.");
        return new(poses, animations, cadence);
    }
}

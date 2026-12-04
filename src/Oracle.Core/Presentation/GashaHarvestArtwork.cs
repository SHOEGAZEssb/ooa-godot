namespace Oracle.Core;

/// <summary>Original held poses and the three indexed Gasha tree shrink clips.</summary>
public sealed class GashaHarvestArtwork
{
    public const int Size = 24;
    public const int TreeSize = 32;
    private const int PoseBytes = Size * Size * 4;
    private const int ShrinkUpdates = 80;
    private readonly byte[] _poses;
    private readonly Dictionary<byte, ShrinkClip> _shrink;
    private readonly byte[][]? _laterRewards;

    private GashaHarvestArtwork(byte[] poses, Dictionary<byte, ShrinkClip> shrink, byte[][]? laterRewards)
        => (_poses, _shrink, _laterRewards) = (poses, shrink, laterRewards);

    public ReadOnlySpan<byte> Link => _poses.AsSpan(0, PoseBytes);
    public bool HasLaterRewards => _laterRewards is not null;
    public ReadOnlySpan<byte> Reward(int prize)
        => prize is >= 1 and <= 5 ? _poses.AsSpan(PoseBytes)
            : _laterRewards?[prize == 0 ? 0 : prize - 5] ?? [];
    public int ShrinkFrame(byte variant, int age) => _shrink[variant].Timeline[Math.Clamp(age, 0, ShrinkUpdates - 1)];
    public ReadOnlySpan<byte> ShrinkPixels(byte variant, int frame) => _shrink[variant].Frames[frame];

    private sealed record ShrinkClip(byte[] Timeline, byte[][] Frames);

    public static GashaHarvestArtwork Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        var signature = reader.ReadBytes(4);
        var version = reader.ReadByte();
        if (!signature.AsSpan().SequenceEqual("ORHA"u8) || version is not (1 or 2) || reader.ReadByte() != (byte)game)
            throw new InvalidDataException("Invalid Gasha harvest artwork.");
        var pixels = reader.ReadBytes(2 * PoseBytes);
        if (pixels.Length != 2 * PoseBytes)
            throw new InvalidDataException("Truncated Gasha held artwork.");
        var clips = new Dictionary<byte, ShrinkClip>();
        for (byte variant = 0x3d; variant <= 0x3f; variant++)
        {
            var count = reader.ReadByte();
            var timeline = reader.ReadBytes(ShrinkUpdates);
            if (count is 0 or > ShrinkUpdates || timeline.Length != ShrinkUpdates || timeline.Any(frame => frame >= count))
                throw new InvalidDataException("Invalid Gasha shrink animation.");
            var frames = new byte[count][];
            for (var frame = 0; frame < count; frame++)
            {
                frames[frame] = reader.ReadBytes(TreeSize * TreeSize);
                if (frames[frame].Length != TreeSize * TreeSize || frames[frame].Any(index => index > 31))
                    throw new InvalidDataException("Invalid Gasha shrink pixels.");
            }
            clips.Add(variant, new(timeline, frames));
        }
        byte[][]? laterRewards = null;
        if (version == 2)
        {
            laterRewards = new byte[5][];
            for (var index = 0; index < laterRewards.Length; index++)
            {
                laterRewards[index] = reader.ReadBytes(PoseBytes);
                if (laterRewards[index].Length != PoseBytes)
                    throw new InvalidDataException("Truncated Gasha reward artwork.");
            }
        }
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected data after Gasha harvest artwork.");
        return new(pixels, clips, laterRewards);
    }
}

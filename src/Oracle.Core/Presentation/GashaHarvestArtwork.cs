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

    private GashaHarvestArtwork(byte[] poses, Dictionary<byte, ShrinkClip> shrink) => (_poses, _shrink) = (poses, shrink);

    public ReadOnlySpan<byte> Link => _poses.AsSpan(0, PoseBytes);
    public ReadOnlySpan<byte> Ring => _poses.AsSpan(PoseBytes);
    public int ShrinkFrame(byte variant, int age) => _shrink[variant].Timeline[Math.Clamp(age, 0, ShrinkUpdates - 1)];
    public ReadOnlySpan<byte> ShrinkPixels(byte variant, int frame) => _shrink[variant].Frames[frame];

    private sealed record ShrinkClip(byte[] Timeline, byte[][] Frames);

    public static GashaHarvestArtwork Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORHA\x01"u8) || reader.ReadByte() != (byte)game)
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
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected data after Gasha harvest artwork.");
        return new(pixels, clips);
    }
}

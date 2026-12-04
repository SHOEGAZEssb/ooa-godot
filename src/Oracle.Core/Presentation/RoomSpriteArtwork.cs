namespace Oracle.Core;

/// <summary>A native room-positioned sprite composition and its measured animation.</summary>
public sealed class RoomSpriteArtwork
{
    private readonly SpritePoseTimeline _timeline;
    private readonly byte[][] _poses;

    public int Left { get; }
    public int Top { get; }
    public int Width { get; }
    public int Height { get; }
    public IReadOnlyList<byte[]> Poses => _poses;

    private RoomSpriteArtwork(int left, int top, int width, int height, byte[][] poses, SpritePoseTimeline timeline)
        => (Left, Top, Width, Height, _poses, _timeline) = (left, top, width, height, poses, timeline);

    public RoomSpriteAnimation CreateAnimation() => new(_timeline);

    public static string ResourceKey(LayoutAddress room, byte variant) => $"room-sprite-{room.Group:x2}{room.Index:x2}-{variant:x2}";

    public static RoomSpriteArtwork Read(Stream source, LayoutAddress room, byte variant)
    {
        Span<byte> header = stackalloc byte[15];
        source.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORRA\x01"u8) || header[5] != room.Group || header[6] != room.Index || header[7] != variant ||
            header[10] == 0 || header[11] == 0 || header[13] == 0 || header[12] >= header[13] ||
            header[14] == 0 || header[14] > header[13])
            throw new InvalidDataException("Invalid room sprite artwork header.");
        var frames = new (byte Duration, byte Pose)[header[13]];
        for (var index = 0; index < frames.Length; index++)
        {
            var duration = source.ReadByte();
            var pose = source.ReadByte();
            if (duration <= 0 || pose < 0 || pose >= header[14])
                throw new InvalidDataException("Invalid room sprite artwork animation.");
            frames[index] = ((byte)duration, (byte)pose);
        }

        var poses = new byte[header[14]][];
        for (var index = 0; index < poses.Length; index++)
        {
            poses[index] = new byte[header[10] * header[11] * 4];
            source.ReadExactly(poses[index]);
        }
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes following room sprite artwork.");
        return new(header[8], header[9], header[10], header[11], poses, SpritePoseTimeline.FromDurations(frames, header[12]));
    }
}

namespace Oracle.Core;

/// <summary>Original CGB sprite poses and per-update loop for a stationary NPC.</summary>
public sealed class NpcIdleArtwork(byte[][] poses, byte[] frames, int loop, byte[] talkGrid)
{
    public const int Size = 24;
    private const int PoseBytes = Size * Size * 4;
    public const int TalkGridRadius = 9;
    private const int TalkGridWidth = TalkGridRadius * 2 + 1;
    public IReadOnlyList<byte[]> Poses => poses;
    public ReadOnlySpan<byte> TalkGrid => talkGrid;
    private readonly SpritePoseTimeline _timeline = new(frames, loop);
    public int FrameCount => _timeline.Count;

    public int PoseAt(int tick) => _timeline.PoseAt(tick);

    public static NpcIdleArtwork Read(Stream source, NpcTalkPlacement placement)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORNA\x01"u8))
            throw new InvalidDataException("Invalid stationary NPC artwork.");
        var geometry = reader.ReadBytes(4);
        var loop = reader.ReadByte();
        var count = reader.ReadByte();
        var poseCount = reader.ReadByte();
        if (!geometry.AsSpan().SequenceEqual(new byte[] { placement.X, placement.Y, placement.RadiusY, placement.RadiusX }) ||
            count == 0 || loop >= count || poseCount == 0 || poseCount > count)
            throw new InvalidDataException("The stationary NPC artwork does not match the placement.");
        var frames = reader.ReadBytes(count);
        if (frames.Length != count || frames.Any(pose => pose >= poseCount))
            throw new InvalidDataException("Invalid stationary NPC animation.");
        var poses = new byte[poseCount][];
        for (var index = 0; index < poseCount; index++)
        {
            poses[index] = reader.ReadBytes(PoseBytes);
            if (poses[index].Length != PoseBytes)
                throw new InvalidDataException("Truncated stationary NPC artwork.");
        }
        var grid = reader.ReadBytes(TalkGridWidth * TalkGridWidth * 4);
        if (grid.Length != TalkGridWidth * TalkGridWidth * 4 || grid.Any(value => value > 1) || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid NPC talk grid.");
        return new(poses, frames, loop, grid);
    }
}

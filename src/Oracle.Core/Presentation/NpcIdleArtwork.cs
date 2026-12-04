namespace Oracle.Core;

/// <summary>Original CGB sprite poses with an optional scene-triggered departure.</summary>
public sealed class NpcIdleArtwork(byte[][] poses, byte[] frames, int loop, byte[] talkGrid)
{
    public const int Size = 24;
    private const int PoseBytes = Size * Size * 4;
    public const int TalkGridRadius = 9;
    private const int TalkGridWidth = TalkGridRadius * 2 + 1;
    public IReadOnlyList<byte[]> Poses => poses;
    public ReadOnlySpan<byte> TalkGrid => talkGrid;
    private readonly SpritePoseTimeline _timeline = new(frames, loop);
    private byte _idleLead;
    private Departure? _departure;
    private byte[]? _floatingImageCues;
    private (sbyte Left, sbyte Right, sbyte Y) _floatingImageOffsets;
    public byte CastCue => _departure?.Cue ?? 0;
    public int FrameCount => _timeline.Count;
    public bool EmitsFloatingImages => _floatingImageCues is not null;

    public int PoseAt(int tick) => _timeline.PoseAt(tick);

    /// <summary>Resolve the phase of a floating image emission on the current animation update.</summary>
    public (int X, int Y, bool VeerRight)? FloatingImageCueAt(int tick)
    {
        var cue = _floatingImageCues is { } cues && tick >= 0 ? cues[_timeline.IndexAt(tick)] : 0;
        return cue switch
        {
            1 => (_floatingImageOffsets.Left, _floatingImageOffsets.Y, false),
            2 => (_floatingImageOffsets.Right, _floatingImageOffsets.Y, true),
            _ => null,
        };
    }

    /// <summary>Resolve the pose and displacement of a staged actor at the given room update.</summary>
    public NpcStagePose? At(int idleAge, int? cueAge)
    {
        if (_departure is not { } departure || cueAge is not int elapsed || elapsed < departure.TurnAfter)
            return new(PoseAt(Math.Max(0, idleAge + _idleLead)), 0, 0);
        if (elapsed >= departure.HideAfter)
            return null;
        var moved = Math.Max(0, elapsed - departure.MoveAfter);
        return new(departure.Animation.PoseAt(elapsed - departure.TurnAfter), moved * departure.StepX, moved * departure.StepY);
    }

    private sealed record Departure(byte Cue, byte TurnAfter, ushort MoveAfter, ushort HideAfter,
        sbyte StepX, sbyte StepY, SpritePoseTimeline Animation);

    public static NpcIdleArtwork Read(Stream source, NpcTalkPlacement placement)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(4).AsSpan().SequenceEqual("ORNA"u8))
            throw new InvalidDataException("Invalid stationary NPC artwork.");
        var version = reader.ReadByte();
        if (version is not (1 or 2 or 3))
            throw new InvalidDataException("Invalid NPC artwork version.");
        var geometry = reader.ReadBytes(4);
        var loop = reader.ReadByte();
        var count = reader.ReadByte();
        var poseCount = reader.ReadByte();
        if (!geometry.AsSpan().SequenceEqual(new byte[] { placement.X, placement.Y, placement.RadiusY, placement.RadiusX }) ||
            count == 0 || loop >= count || poseCount == 0 || version != 2 && poseCount > count)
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
        if (grid.Length != TalkGridWidth * TalkGridWidth * 4 || grid.Any(value => value > 1))
            throw new InvalidDataException("Invalid NPC talk grid.");
        var result = new NpcIdleArtwork(poses, frames, loop, grid);
        if (version == 2)
        {
            result._idleLead = reader.ReadByte();
            var cue = reader.ReadByte();
            var turnAfter = reader.ReadByte();
            var moveAfter = reader.ReadUInt16();
            var hideAfter = reader.ReadUInt16();
            var dx = reader.ReadSByte();
            var dy = reader.ReadSByte();
            var departureLoop = reader.ReadByte();
            var departureCount = reader.ReadByte();
            var animated = reader.ReadBytes(departureCount);
            if (cue == 0 || turnAfter >= moveAfter || moveAfter >= hideAfter ||
                (dx == 0) == (dy == 0) || Math.Abs((int)dx) > 4 || Math.Abs((int)dy) > 4 ||
                animated.Length != departureCount || animated.Any(pose => pose >= poseCount))
                throw new InvalidDataException("Invalid NPC departure artwork.");
            result._departure = new(cue, turnAfter, moveAfter, hideAfter, dx, dy, new(animated, departureLoop));
        }
        else if (version == 3)
        {
            result._floatingImageOffsets = (reader.ReadSByte(), reader.ReadSByte(), reader.ReadSByte());
            var cues = reader.ReadBytes(count);
            if (cues.Length != count || cues.Any(cue => cue > 2) || !cues.Any(cue => cue != 0))
                throw new InvalidDataException("Invalid NPC floating image cues.");
            result._floatingImageCues = cues;
        }
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after NPC artwork.");
        return result;
    }
}

public readonly record struct NpcStagePose(int Index, int OffsetX, int OffsetY);

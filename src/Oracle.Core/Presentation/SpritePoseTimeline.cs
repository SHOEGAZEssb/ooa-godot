namespace Oracle.Core;

/// <summary>A native intro and repeating set of sprite poses measured in game updates.</summary>
internal sealed class SpritePoseTimeline
{
    private readonly byte[] _poses;
    internal int LoopStart { get; }
    internal int Count => _poses.Length;

    internal SpritePoseTimeline(byte[] poses, int loopStart)
    {
        if (poses.Length == 0 || (uint)loopStart >= poses.Length)
            throw new InvalidDataException("A pose timeline requires an in-range loop.");
        (_poses, LoopStart) = (poses.ToArray(), loopStart);
    }

    internal int IndexAt(int tick) => tick < Count ? tick : LoopStart + (tick - LoopStart) % (Count - LoopStart);
    internal int PoseAt(int tick) => _poses[IndexAt(tick)];

    internal static SpritePoseTimeline FromDurations((byte Duration, byte Pose)[] frames, int loopFrame)
    {
        if ((uint)loopFrame >= frames.Length || frames.Any(frame => frame.Duration == 0))
            throw new InvalidDataException("A timed pose sequence has an invalid loop or frame duration.");
        var start = frames.Take(loopFrame).Sum(frame => frame.Duration);
        var poses = new byte[frames.Sum(frame => frame.Duration)];
        var at = 0;
        foreach (var (duration, pose) in frames)
        {
            poses.AsSpan(at, duration).Fill(pose);
            at += duration;
        }
        return new(poses, start);
    }
}

/// <summary>Restart an authored animation when its room or story placement becomes active.</summary>
public sealed class RoomSpriteAnimation
{
    private readonly SpritePoseTimeline _timeline;
    private int _tick = -1;

    internal RoomSpriteAnimation(SpritePoseTimeline timeline) => _timeline = timeline;

    public bool IsVisible => _tick >= 0;
    public int? Pose => IsVisible ? _timeline.PoseAt(_tick) : null;

    public void Tick(bool admitted)
    {
        if (!admitted)
            _tick = -1;
        else if (++_tick == _timeline.Count)
            _tick = _timeline.LoopStart;
    }
}

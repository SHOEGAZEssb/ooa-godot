namespace Oracle.Core;

/// <summary>One fixed-tick capture point in a verified spring Temple Remains crossing.</summary>
public readonly record struct TempleScrollFrame(byte CameraX, WalkingPosition Position, byte State, byte ScrollMode,
    byte CameraY = 0)
{
    public bool IsComplete => State == 2;
}

/// <summary>Motion and handoff for small spring Temple Remains screens, after destination admission.</summary>
public static class TempleScroll
{
    // Five updates set up the destination graphics; two finish and hand back input.
    private const int Setup = 5;
    private const int Finish = 2;
    public const int Duration = Setup + RoomBackground.Width / ScrollMotion.CameraSpeed + Finish;

    public static int DurationFor(ScreenEdge direction) => Setup + ScrollMotion.At(direction, 0, Setup).MoveTicks + Finish;

    /// <summary>Return the native coordinates and transition state after an update, or at admission (tick zero).</summary>
    public static TempleScrollFrame AtTick(WalkingPosition origin, int tick, ScreenEdge direction = ScreenEdge.Right)
    {
        var motion = ScrollMotion.At(direction, tick, Setup);
        var duration = Setup + motion.MoveTicks + Finish;
        if ((uint)tick > duration)
            throw new ArgumentOutOfRangeException(nameof(tick));

        var extent = motion.MoveTicks * ScrollMotion.CameraSpeed;
        var camera = (byte)((motion.Sign == 1 ? 0 : extent) + motion.CameraDisplacement);
        var finished = tick == duration;
        var position = motion.MoveLink(origin, finished ? extent : 0);
        var state = tick switch { 0 => 3, 1 => 4, _ when finished => 2, _ => 5 };
        return new TempleScrollFrame(motion.Vertical ? (byte)0 : camera, position, (byte)state,
            (byte)(finished ? 1 : 8), motion.Vertical ? camera : (byte)0);
    }
}

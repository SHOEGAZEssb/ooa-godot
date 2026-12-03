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
    private const int CameraSpeed = 4;
    public const int Duration = Setup + RoomBackground.Width / CameraSpeed + Finish;

    public static int DurationFor(ScreenEdge direction) => Setup + Extent(direction) / CameraSpeed + Finish;

    /// <summary>Return the native coordinates and transition state after an update, or at admission (tick zero).</summary>
    public static TempleScrollFrame AtTick(WalkingPosition origin, int tick, ScreenEdge direction = ScreenEdge.Right)
    {
        var extent = Extent(direction);
        var duration = DurationFor(direction);
        if ((uint)tick > duration)
            throw new ArgumentOutOfRangeException(nameof(tick));

        var vertical = direction is ScreenEdge.Up or ScreenEdge.Down;
        var forward = direction is ScreenEdge.Right or ScreenEdge.Down;
        var motion = Math.Clamp(tick - Setup, 0, extent / CameraSpeed);
        var displacement = motion * CameraSpeed;
        var camera = (byte)(forward ? displacement : extent - displacement);
        var finished = tick == duration;
        var drift = motion * (vertical ? 0x80 : 0x60) - (finished ? extent << 8 : 0);
        drift = forward ? drift : -drift;
        var position = vertical ? origin with { Y = unchecked((ushort)(origin.Y + drift)) }
            : origin with { X = unchecked((ushort)(origin.X + drift)) };
        var state = tick switch { 0 => 3, 1 => 4, _ when finished => 2, _ => 5 };
        return new TempleScrollFrame(vertical ? (byte)0 : camera, position, (byte)state,
            (byte)(finished ? 1 : 8), vertical ? camera : (byte)0);
    }

    private static int Extent(ScreenEdge direction) => direction switch
    {
        ScreenEdge.Left or ScreenEdge.Right => RoomBackground.Width,
        ScreenEdge.Up or ScreenEdge.Down => RoomBackground.Height,
        _ => throw new ArgumentOutOfRangeException(nameof(direction)),
    };
}

namespace Oracle.Core;

/// <summary>One fixed-tick capture point in the verified Seasons spring crossing.</summary>
public readonly record struct TempleScrollFrame(byte CameraX, WalkingPosition Position, byte State, byte ScrollMode)
{
    public bool IsComplete => State == 2;
}

/// <summary>Motion and handoff for the default Temple Remains horizontal crossing, after destination admission.</summary>
public static class TempleScroll
{
    public const int Duration = 47;

    /// <summary>Return the native coordinates and transition state after an update, or at admission (tick zero).</summary>
    public static TempleScrollFrame AtTick(WalkingPosition from, int tick, ScreenEdge direction = ScreenEdge.Right)
    {
        if (direction is not (ScreenEdge.Left or ScreenEdge.Right))
            throw new ArgumentOutOfRangeException(nameof(direction));
        if ((uint)tick > Duration)
            throw new ArgumentOutOfRangeException(nameof(tick));

        // The native graphics setup occupies five updates. Then 40 updates move
        // the camera by four pixels and Link by 0.375 pixels per update.
        var motion = Math.Clamp(tick - 5, 0, 40);
        var right = direction == ScreenEdge.Right;
        var cameraX = (byte)(right ? motion * 4 : 160 - motion * 4);
        var finished = tick == Duration;
        var drift = motion * 0x60 - (finished ? 160 << 8 : 0);
        var x = unchecked((ushort)(from.X + (right ? drift : -drift)));
        var state = tick switch { 0 => 3, 1 => 4, Duration => 2, _ => 5 };
        return new TempleScrollFrame(cameraX, new WalkingPosition(x, from.Y), (byte)state, (byte)(finished ? 1 : 8));
    }
}

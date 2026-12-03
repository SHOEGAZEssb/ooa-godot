namespace Oracle.Core;

/// <summary>One fixed-tick capture point in the verified Seasons spring east crossing.</summary>
public readonly record struct TempleScrollFrame(byte CameraX, WalkingPosition Position, byte State, byte ScrollMode)
{
    public bool IsComplete => State == 2;
}

/// <summary>Motion and handoff for the default Temple Remains east crossing, after destination admission.</summary>
public static class TempleScroll
{
    public const int Duration = 47;

    /// <summary>Return the native coordinates and transition state after an update, or at admission (tick zero).</summary>
    public static TempleScrollFrame AtTick(WalkingPosition from, int tick)
    {
        if ((uint)tick > Duration)
            throw new ArgumentOutOfRangeException(nameof(tick));

        // The native graphics setup occupies five updates. Then 40 updates move
        // the camera by four pixels and Link by 0.375 pixels per update.
        var motion = Math.Clamp(tick - 5, 0, 40);
        var cameraX = (byte)(motion * 4);
        var finished = tick == Duration;
        var x = unchecked((ushort)(from.X + motion * 0x60 - (finished ? 160 << 8 : 0)));
        var state = tick switch { 0 => 3, 1 => 4, Duration => 2, _ => 5 };
        return new TempleScrollFrame(cameraX, new WalkingPosition(x, from.Y), (byte)state, (byte)(finished ? 1 : 8));
    }
}

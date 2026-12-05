namespace Oracle.Core;

/// <summary>One fixed-tick sample in an ordinary small-room crossing.</summary>
public readonly record struct SmallRoomScrollFrame(byte CameraX, WalkingPosition Position, byte State, byte ScrollMode,
    byte CameraY = 0, WalkingPosition? PublishedPosition = null)
{
    public bool IsComplete => State == 2;
    public WalkingPosition DisplayPosition => PublishedPosition ?? Position;
}

/// <summary>Shared small-room scroll and handoff, after destination admission.</summary>
public static class SmallRoomScroll
{
    // Five updates set up the destination graphics; two finish and hand back input.
    /// <summary>Convert local fixed point to source-relative pixels, including negative scroll drift.</summary>
    public static (int X, int Y) PixelPosition(WalkingPosition position, ScreenEdge? direction)
    {
        var x = position.X >> 8;
        var y = position.Y >> 8;
        // Only left/up drift can wrap through zero. Coordinates $80–$9f
        // normally belong to the right half of a small room, not negative x.
        if (direction == ScreenEdge.Left && x >= 0xf0)
            x -= 0x100;
        if (direction == ScreenEdge.Up && y >= 0xf0)
            y -= 0x100;
        return (x, y);
    }

    private const int Setup = 5;
    private const int Finish = 2;
    public const int Duration = Setup + RoomBackground.Width / ScrollMotion.CameraSpeed + Finish;

    public static int DurationFor(ScreenEdge direction) => Setup + ScrollMotion.At(direction, 0, Setup).MoveTicks + Finish;

    /// <summary>Return the native coordinates and transition state after an update, or at admission (tick zero).</summary>
    public static SmallRoomScrollFrame AtTick(WalkingPosition origin, int tick, ScreenEdge direction = ScreenEdge.Right,
        RoomScrollTiming? timing = null)
    {
        var setup = timing?.Setup ?? Setup;
        var motion = ScrollMotion.At(direction, tick, setup);
        var duration = setup + motion.MoveTicks + (timing?.Settle ?? Finish);
        if ((uint)tick > duration)
            throw new ArgumentOutOfRangeException(nameof(tick));

        var extent = motion.MoveTicks * ScrollMotion.CameraSpeed;
        var camera = (byte)((motion.Sign == 1 ? 0 : extent) + motion.CameraDisplacement);
        var finished = tick == duration;
        var wrap = finished ? extent : 0;
        var lead = timing?.ActorLead ?? 0;
        var position = ScrollMotion.At(direction, tick + lead, setup).MoveLink(origin, wrap);
        WalkingPosition? published = lead != 0 && !finished ? motion.MoveLink(origin, wrap) : null;
        var state = tick switch { 0 => 3, 1 => 4, _ when finished => 2, _ => 5 };
        return new SmallRoomScrollFrame(motion.Vertical ? (byte)0 : camera, position, (byte)state,
            (byte)(finished ? 1 : 8), motion.Vertical ? camera : (byte)0, published);
    }
}

namespace Oracle.Core;

/// <summary>A large-room transition before returning input to Link.</summary>
public readonly record struct DungeonScrollFrame(WalkingPosition Position, RoomCamera Camera, byte State, byte ScrollMode,
    byte VramOriginY)
{
    public bool IsComplete => State == 2;
    public byte Scy => unchecked((byte)(Camera.Y + VramOriginY - 16));
}

public static class DungeonScroll
{
    private const int SetupTicks = 4;
    private const int VerticalFinishTicks = 8;
    private const int HorizontalFinishTicks = 12;
    public const int Duration = SetupTicks + RoomBackground.Height / ScrollMotion.CameraSpeed + VerticalFinishTicks;

    public static int DurationFor(ScreenEdge direction) => DurationOf(ScrollMotion.At(direction, 0, SetupTicks));

    /// <summary>Sample the source-relative camera and Link position, then settle in destination coordinates.</summary>
    public static DungeonScrollFrame AtTick(WalkingPosition start, int tick, ScreenEdge direction, byte vramOriginY = 0)
    {
        var motion = ScrollMotion.At(direction, tick, SetupTicks);
        var duration = DurationOf(motion);
        if ((uint)tick > duration)
            throw new ArgumentOutOfRangeException(nameof(tick));
        var finished = tick == duration;
        var extent = motion.Vertical ? RoomLayout.LargePixelHeight : RoomLayout.LargePixelWidth;
        var position = motion.MoveLink(start, finished ? extent : 0);
        var camera = RoomCamera.CenterAt(finished ? position : start, RoomLayout.LargePixelWidth, RoomLayout.LargePixelHeight);
        if (!finished)
            camera = motion.Vertical ? camera with { Y = camera.Y + motion.CameraDisplacement }
                : camera with { X = camera.X + motion.CameraDisplacement };

        // Preserve the vertical circular-map origin across room visits.
        var nextVramOriginY = finished && motion.Vertical
            ? unchecked((byte)(vramOriginY + motion.Sign * extent)) : vramOriginY;
        return new DungeonScrollFrame(position, camera, tick == 0 ? (byte)3 : finished ? (byte)2 : (byte)5,
            finished ? (byte)1 : (byte)8, nextVramOriginY);
    }

    private static int DurationOf(ScrollMotion motion)
        => SetupTicks + motion.MoveTicks + (motion.Vertical ? VerticalFinishTicks : HorizontalFinishTicks);
}

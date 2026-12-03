namespace Oracle.Core;

/// <summary>A room-local top-left camera position in native pixels.</summary>
public readonly record struct RoomCamera(int X, int Y)
{
    public static RoomCamera CenterAt(WalkingPosition subject, int roomWidth, int roomHeight)
        => new(Math.Clamp((subject.X >> 8) - RoomBackground.Width / 2, 0, roomWidth - RoomBackground.Width),
            Math.Clamp((subject.Y >> 8) - RoomBackground.Height / 2, 0, roomHeight - RoomBackground.Height));

    /// <summary>The native camera moves each axis at most one pixel per update.</summary>
    public RoomCamera Follow(WalkingPosition subject, int roomWidth, int roomHeight)
    {
        var target = CenterAt(subject, roomWidth, roomHeight);
        return new RoomCamera(X + Math.Sign(target.X - X), Y + Math.Sign(target.Y - Y));
    }
}

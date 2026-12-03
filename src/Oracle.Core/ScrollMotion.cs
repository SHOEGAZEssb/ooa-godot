namespace Oracle.Core;

/// <summary>Native camera travel and fixed-point Link drift shared by indoor screen scrolls.</summary>
internal readonly record struct ScrollMotion(bool Vertical, int Sign, int Updates)
{
    internal const int CameraSpeed = 4;
    private static int Extent(bool vertical) => vertical ? RoomBackground.Height : RoomBackground.Width;

    internal static ScrollMotion At(ScreenEdge direction, int tick, int setup)
    {
        var (vertical, sign) = direction switch
        {
            ScreenEdge.Up => (true, -1),
            ScreenEdge.Right => (false, 1),
            ScreenEdge.Down => (true, 1),
            ScreenEdge.Left => (false, -1),
            _ => throw new ArgumentOutOfRangeException(nameof(direction)),
        };
        return new(vertical, sign, Math.Clamp(tick - setup, 0, Extent(vertical) / CameraSpeed));
    }

    internal int MoveTicks => Extent(Vertical) / CameraSpeed;
    internal int CameraDisplacement => Sign * Updates * CameraSpeed;

    internal WalkingPosition MoveLink(WalkingPosition origin, int wrap)
    {
        var drift = Sign * (Updates * (Vertical ? 0x80 : 0x60) - (wrap << 8));
        return Vertical ? origin with { Y = unchecked((ushort)(origin.Y + drift)) }
            : origin with { X = unchecked((ushort)(origin.X + drift)) };
    }
}

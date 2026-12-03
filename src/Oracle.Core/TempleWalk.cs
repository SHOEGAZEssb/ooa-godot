namespace Oracle.Core;

/// <summary>Ordinary ground movement and both horizontal crossings for the spring temple pair.</summary>
public sealed class TempleWalk(GroundWalking walking, RoomCollision west, RoomCollision east)
{
    public const byte WestRoom = 0x14;
    public const byte EastRoom = 0x15;
    private TempleScrollFrame _frame;
    private ScreenEdge? _scroll;
    private WalkingPosition _scrollStart;
    private int _scrollTick;

    /// <summary>The room whose local coordinates are current until the scroll completes.</summary>
    public byte Room { get; private set; } = WestRoom;
    public WalkingPosition Position { get; private set; } = new(0x9680, 0x3880);
    public ScreenEdge? Scrolling => _scroll;
    public byte AdjacentWalls { get; private set; }
    public byte AngleFor(DPad buttons) => walking.AngleFor(buttons);
    public int CompletedCrossings { get; private set; }
    public int CameraX => _scroll is null ? RoomOrigin : _frame.CameraX;
    public int WorldX => _scroll == ScreenEdge.Left
        ? RoomOrigin + (unchecked((short)Position.X) >> 8)
        : RoomOrigin + (Position.X >> 8);

    private int RoomOrigin => Room == WestRoom ? 0 : RoomBackground.Width;

    /// <summary>Advance one simulation tick. Scroll consumes ticks rather than the held input.</summary>
    public void Tick(DPad buttons)
    {
        if (_scroll is { } direction)
        {
            _frame = TempleScroll.AtTick(_scrollStart, ++_scrollTick, direction);
            Position = _frame.Position;
            if (_frame.IsComplete)
            {
                Room = Room == WestRoom ? EastRoom : WestRoom;
                _scroll = null;
                CompletedCrossings++;
            }

            return;
        }

        var collision = (Room == WestRoom ? west : east).Tiles;
        AdjacentWalls = walking.ScanWalls(Position, collision);
        var angle = AngleFor(buttons);
        if ((angle & 0x80) != 0)
            return;

        var moved = walking.StepWithMask(Position, angle, AdjacentWalls);
        var edge = RoomBoundary.Check(Game.Seasons, Room, large: false, outdoors: true, moved.Position, angle, delay: 0);
        if (!GroundWalking.IsOrdinaryGround(edge.Position, collision))
            return;

        Position = edge.Position;
        if (edge.Request != (Room == WestRoom ? ScreenEdge.Right : ScreenEdge.Left))
            return;

        var request = edge.Request.Value;
        var destination = (Room == WestRoom ? east : west).Tiles;
        var landing = TempleScroll.AtTick(Position, TempleScroll.Duration, request).Position;
        if (!GroundWalking.IsOrdinaryGround(landing, destination))
            return;

        var x = landing.X >> 8;
        var y = landing.Y >> 8;
        if (walking.BlocksProbe(destination[(y & 0xf0) | (x >> 4)], x, y))
            return;

        _scroll = request;
        _scrollTick = 0;
        _scrollStart = Position;
        _frame = TempleScroll.AtTick(_scrollStart, 0, request);
    }
}

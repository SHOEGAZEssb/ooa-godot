namespace Oracle.Core;

/// <summary>The ground data needed to admit a logical room without creating a room-specific actor.</summary>
public sealed record LogicalRoomGround(LayoutAddress Address, TilesetFields Tileset, RoomCollision Collision, RoomTerrain Terrain)
{
    public bool Large => Address.Group >= 4;
    public bool Outdoors => (Tileset.Flags & 1) != 0;
}

/// <summary>Ordinary ground movement and same-tileset scrolls between admitted overworld rooms.</summary>
public sealed class LogicalRoomWalk(GroundWalking walking, OverworldEdges edges, WarpCatalog warps,
    Func<LayoutAddress, LogicalRoomGround?> admit, LogicalRoomGround initial, WalkingPosition start)
{
    private sealed record Transition(ScreenEdge Direction, LogicalRoomGround Destination, WalkingPosition Start);
    private Transition? _transition;
    private int _scrollTick;

    public LogicalRoomGround Room { get; private set; } = initial;
    public WalkingPosition Position { get; private set; } = start;
    public byte PoseAngle { get; private set; } = 0xff;
    public byte AdjacentWalls { get; private set; }
    public ScreenEdge? Scrolling => _transition?.Direction;
    public LayoutAddress? Destination => _transition?.Destination.Address;
    public SmallRoomScrollFrame ScrollFrame { get; private set; }

    public void Tick(DPad buttons)
    {
        PoseAngle = walking.AngleFor(buttons);
        if (_transition is { } active)
        {
            ScrollFrame = SmallRoomScroll.AtTick(active.Start, ++_scrollTick, active.Direction);
            Position = ScrollFrame.Position;
            if (ScrollFrame.IsComplete)
            {
                Room = active.Destination;
                _transition = null;
            }
            return;
        }

        var move = walking.MoveInRoom(Room.Address.Index, Room.Large, Room.Outdoors, Room.Collision.Tiles,
            Position, PoseAngle, out var walls, Room.Terrain);
        Position = move.Position;
        AdjacentWalls = walls;
        if (move.Request is not { } direction || Room.Large || !Room.Outdoors ||
            edges.Neighbor(Room.Address, direction, (byte)(Position.X >> 8), warps) is not { } target ||
            admit(target) is not { } proposed || proposed.Large || !proposed.Outdoors || proposed.Tileset != Room.Tileset)
            return;

        var landing = SmallRoomScroll.AtTick(Position, SmallRoomScroll.DurationFor(direction), direction).Position;
        if (!GroundWalking.IsOrdinaryGround(landing, proposed.Collision.Tiles))
            return;
        var x = landing.X >> 8;
        var y = landing.Y >> 8;
        if (walking.BlocksProbe(proposed.Collision.Tiles[(y & 0xf0) | (x >> 4)], x, y))
            return;

        _transition = new(direction, proposed, Position);
        _scrollTick = 0;
        ScrollFrame = SmallRoomScroll.AtTick(Position, 0, direction);
    }
}

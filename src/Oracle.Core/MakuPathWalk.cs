namespace Oracle.Core;

/// <summary>Ordinary ground walking in the first large room of the Ages Maku Path.</summary>
public sealed class MakuPathWalk(GroundWalking walking, RoomCollision room)
{
    public const int Width = 240;
    public const int Height = 176;
    private static readonly WalkingPosition Arrival = new(0x7800, 0x9500);

    public WalkingPosition Position { get; private set; } = Arrival;
    public RoomCamera Camera { get; private set; } = RoomCamera.CenterAt(Arrival, Width, Height);
    public byte Angle { get; private set; } = 0xff;
    public byte AdjacentWalls { get; private set; }

    public void Tick(DPad input)
    {
        Angle = walking.AngleFor(input);
        var frame = Move(walking, room.Tiles, Position, Angle, out var walls);
        AdjacentWalls = walls;
        Position = frame.Position;
        Camera = Camera.Follow(Position, Width, Height);
    }

    internal static BoundaryFrame Move(GroundWalking walking, ReadOnlySpan<byte> collision,
        WalkingPosition position, byte angle, out byte walls)
    {
        walls = walking.ScanWalls(position, collision);
        var moved = walking.StepWithMask(position, angle, walls);
        var edge = RoomBoundary.Check(Game.Ages, MakuWalk.PathRoom, large: true, outdoors: false,
            moved.Position, angle, delay: 0);
        return GroundWalking.IsOrdinaryGround(edge.Position, collision)
            ? edge : new BoundaryFrame(position, 0, null);
    }
}

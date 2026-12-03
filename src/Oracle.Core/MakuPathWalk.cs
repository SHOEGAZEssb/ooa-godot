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
        AdjacentWalls = walking.ScanWalls(Position, room.Tiles);
        var moved = walking.StepWithMask(Position, Angle, AdjacentWalls);
        var edge = RoomBoundary.Check(Game.Ages, 4, large: true, outdoors: false, moved.Position, Angle, delay: 0);
        if (GroundWalking.IsOrdinaryGround(edge.Position, room.Tiles))
            Position = edge.Position;

        Camera = Camera.Follow(Position, Width, Height);
    }
}

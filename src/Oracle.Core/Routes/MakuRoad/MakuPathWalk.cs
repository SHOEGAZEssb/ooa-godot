namespace Oracle.Core;

/// <summary>Ordinary ground walking in the first large room of the Ages Maku Path.</summary>
public sealed class MakuPathWalk(GroundWalking walking, RoomCollision room)
{
    private static readonly WalkingPosition Arrival = new(0x7800, 0x9500);

    public WalkingPosition Position { get; private set; } = Arrival;
    public RoomCamera Camera { get; private set; } = RoomCamera.CenterAt(Arrival, RoomLayout.LargePixelWidth, RoomLayout.LargePixelHeight);
    public byte Angle { get; private set; } = 0xff;
    public byte AdjacentWalls { get; private set; }

    public void Tick(DPad input)
    {
        Angle = walking.AngleFor(input);
        var frame = walking.MoveInRoom(MakuWalk.PathRoom, large: true, outdoors: false, room.Tiles, Position, Angle, out var walls);
        AdjacentWalls = walls;
        Position = frame.Position;
        Camera = Camera.Follow(Position, RoomLayout.LargePixelWidth, RoomLayout.LargePixelHeight);
    }

}

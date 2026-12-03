namespace Oracle.Core;

/// <summary>Compose ground movement and one floor block in a large indoor room.</summary>
public sealed class PushBlockGround(
    GroundWalking walking, RoomTileState room, byte roomIndex, WalkingPosition start, int facing, BlockPushRule rule)
{
    private readonly PushBlock _block = new(rule, room);

    public WalkingPosition Position { get; internal set; } = start;
    public int Facing { get; internal set; } = facing;
    public byte Angle { get; internal set; } = 0xff;
    public byte Walls { get; private set; }
    public bool HasMoved => _block.HasMoved;
    public bool BlockPlaced => _block.Settled;
    public WalkingPosition? BlockSprite => _block.Sprite;

    /// <summary>Advance the controlled actor and block in one fixed update.</summary>
    public void Tick(DPad input)
    {
        Angle = walking.AngleFor(input);
        var moved = walking.MoveInRoom(roomIndex, large: true, outdoors: false,
            room.Collisions, Position, Angle, out var walls);
        Walls = walls;
        Facing = LinkWalkPose.FacingFromAngle(Facing, Angle);
        Position = _block.Tick(Position, moved.Position, input, Angle, Facing, walls);
    }
}

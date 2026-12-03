namespace Oracle.Core;

/// <summary>Compose ground movement and one floor block in a large indoor room.</summary>
public sealed class PushBlockGround(
    GroundWalking walking, RoomTileState room, byte roomIndex, WalkingPosition start, int facing, BlockPushRule rule,
    RoomTerrain? terrain = null)
{
    private readonly PushBlock _block = new(rule, room);
    private readonly int _entranceFacing = facing;

    public OrdinaryPit Pit { get; } = new(start);
    public LinkVitality Vitality { get; } = new();
    public WalkingPosition Position { get; internal set; } = start;
    public int Facing { get; internal set; } = facing;
    public byte Angle { get; internal set; } = 0xff;
    public byte Walls { get; private set; }
    public ScreenEdge? EdgeRequest { get; private set; }
    public bool HasMoved => _block.HasMoved;
    public bool BlockPlaced => _block.Settled;
    public WalkingPosition? BlockSprite => _block.Sprite;

    /// <summary>Advance the controlled actor and block in one fixed update.</summary>
    public void Tick(DPad input)
    {
        EdgeRequest = null;
        Vitality.BeginTick(applyQueuedDamage: !Pit.ControlsLocked);
        if (Pit.ControlsLocked)
        {
            Angle = 0xff;
            Position = Pit.AdvanceRecovery(Position, Vitality);
            if (Pit.Phase == PitPhase.Recovering)
                Facing = _entranceFacing;
            _block.Tick(Position, Position, DPad.None, Angle, Facing, 0);
            return;
        }

        Angle = walking.AngleFor(input);
        Facing = LinkWalkPose.FacingFromAngle(Facing, Angle);
        var position = Position;
        var surface = Pit.SampleFloor(ref position, terrain);
        Walls = walking.ScanWalls(position, room.Collisions);
        var moved = Pit.CanSteer
            ? walking.MoveFromFloor(roomIndex, large: true, outdoors: false,
                room.Collisions, position, Angle, Walls, surface, terrain, allowPits: true)
            : new BoundaryFrame(position, 0, null);
        EdgeRequest = moved.Request;
        Position = _block.Tick(position, moved.Position, input, Angle, Facing, Walls);
    }
}

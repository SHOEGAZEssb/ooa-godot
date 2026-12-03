namespace Oracle.Core;

/// <summary>Compose ground movement and ordinary floor blocks in a large indoor room.</summary>
public sealed class PushBlockGround(
    GroundWalking walking, RoomTileState room, byte roomIndex, WalkingPosition start, int facing, IReadOnlyList<BlockPushRule> rules,
    RoomTerrain? terrain = null, LinkVitality? vitality = null)
{
    private readonly PushBlock[] _blocks = rules.Select(rule => new PushBlock(rule, room, terrain)).ToArray();

    public PushBlockGround(GroundWalking walking, RoomTileState room, byte roomIndex, WalkingPosition start, int facing,
        BlockPushRule rule, RoomTerrain? terrain = null)
        : this(walking, room, roomIndex, start, facing, [rule], terrain) { }

    private readonly int _entranceFacing = facing;

    public OrdinaryPit Pit { get; } = new(start);
    public LinkVitality Vitality { get; } = vitality ?? new();
    public WalkingPosition Position { get; internal set; } = start;
    public int Facing { get; internal set; } = facing;
    public byte Angle { get; internal set; } = 0xff;
    public byte Walls { get; private set; }
    public ScreenEdge? EdgeRequest { get; private set; }
    internal int? LockedBlock { get; set; }
    public bool HasMovedFrom(int source) => _blocks.Any(block => block.Source == source && block.HasMoved);
    internal bool SettledFrom(int source) => _blocks.Any(block => block.Source == source && block.Settled);
    public bool HasMoved => _blocks.Length == 1 && _blocks[0].HasMoved;
    public bool BlockPlaced => _blocks.Length == 1 && _blocks[0].Settled;
    public WalkingPosition? BlockSprite => _blocks.FirstOrDefault(block => block.Sprite is not null)?.Sprite;
    public IReadOnlyDictionary<int, byte> ChangedTiles => room.ChangedTiles;
    public ReadOnlySpan<byte> Collisions => room.Collisions;

    /// <summary>Advance the controlled actor and block in one fixed update.</summary>
    public void Tick(DPad input) => Tick(input, advanceVitality: true);

    internal void Tick(DPad input, bool advanceVitality)
    {
        EdgeRequest = null;
        if (advanceVitality)
            Vitality.BeginTick(applyQueuedDamage: !Pit.ControlsLocked);
        if (Pit.ControlsLocked)
        {
            Angle = 0xff;
            Position = Pit.AdvanceRecovery(Position, Vitality);
            if (Pit.Phase == PitPhase.Recovering)
                Facing = _entranceFacing;
            Position = AdvanceBlocks(Position, Position, DPad.None, 0xff, 0);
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
        Position = AdvanceBlocks(position, moved.Position, input, Angle, Walls);
    }

    internal WalkingPosition TickUncontrolled(WalkingPosition before, WalkingPosition moved)
        => Position = AdvanceBlocks(before, moved, DPad.None, 0xff, 0);

    private WalkingPosition AdvanceBlocks(WalkingPosition before, WalkingPosition moved, DPad input, byte angle, byte walls)
    {
        // The original uses one reserved interaction for a moving block.
        var active = _blocks.FirstOrDefault(block => block.Sprite is not null);
        foreach (var block in _blocks)
        {
            var mayPush = block.Source != LockedBlock && (active is null || block == active);
            moved = block.Tick(before, moved, mayPush ? input : DPad.None, mayPush ? angle : (byte)0xff, Facing, walls);
            if (block.Sprite is not null)
                active = block;
        }
        return moved;
    }
}

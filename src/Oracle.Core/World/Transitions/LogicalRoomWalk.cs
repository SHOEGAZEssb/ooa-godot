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
    private int _frame;
    private Func<LogicalRoomGround, ScreenEdge?, byte, RoomEnemyActors>? _admitEnemies;
    private readonly RoomEnemyMemory _enemyMemory = new();
    private BodyContact _enemyBody;
    private LinkSwordArtwork? _swordArtwork;
    private RoomTileState _tiles = new(initial.Collision);
    private Func<LogicalRoomGround, RoomTileState, RoomRewardScripts>? _admitRewards;
    private RoomRewardScripts? _rewards;

    public LogicalRoomGround Room { get; private set; } = initial;
    public WalkingPosition Position { get; private set; } = start;
    public byte PoseAngle { get; private set; } = 0xff;
    public byte AdjacentWalls { get; private set; }
    public ScreenEdge? Scrolling => _transition?.Direction;
    public LayoutAddress? Destination => _transition?.Destination.Address;
    public SmallRoomScrollFrame ScrollFrame { get; private set; }

    public LinkVitality Vitality { get; } = new();
    public ItemInventory Inventory { get; } = new();
    public LinkSwordSwing Sword { get; } = new();
    public int Facing { get; private set; } = 2;
    public int Frame => _frame;
    public byte DefeatedSlots => _enemyMemory.DefeatedSlots(Room.Address.Index);
    public RoomEnemyActors? Enemies { get; private set; }
    public int TileRevision => _tiles.Revision;
    public IReadOnlyDictionary<int, byte> ChangedTiles => _tiles.ChangedTiles;
    public IReadOnlyList<RoomRewardCue> RewardCues { get; private set; } = [];

    /// <summary>Bind the rewards supplied by each room's imported native scripts.</summary>
    public void EnableRewards(Func<LogicalRoomGround, RoomTileState, RoomRewardScripts> factory)
    {
        _admitRewards = factory;
        _rewards = factory(Room, _tiles);
    }

    /// <summary>Attach the room's supported enemies and the native body-contact profile.</summary>
    public void EnableEnemies(Func<LogicalRoomGround, ScreenEdge?, byte, RoomEnemyActors> factory, BodyContact body,
        ScreenEdge? incoming = null)
    {
        (_admitEnemies, _enemyBody) = (factory, body);
        EnterEnemies(incoming);
    }

    private void EnterEnemies(ScreenEdge? incoming)
    {
        if (_admitEnemies is { } factory)
            Enemies = factory(Room, incoming, _enemyMemory.Enter(Room.Address.Index));
    }

    public void EnableSword(LinkSwordArtwork artwork, int initialFacing = 2)
    {
        if ((uint)initialFacing > 3)
            throw new ArgumentOutOfRangeException(nameof(initialFacing));
        (_swordArtwork, Facing) = (artwork, initialFacing);
    }

    public void Tick(DPad buttons, ItemButtons items = ItemButtons.None)
    {
        RewardCues = [];
        PoseAngle = walking.AngleFor(buttons);
        var frame = _frame++;
        Vitality.BeginTick(applyQueuedDamage: _transition is null);
        var swordAvailable = _swordArtwork is not null && Inventory.Level(InventoryItem.Sword) == 1 &&
            Vitality.Health > 0 && _transition is null;
        var started = Sword.Tick(Inventory.IsHeld(InventoryItem.Sword, items), swordAvailable, Vitality.Knockback == 0);
        if (_transition is null && (started || !Sword.Active) && Vitality.Knockback == 0)
            Facing = LinkWalkPose.FacingFromAngle(Facing, PoseAngle);
        if (_transition is { } active)
        {
            ScrollFrame = SmallRoomScroll.AtTick(active.Start, ++_scrollTick, active.Direction);
            Position = ScrollFrame.Position;
            if (ScrollFrame.IsComplete)
            {
                Room = active.Destination;
                _transition = null;
                _tiles = new RoomTileState(Room.Collision);
                _rewards = _admitRewards?.Invoke(Room, _tiles);
                EnterEnemies(active.Direction);
            }
            return;
        }

        if (Vitality.Knockback != 0)
        {
            AdjacentWalls = walking.ScanWalls(Position, _tiles.Collisions);
            Position = Vitality.ApplyRoomKnockback(warps.Game, Room.Address.Index, Room.Large, Room.Outdoors,
                walking, Position, AdjacentWalls);
            if (Vitality.Knockback != 0)
            {
                PoseAngle = 0xff;
                TickEnemies(frame);
                return;
            }
        }

        if (Sword.Active && !started)
            PoseAngle = 0xff;
        if (Vitality.Health > 0)
            MoveOnGround();
        if (_transition is null)
            TickEnemies(frame);
    }

    private void TickEnemies(int frame)
    {
        Enemies?.Tick(frame, Position);
        Enemies?.RememberDefeats(_enemyMemory, Room.Address.Index);
        // Original interaction updates run after the enemies and before fresh hit events.
        // This preview does not open or collect rewards, so it has no acquired-item flags yet.
        if (_rewards is { } rewards)
            RewardCues = rewards.Tick(Enemies?.EnemyCount, roomFlags: 0);
        if (Sword.Active && _swordArtwork is { } artwork)
            Enemies?.TrySword(artwork.BladeAt(Position, Facing, Sword.Phase), Position, _enemyBody);
        Enemies?.TryContact(_enemyBody, Vitality, Position);
    }

    private void MoveOnGround()
    {
        var move = walking.MoveInRoom(Room.Address.Index, Room.Large, Room.Outdoors, _tiles.Collisions,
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

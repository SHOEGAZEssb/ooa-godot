namespace Oracle.Core;

/// <summary>Room data linking one floor block to an enemy-gated shutter.</summary>
public readonly record struct BlockShutterRule(byte Room, BlockPushRule Push, byte InitialSource,
    byte InitialDestination, byte DoorTile, byte ClosedDoor, byte OpenDoor)
{
    public ScreenEdge Direction => Push.Allowed switch
    {
        DPad.Up => ScreenEdge.Up,
        DPad.Right => ScreenEdge.Right,
        DPad.Down => ScreenEdge.Down,
        DPad.Left => ScreenEdge.Left,
        _ => throw new InvalidOperationException("A shutter trigger requires a single push direction."),
    };

    public int Destination => Push.DestinationFor(Direction);
}

/// <summary>Compose reusable block motion, its trigger and the shutter it opens.</summary>
public sealed class BlockShutter
{
    private readonly RoomTileState _tiles;
    private readonly FloorBlockTrigger _trigger;
    private readonly DungeonShutter _shutter;

    public BlockShutter(GroundWalking walking, RoomCollision room, RoomTerrain terrain,
        WalkingPosition entry, int facing, BlockShutterRule rule)
    {
        Rule = rule;
        _tiles = new RoomTileState(room);
        _shutter = new DungeonShutter(_tiles, rule.DoorTile, rule.ClosedDoor, rule.OpenDoor);
        Movement = new PushBlockGround(walking, _tiles, rule.Room, entry, facing, rule.Push, terrain);
        var binding = new FloorBlockTriggerBinding(new(rule.Room, (byte)rule.Push.Source, 1), rule.InitialSource);
        _trigger = new(binding, Movement.Blocks, _tiles);
    }

    public BlockShutterRule Rule { get; }
    public PushBlockGround Movement { get; }
    public byte EnemyGate => _trigger.EnemyCount;
    public byte SourceMetatile => _tiles.MetatileOr(Rule.Push.Source, Rule.InitialSource);
    public byte DestinationMetatile => _tiles.MetatileOr(Rule.Destination, Rule.InitialDestination);
    public byte DoorMetatile => _tiles.MetatileOr(Rule.DoorTile, Rule.ClosedDoor);
    public bool DoorShowsOpen => _shutter.ShowingOpen;
    public bool DoorPassable => _shutter.Passable;
    public ReadOnlySpan<byte> Collisions => _tiles.Collisions;

    public void Tick(DPad input)
    {
        Movement.Tick(input);
        _trigger.Tick(realEnemyCount: 0);
        _shutter.Tick();
        if (EnemyGate == 0)
            _shutter.StartOpen(delay: 11);
    }
}

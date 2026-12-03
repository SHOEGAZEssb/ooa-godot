namespace Oracle.Core;

/// <summary>The first past Maku Road room composes a floor block with an enemy-gated north door.</summary>
public sealed class MakuShutterRoom
{
    public const byte Room = 0x0c;
    public const int Source = 0x47;
    public const int Destination = 0x37;
    public const int Door = 0x07;
    private readonly RoomTileState _tiles;
    private readonly PushBlockTrigger _trigger = new();
    private readonly DungeonShutter _shutter;

    public MakuShutterRoom(GroundWalking walking, RoomCollision room, RoomTerrain? terrain,
        WalkingPosition entry, int facing)
    {
        _tiles = new RoomTileState(room);
        _shutter = new DungeonShutter(_tiles, Door, 0xa0);
        Movement = new PushBlockGround(walking, _tiles, Room, entry, facing,
            new BlockPushRule(Source, ScreenEdge.Up, Floor: 0xa0, Settled: 0x1d), terrain);
    }

    public PushBlockGround Movement { get; }
    public byte EnemyGate => _trigger.EnemyCount;
    public byte SourceMetatile => _tiles.MetatileOr(Source, _trigger.SourceTile(0x18));
    public byte DestinationMetatile => _tiles.MetatileOr(Destination, 0xa0);
    public byte DoorMetatile => _tiles.MetatileOr(Door, 0x78);
    public bool DoorShowsOpen => _shutter.ShowingOpen;
    public bool DoorPassable => _shutter.Passable;
    public ReadOnlySpan<byte> Collisions => _tiles.Collisions;

    public void Tick(DPad input)
    {
        Movement.Tick(input);
        _trigger.Observe(Movement.HasMoved);
        _shutter.Tick(EnemyGate == 0);
    }
}

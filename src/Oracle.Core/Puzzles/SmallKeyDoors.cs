namespace Oracle.Core;

/// <summary>Original tile behavior and the common door controller's replacement tile.</summary>
public readonly record struct DungeonDoorTile(byte Closed, ScreenEdge Edge, byte Open, bool OpensOnEntry = false);

public readonly record struct SmallKeyDoorPlacement(byte Tile, DungeonDoorTile Kind)
{
    internal WalkingPosition Center => new((ushort)(((Tile & 15) * 16 + 8) << 8), (ushort)(((Tile >> 4) * 16 + 8) << 8));
}

/// <summary>Imported native door records for one admitted dungeon room.</summary>
public sealed record DungeonDoorSetup(IReadOnlyList<SmallKeyDoorPlacement> KeyDoors,
    IReadOnlyList<EntryShutterPlacement> EntryShutters, IReadOnlyList<ShutterPlacement>? EnemyGates = null,
    bool EnemyCountIsPartial = false, IReadOnlyList<TriggerShutterPlacement>? TriggerGates = null);

/// <summary>Persistent directional flags for ordinary key doors, kept on both sides of the dungeon floor edge.</summary>
public sealed class DungeonUnlocks(Func<byte, ScreenEdge, byte?> neighbor)
{
    private readonly Dictionary<byte, byte> _rooms = [];

    public DungeonUnlocks(DungeonFloor floor) : this(floor.Neighbor) { }

    public byte Edges(byte room) => _rooms.GetValueOrDefault(room);
    public bool IsOpen(byte room, ScreenEdge edge) => (Edges(room) & (1 << (int)edge)) != 0;

    public void Unlock(byte room, ScreenEdge edge)
    {
        _rooms[room] = (byte)(Edges(room) | (1 << (int)edge));
        if (neighbor(room, edge) is { } next)
            _rooms[next] = (byte)(Edges(next) | (1 << ((int)edge ^ 2)));
    }
}

/// <summary>Shared native push gate and door controller for small-key doors in one room visit.</summary>
public sealed class SmallKeyDoors
{
    private sealed class Door(RoomTileState tiles, SmallKeyDoorPlacement placement)
    {
        public SmallKeyDoorPlacement Placement { get; } = placement;
        public DungeonShutter Movement { get; } = new(tiles, placement.Tile, placement.Kind.Closed, placement.Kind.Open);
    }

    private readonly RoomTileState _tiles;
    private readonly Door[] _doors;
    private readonly byte _room, _dungeon;
    private readonly DungeonUnlocks _unlocks;
    private readonly DungeonKeys _keys;
    private Door? _pushed, _keyEffect;
    private int _keyAge;
    private const byte InitialPressure = 20;
    public byte Pressure { get; private set; } = InitialPressure;

    public SmallKeyDoors(RoomTileState tiles, byte room, byte dungeon, IEnumerable<SmallKeyDoorPlacement> placements,
        DungeonUnlocks unlocks, DungeonKeys keys)
    {
        (_tiles, _room, _dungeon, _unlocks, _keys) = (tiles, room, dungeon, unlocks, keys);
        _doors = placements.Select(placement => new Door(tiles, placement)).ToArray();
        foreach (var door in _doors)
            if (unlocks.IsOpen(room, door.Placement.Kind.Edge))
                tiles.Replace(door.Placement.Tile, door.Placement.Kind.Open, 0);
    }

    public IEnumerable<(byte Tile, byte Metatile)> OpenTiles
        => _doors.Where(door => door.Movement.ShowingOpen).Select(door => (door.Placement.Tile, door.Placement.Kind.Open));

    public (WalkingPosition Position, int Height)? KeySprite
        => _keyEffect is { } door && _keyAge < 28 ? (door.Placement.Center, _keyAge < 8 ? -4 : -8) : null;

    public byte MetatileAt(byte tile)
    {
        var door = _doors.Single(door => door.Placement.Tile == tile);
        return _tiles.MetatileOr(tile, door.Placement.Kind.Closed);
    }

    public byte CollisionAt(byte tile) => _tiles.Collisions[tile];

    /// <summary>After movement: advance existing door controllers and test the previous push latch.</summary>
    public void Tick(WalkingPosition before, WalkingPosition after, byte angle, byte facing, byte walls, bool reservedFree)
    {
        var effect = _keyEffect;
        if (effect is not null && ++_keyAge == 28)
            _keyEffect = null;
        var controllerBusy = _doors.Any(door => door.Movement.IsMoving);
        Door? started = null;
        var current = FindPush(before, after, angle, facing, walls);
        if (current is not null && current == _pushed && (CenterBand(before.X) || CenterBand(before.Y)))
        {
            Pressure = (byte)(Pressure - 2);
            if (Pressure == 0)
            {
                if (_keys.TrySpend(_dungeon) && reservedFree && !controllerBusy)
                {
                    _unlocks.Unlock(_room, current.Placement.Kind.Edge);
                    current.Movement.StartOpen(delay: 1);
                    started = current;
                    _keyEffect = current;
                    _keyAge = 0;
                }
                Pressure = InitialPressure;
            }
        }
        else
            Pressure = InitialPressure;
        _pushed = current;
        foreach (var door in _doors)
            if (door != started)
                door.Movement.Tick();
    }

    private Door? FindPush(WalkingPosition before, WalkingPosition after, byte angle, byte facing, byte walls)
    {
        if (before != after || angle == 0xff || (angle & 7) != 0 || facing != angle >> 3)
            return null;
        var mask = (byte)(facing switch { 0 => 0xc0, 1 => 0x03, 2 => 0x30, _ => 0x0c });
        if ((walls & mask) != mask)
            return null;
        var tile = AdjacentTile.InFront(before, facing);
        return _doors.FirstOrDefault(door => door.Placement.Tile == tile &&
            (byte)door.Placement.Kind.Edge == facing && !door.Movement.ShowingOpen);
    }

    private static bool CenterBand(ushort coordinate) => ((coordinate >> 8) & 15) is >= 3 and <= 13;
}

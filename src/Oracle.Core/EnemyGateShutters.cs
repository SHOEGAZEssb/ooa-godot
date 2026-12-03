namespace Oracle.Core;

/// <summary>Compose positioned dungeon shutters with the native proximity wait and enemy count.</summary>
public sealed class EnemyGateShutters
{
    private sealed class Gate(ShutterPlacement placement, RoomTileState tiles)
    {
        public ShutterPlacement Placement { get; } = placement;
        public DungeonShutter Door { get; } = new(tiles, placement.Tile, placement.Closed, placement.Open);
        public bool ClearedProximity { get; set; }
        public bool Initialized { get; set; }
    }

    private readonly RoomTileState _tiles;
    private readonly Gate[] _gates;

    public EnemyGateShutters(RoomCollision source, IEnumerable<ShutterPlacement> placements,
        ScreenEdge? incoming = null, WalkingPosition? landing = null)
        : this(new RoomTileState(source), placements, incoming, landing) { }

    internal EnemyGateShutters(RoomTileState tiles, IEnumerable<ShutterPlacement> placements,
        ScreenEdge? incoming, WalkingPosition? landing)
    {
        _tiles = tiles;
        _gates = placements.Select(placement => new Gate(placement, _tiles)).ToArray();
        if (incoming is not { } direction || landing is not { } point)
            return;
        var edge = (ScreenEdge)((int)direction ^ 2);
        foreach (var gate in _gates)
        {
            var rule = gate.Placement;
            var admitted = rule.Edge == edge && TileAt(point) == rule.Tile;
            if (admitted != gate.Door.Passable)
                _tiles.Replace(rule.Tile, admitted ? rule.Open : rule.Closed, admitted ? (byte)0 : (byte)15);
        }
    }

    internal RoomTileState Tiles => _tiles;
    private static int TileAt(WalkingPosition point) => ((point.Y >> 8) & 0xf0) | (point.X >> 12);

    public ReadOnlySpan<byte> Collisions => _tiles.Collisions;
    public IReadOnlyDictionary<int, byte> ChangedTiles => _tiles.ChangedTiles;
    public bool AllPassable => _gates.All(gate => gate.Door.Passable);

    public byte MetatileAt(int tile)
    {
        var gate = _gates.Single(gate => gate.Placement.Tile == tile);
        return _tiles.MetatileOr(tile, gate.Door.Passable ? gate.Placement.Open : gate.Placement.Closed);
    }

    /// <summary>Advance after Link's movement but before defeat parts decrement the enemy count.</summary>
    public WalkingPosition? Tick(WalkingPosition link, WalkingPosition? respawn, int enemies)
    {
        foreach (var gate in _gates)
        {
            var door = gate.Door;
            var placement = gate.Placement;
            door.Tick();
            // Initialization consumes its own update before the position check.
            if (!gate.Initialized)
            {
                gate.Initialized = true;
                continue;
            }

            if (!gate.ClearedProximity)
            {
                if (placement.Touches(link))
                    continue;
                gate.ClearedProximity = true;
                if (respawn is { } point && TileAt(point) == placement.Tile)
                    respawn = placement.InteriorCheckpoint;
                if (enemies != 0)
                    door.StartClose();
                else
                    door.StartOpen(delay: 3);
                continue;
            }

            if (enemies == 0)
                door.StartOpen(delay: 11);
        }

        return respawn;
    }
}

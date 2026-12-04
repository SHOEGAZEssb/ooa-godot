namespace Oracle.Core;

public readonly record struct TriggerShutterPlacement(ShutterPlacement Door, byte TriggerBit);

/// <summary>Ordinary shutter controller whose desired state comes from the room trigger bits.</summary>
public sealed class TriggerShutters
{
    private sealed class Gate(TriggerShutterPlacement placement, RoomTileState tiles)
    {
        public TriggerShutterPlacement Placement { get; } = placement;
        public DungeonShutter Movement { get; } = new(tiles, placement.Door.Tile, placement.Door.Closed, placement.Door.Open);
        public bool Ready { get; set; }
        public bool Cleared { get; set; }
    }

    private readonly Gate[] _gates;
    private readonly RoomTileState _tiles;
    private bool _initialized;

    public TriggerShutters(RoomTileState tiles, IEnumerable<TriggerShutterPlacement> placements)
    {
        _tiles = tiles;
        _gates = placements.Select(placement => new Gate(placement, tiles)).ToArray();
    }

    public bool AllPassable => _gates.Length != 0 && _gates.All(gate => gate.Movement.Passable);

    public IEnumerable<(byte Tile, byte Metatile)> ChangedTiles
        => _gates.Where(gate => _tiles.ChangedTiles.ContainsKey(gate.Placement.Door.Tile))
            .Select(gate => (gate.Placement.Door.Tile, MetatileAt(gate.Placement.Door.Tile)));

    public byte MetatileAt(byte tile)
    {
        var gate = _gates.Single(gate => gate.Placement.Door.Tile == tile);
        return _tiles.MetatileOr(tile, gate.Movement.Passable ? gate.Placement.Door.Open : gate.Placement.Door.Closed);
    }

    public WalkingPosition? Tick(WalkingPosition link, WalkingPosition? respawn, byte triggers)
    {
        if (!_initialized)
        {
            _initialized = true;
            return respawn;
        }

        foreach (var gate in _gates)
        {
            var rule = gate.Placement.Door;
            gate.Movement.Tick();
            if (!gate.Ready)
            {
                if (!gate.Cleared)
                {
                    gate.Cleared = !ContactGeometry.Overlaps(rule.Center, link, rule.RadiusY + 6, rule.RadiusX + 6);
                    continue;
                }
                gate.Ready = true;
                if (respawn is { } point && RoomTerrain.TileAt(point) == rule.Tile)
                    respawn = rule.InteriorCheckpoint;
            }
            if ((triggers & (1 << gate.Placement.TriggerBit)) != 0)
                gate.Movement.StartOpen(delay: 3);
            else
                gate.Movement.StartClose();
        }
        return respawn;
    }
}

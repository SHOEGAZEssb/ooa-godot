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
        public bool EnteredOpen { get; set; } = (tiles.Collisions[placement.Door.Tile] & 15) == 0;
        public int FirstTriggerPoll { get; set; }
    }

    private readonly Gate[] _gates;
    private readonly RoomTileState _tiles;
    private int _updates;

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
        var update = _updates++;
        if (update == 0)
            return respawn;

        foreach (var gate in _gates)
        {
            var rule = gate.Placement.Door;
            var wasMoving = gate.Movement.IsMoving;
            gate.Movement.Tick();
            if (wasMoving)
                continue;
            if (!gate.Ready)
            {
                if (!gate.Cleared)
                {
                    gate.Cleared = !ContactGeometry.Overlaps(rule.Center, link, rule.RadiusY + 6, rule.RadiusX + 6);
                    continue;
                }
                gate.Ready = true;
                // The native prelude and return from the clearance routine run before the first active poll.
                if (!gate.EnteredOpen)
                    gate.FirstTriggerPoll = Math.Max(rule.Edge == ScreenEdge.Left ? 4 : 5, update + 2);
                if (respawn is { } point && RoomTerrain.TileAt(point) == rule.Tile)
                    respawn = rule.InteriorCheckpoint;
            }
            if (update < gate.FirstTriggerPoll)
                continue;
            if ((triggers & (1 << gate.Placement.TriggerBit)) != 0)
                gate.Movement.StartOpen(delay: 3);
            else if (gate.Movement.Passable)
            {
                gate.Movement.StartClose(delay: gate.EnteredOpen ? 3 : 2);
                gate.EnteredOpen = false;
            }
        }
        return respawn;
    }
}

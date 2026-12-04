namespace Oracle.Core;

/// <summary>Room-local crystals and linked tiles, backed by the dungeon's shared switch bits.</summary>
internal sealed class CrystalSwitchVisit
{
    private readonly record struct Crystal(byte Cell, byte Mask, WalkingPosition Center);
    private readonly record struct LinkedTile(byte Cell, byte Mask, byte Pattern);
    private readonly Crystal[] _crystals;
    private readonly LinkedTile[] _linked;
    private readonly RoomTileState _tiles;
    private readonly RoomFloorMap _floor;
    private readonly CrystalSwitchRules _rules;
    private byte _publishedBits;
    private Crystal? _pending;

    internal CrystalSwitchVisit(RoomTileState tiles, RoomFloorMap floor, CrystalSwitchRules rules,
        IEnumerable<RoomObjectRecord> objects, byte bits)
    {
        (_tiles, _floor, _rules, _publishedBits) = (tiles, floor, rules, bits);
        var records = objects.ToArray();
        _crystals = records.Where(row => row is { Kind: RoomObjectKind.TilePart, Id: 5, Subtype: not 0 } &&
                OnMap(row.Parameter) && _floor.Layout.TileAt(row.Parameter & 15, row.Parameter >> 4) is var tile &&
                (tile == rules.Off || tile == rules.On))
            .Select(row => new Crystal(row.Parameter, row.Subtype, new((ushort)(row.X << 8), (ushort)(row.Y << 8))))
            .ToArray();
        _linked = records.Where(row => row is { Kind: RoomObjectKind.PositionedInteraction, Id: 0x78, Subtype: not 0 } &&
                OnMap(row.Y) && row.X < rules.PatternCount)
            .Select(row => new LinkedTile(row.Y, row.Subtype, row.X))
            .ToArray();
        foreach (var crystal in _crystals)
            if ((bits & crystal.Mask) != 0)
                Replace(crystal.Cell, rules.On);
        foreach (var linked in _linked)
            if ((bits & linked.Mask) != 0)
                Replace(linked.Cell, rules.Metatile(linked.Pattern, active: true));
    }

    /// <summary>Original interaction pass updates the tiles one tick after the crystal part flips.</summary>
    internal void UpdateLinkedTiles(byte bits)
    {
        if (bits == _publishedBits)
            return;
        _publishedBits = bits;
        foreach (var linked in _linked)
            Replace(linked.Cell, _rules.Metatile(linked.Pattern, (bits & linked.Mask) != 0));
    }

    internal byte ApplyQueuedHit(byte bits)
    {
        if (_pending is not { } crystal)
            return bits;
        _pending = null;
        bits ^= crystal.Mask;
        Replace(crystal.Cell, (bits & crystal.Mask) != 0 ? _rules.On : _rules.Off);
        return bits;
    }

    internal void Observe(BoomerangFlight? item)
    {
        if (item is not { State: 1 })
            return;
        foreach (var crystal in _crystals)
        {
            if (!ContactGeometry.Overlaps(crystal.Center, item.Position, _rules.RadiusY, _rules.RadiusX))
                continue;
            _pending = crystal;
            item.NotifyContact();
            break;
        }
    }

    private bool OnMap(byte tile) => (tile & 15) < _floor.Layout.Width && (tile >> 4) < _floor.Layout.Height;

    private void Replace(byte tile, byte metatile)
        => _tiles.Replace(tile, metatile, _floor.Metatiles.CollisionFor(metatile));
}

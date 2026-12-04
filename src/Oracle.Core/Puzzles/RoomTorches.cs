namespace Oracle.Core;

/// <summary>Ordinary persistent-for-this-visit torches, with their original lightable part placements.</summary>
public sealed class RoomTorches
{
    private const byte Unlit = 0x08;
    private const byte Lit = 0x09;
    private readonly RoomTileState _tiles;
    private readonly Func<byte, byte> _collisionFor;
    private readonly byte[] _targets;
    private readonly HashSet<byte> _lit = [];

    internal event Action? Ignited;

    public int LitCount => _lit.Count;

    private RoomTorches(RoomTileState tiles, Func<byte, byte> collisionFor, byte[] targets)
        => (_tiles, _collisionFor, _targets) = (tiles, collisionFor, targets);

    public static RoomTorches? Admit(RoomLayout layout, RoomTileState tiles, MetatileProperties properties,
        IEnumerable<RoomObjectRecord> objects)
    {
        var records = objects.ToArray();
        // Native dark-room handler $08 enumerates unlit torches. Direct lightable parts use the same actor.
        var targets = records.Where(row => row is { Kind: RoomObjectKind.TilePart, Id: 6, Subtype: 0 })
            .Select(row => row.Parameter).ToHashSet();
        // The common $c7 emitter uses Y for the child ID and X for its type and subtype.
        if (records.Any(row => row is { Kind: RoomObjectKind.TilePart, Id: 8, Subtype: 0 } or
            { Kind: RoomObjectKind.PositionedInteraction, Id: 0xc7, Subtype: Unlit, Y: 6, X: 0x10 }))
            for (var y = 0; y < layout.Height; y++)
            for (var x = 0; x < layout.Width; x++)
                if (layout.TileAt(x, y) == Unlit)
                    targets.Add((byte)(y * 16 + x));

        var active = targets.Where(tile => (tile & 15) < layout.Width && (tile >> 4) < layout.Height &&
            tiles.MetatileOr(tile, layout.TileAt(tile & 15, tile >> 4)) == Unlit).Order().ToArray();
        return active.Length == 0 ? null : new(tiles, properties.CollisionFor, active);
    }

    internal byte? FindContact(WalkingPosition ember, short height, EmberSeedRules rules)
    {
        if (!ContactGeometry.OverlapsHeight(0, height >> 8))
            return null;
        foreach (var target in _targets)
            if (!_lit.Contains(target) && ContactGeometry.Overlaps(RoomTileState.CellCenter(target), ember, rules.ContactY, rules.ContactX))
                return target;
        return null;
    }

    internal bool Ignite(byte target)
    {
        if (Array.IndexOf(_targets, target) < 0 || !_lit.Add(target))
            return false;
        _tiles.Replace(target, Lit, _collisionFor(Lit));
        Ignited?.Invoke();
        return true;
    }
}

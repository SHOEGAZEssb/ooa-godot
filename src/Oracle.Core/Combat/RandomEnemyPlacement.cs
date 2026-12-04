namespace Oracle.Core;

/// <summary>Native random room admissions after an edge scroll, in source object order.</summary>
public sealed class RandomEnemyPlacement(OracleRandom random)
{
    private readonly byte[] _tiles = random.ShuffleTiles();
    private readonly HashSet<byte> _occupied = [];
    private byte _cursor;

    public WalkingPosition[] PlaceGroup(RandomEnemyRule rule, ScreenEdge direction, bool large, Func<byte, bool>? tileAllowed = null)
        => PlaceGroupWithSlots(rule, direction, large, tileAllowed).Select(spawn => spawn.Position).ToArray();

    /// <summary>Skip defeated ordinals before attempting placement, just as the object loader does.</summary>
    public (WalkingPosition Position, byte Slot)[] PlaceGroupWithSlots(RandomEnemyRule rule, ScreenEdge direction,
        bool large, Func<byte, bool>? tileAllowed = null, byte defeated = 0, int precedingRemembered = 0)
    {
        if (!rule.CanSpawnOnSolids && tileAllowed is null)
            throw new ArgumentNullException(nameof(tileAllowed), "Solid-aware placement needs the room's surface filter.");
        var positions = new List<(WalkingPosition, byte)>(rule.Count);
        for (var index = 0; index < rule.Count; index++)
        {
            var ordinal = precedingRemembered + index + 1;
            var slot = rule.RemembersDefeat && ordinal <= 7 ? (byte)ordinal : (byte)0;
            if (slot != 0 && (defeated & (1 << slot)) != 0)
                continue;
            if (PlaceOnScroll(direction, large, rule.CanSpawnOnSolids ? null : tileAllowed) is { } position)
                positions.Add((position, slot));
        }
        return positions.ToArray();
    }

    /// <summary>Reserve a tile already occupied by an earlier positioned object.</summary>
    internal void RememberPosition(byte packedTile) => _occupied.Add(packedTile);

    public WalkingPosition? PlaceOnScroll(ScreenEdge fromTravel, bool large, Func<byte, bool>? tileAllowed = null)
    {
        var bounds = (large, fromTravel) switch
        {
            (false, ScreenEdge.Up) => (0, 5, 0, 10),
            (false, ScreenEdge.Right) => (0, 8, 3, 10),
            (false, ScreenEdge.Down) => (3, 8, 0, 10),
            (false, ScreenEdge.Left) => (0, 8, 0, 7),
            (true, ScreenEdge.Up) => (1, 8, 1, 14),
            (true, ScreenEdge.Right) => (1, 10, 3, 14),
            (true, ScreenEdge.Down) => (3, 10, 1, 14),
            (true, ScreenEdge.Left) => (1, 10, 1, 11),
            _ => throw new ArgumentOutOfRangeException(nameof(fromTravel)),
        };
        var remainingAttempts = 63;
        for (var scanned = 0; scanned < 256; scanned++)
        {
            var tile = _tiles[unchecked(++_cursor)];
            var (x, y) = (tile & 15, tile >> 4);
            var (minX, maxX, minY, maxY) = large ? (1, 14, 1, 10) : (0, 10, 0, 8);
            if (x < minX || x >= maxX || y < minY || y >= maxY || _occupied.Contains(tile))
                continue;
            if (remainingAttempts-- == 0)
                return null;
            var (yMinimum, yMaximum, xMinimum, xMaximum) = bounds;
            if (x < xMinimum || x >= xMaximum || y < yMinimum || y >= yMaximum ||
                (tileAllowed is not null && !tileAllowed(tile)))
                continue;
            _occupied.Add(tile);
            return new WalkingPosition((ushort)((x * 16 + 8) << 8), (ushort)((y * 16 + 8) << 8));
        }
        return null;
    }
}

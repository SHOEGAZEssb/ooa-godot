namespace Oracle.Core;

/// <summary>Native random room admissions after an edge scroll, in source object order.</summary>
public sealed class RandomEnemyPlacement(OracleRandom random)
{
    private readonly byte[] _tiles = random.ShuffleTiles();
    private readonly HashSet<byte> _occupied = [];
    private byte _cursor;

    public WalkingPosition[] PlaceGroup(RandomEnemyRule rule, ScreenEdge direction, bool large, Func<byte, bool>? tileAllowed = null)
    {
        if (!rule.CanSpawnOnSolids && tileAllowed is null)
            throw new ArgumentNullException(nameof(tileAllowed), "Solid-aware placement needs the room's surface filter.");
        var positions = new List<WalkingPosition>(rule.Count);
        for (var index = 0; index < rule.Count; index++)
            if (PlaceOnScroll(direction, large, rule.CanSpawnOnSolids ? null : tileAllowed) is { } position)
                positions.Add(position);
        return positions.ToArray();
    }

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

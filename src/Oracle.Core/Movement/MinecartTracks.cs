namespace Oracle.Core;

/// <summary>Interprets the original rail table against live room tiles.</summary>
internal sealed class MinecartTracks(MinecartRules rules, RoomLayout layout, RoomTileState tiles)
{
    internal bool IsPlatform(WalkingPosition position) => Tile(RoomTerrain.TileAt(position)) == rules.Platform;

    internal int InitialDirection(WalkingPosition position)
    {
        var tile = RoomTerrain.TileAt(position);
        ReadOnlySpan<int> offsets = [-16, 1, 16, -1];
        for (var side = 0; side < offsets.Length; side++)
            if (Tile(tile + offsets[side]) == rules.Platform)
                return side ^ 2;
        return -1;
    }

    internal (int Direction, bool Dismount, int? Door) Route(WalkingPosition position, int direction)
    {
        var (x, y) = (position.X >> 8, position.Y >> 8);
        if ((x & 15) != 8 || (y & 15) != 8)
            return (direction, false, null);
        var tile = RoomTerrain.TileAt(position);
        var current = Tile(tile);
        var transitions = rules.Track(direction);
        for (var offset = 0; offset < 15; offset += 5)
        {
            if (current != transitions[offset])
                continue;
            var nextCell = tile + (sbyte)transitions[offset + 1];
            if ((uint)nextCell >= tiles.Collisions.Length || tiles.Collisions[nextCell] == 0xff)
                return (direction, false, null);
            var nextTile = Tile(nextCell);
            if (nextTile == rules.Platform)
                return (direction, true, null);
            if (transitions.Slice(offset + 2, 3).Contains(nextTile))
                return (Turn(current, direction), false, null);
            if (rules.IsDoor(nextTile))
                return (direction, false, nextCell);
            break;
        }
        // A missing connection reverses the cart. Door animation belongs to room interactions.
        return (direction ^ 2, false, null);
    }

    private int Turn(byte tile, int direction) => (tile - (rules.Platform - 6)) switch
    {
        0 or 1 => direction ^ 1,
        2 or 3 => direction ^ 3,
        4 => (direction & 2) | 1,
        5 => direction & 2,
        _ => direction ^ 2,
    };

    private byte Tile(int index)
    {
        if (index < 0 || (index & 15) >= layout.Width || (index >> 4) >= layout.Height)
            return 0xff;
        return tiles.MetatileOr(index, layout.TileAt(index & 15, index >> 4));
    }
}

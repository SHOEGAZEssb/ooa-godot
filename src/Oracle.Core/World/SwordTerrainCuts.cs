namespace Oracle.Core;

/// <summary>Ordinary L1 swords use a single cardinal terrain probe at the strike animation edge.</summary>
public sealed class SwordTerrainCuts(BreakableTiles rules, RoomLayout layout, MetatileProperties properties, byte collisionProfile)
{
    internal const int StrikePhase = 2;

    /// <summary>Apply an ordinary explicit replacement and request the native terrain roll if needed.</summary>
    public bool TryCut(RoomTileState tiles, WalkingPosition position, int facing,
        Action<byte, WalkingPosition>? rollDrop = null, Action<int>? mature = null)
    {
        var x = (int)(position.X >> 8);
        var y = (int)(position.Y >> 8);
        switch (facing)
        {
            case 0: y -= 14; break;
            case 1: x += 13; break;
            case 2: y += 13; break;
            case 3: x -= 14; break;
            default: return false;
        }

        x >>= 4;
        y >>= 4;
        if ((uint)x >= layout.Width || (uint)y >= layout.Height)
            return false;
        var cell = (y << 4) | x;
        var initial = tiles.MetatileOr(cell, layout.TileAt(x, y));
        if (rules.Find(collisionProfile, initial, source: 1) is not { Effect: 0, Replacement: not 0 } cut ||
            (cut.DropTable != 0 && rollDrop is null) || cut.Replacement == initial ||
            properties.TerrainFor(initial) != 0 || properties.TerrainFor(cut.Replacement) != 0)
            return false;

        tiles.Replace(cell, cut.Replacement, properties.CollisionFor(cut.Replacement));
        var center = RoomTileState.CellCenter(cell);
        if (cut.DropTable != 0)
            rollDrop!(cut.DropTable, center);
        tiles.EmitGrassDebris(center);
        if (cut.GashaMaturity != 0)
            mature?.Invoke(cut.GashaMaturity);
        return true;
    }
}

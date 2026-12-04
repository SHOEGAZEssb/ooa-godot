namespace Oracle.Core;

/// <summary>A native sword probe, published even when the terrain doesn't change.</summary>
public readonly record struct SwordTerrainHit(byte Tile, byte Metatile, bool Changed, bool DuringSpin);

/// <summary>Route ordinary swings and spin edges through the same imported terrain rules.</summary>
public sealed class SwordTerrainCuts(BreakableTiles rules, RoomLayout layout, MetatileProperties properties, byte collisionProfile)
{
    internal const int StrikePhase = 2;
    internal const int Center = 8;
    private static readonly (int X, int Y)[] Offsets =
        [(0, -14), (13, -14), (13, 0), (13, 13), (0, 13), (-14, 13), (-14, 0), (-14, -14), (0, 0)];

    /// <summary>Apply a cardinal strike and request the native terrain roll if needed.</summary>
    public bool TryCut(RoomTileState tiles, WalkingPosition position, int facing,
        Action<byte, WalkingPosition>? rollDrop = null, Action<int>? mature = null)
        => (uint)facing < 4 && Probe(tiles, position, facing * 2, false, rollDrop, mature) is { Changed: true };

    internal SwordTerrainHit? Probe(RoomTileState tiles, WalkingPosition position, int direction, bool duringSpin,
        Action<byte, WalkingPosition>? rollDrop = null, Action<int>? mature = null, bool replace = true)
    {
        if ((uint)direction >= Offsets.Length)
            throw new ArgumentOutOfRangeException(nameof(direction));
        var (dx, dy) = Offsets[direction];
        var x = ((position.X >> 8) + dx) >> 4;
        var y = ((position.Y >> 8) + dy) >> 4;
        if ((uint)x >= layout.Width || (uint)y >= layout.Height)
            return null;

        var cell = (byte)((y << 4) | x);
        var original = tiles.MetatileOr(cell, layout.TileAt(x, y));
        var hit = new SwordTerrainHit(cell, original, false, duringSpin);
        if (!replace || rules.Find(collisionProfile, original, source: 1) is not { Effect: 0, Replacement: not 0 } cut ||
            (cut.DropTable != 0 && rollDrop is null) || cut.Replacement == original ||
            properties.TerrainFor(original) != 0 || properties.TerrainFor(cut.Replacement) != 0)
            return hit;

        tiles.Replace(cell, cut.Replacement, properties.CollisionFor(cut.Replacement));
        var center = RoomTileState.CellCenter(cell);
        if (cut.DropTable != 0)
            rollDrop!(cut.DropTable, center);
        tiles.EmitGrassDebris(center);
        if (cut.GashaMaturity != 0)
            mature?.Invoke(cut.GashaMaturity);
        return hit with { Changed = true };
    }
}

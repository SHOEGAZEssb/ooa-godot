namespace Oracle.Core;

/// <summary>Shared native item passability and per-projectile cliff elevation.</summary>
internal sealed class ProjectileTerrain
{
    private int _lastSolid = -1;
    private int _elevation;

    internal static byte TileAt(WalkingPosition at, RoomTileState tiles, RoomLayout layout)
    {
        var index = RoomTerrain.TileAt(at);
        var (x, y) = (index & 15, index >> 4);
        return (uint)x < layout.Width && (uint)y < layout.Height
            ? tiles.MetatileOr(index, layout.TileAt(x, y)) : (byte)0;
    }

    internal static bool IsSolid(WalkingPosition at, RoomTileState tiles, ActorMotion motion)
        => motion.BlocksProjectile(at, ActorMotion.TileCollision(at, tiles.Collisions));

    internal bool CanPass(sbyte shift) => shift != sbyte.MinValue && _elevation + shift >= 0;

    internal bool PassSolid(WalkingPosition at, byte metatile, sbyte shift)
    {
        var identity = (RoomTerrain.TileAt(at) << 8) | metatile;
        if (_lastSolid == identity)
            return true;
        if (shift == sbyte.MinValue)
        {
            _lastSolid = -1;
            return false;
        }
        _elevation += shift;
        var canPass = _elevation >= 0;
        _lastSolid = canPass ? identity : -1;
        return canPass;
    }
}

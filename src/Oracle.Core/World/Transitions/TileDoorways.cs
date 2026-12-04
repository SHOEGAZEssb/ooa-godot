namespace Oracle.Core;

/// <summary>The room's actual metatiles and its native warp lookup profile.</summary>
public readonly record struct RoomWarpTiles(RoomLayout Layout, byte CollisionIndex);

internal readonly record struct TileWarpPlan(LayoutAddress Address, byte SourceTile, WarpDestination Target);

/// <summary>Resolve a supported top-down tile warp from bulk ROM tables.</summary>
internal static class TileDoorways
{
    internal static TileWarpPlan? Find(LayoutAddress room, RoomWarpTiles ground, RoomTileState tiles, WalkingPosition position,
        WarpSurfaces surfaces, WarpCatalog destinations, ref byte? suppressedTile)
    {
        if (room.Group >= 6)
            return null;

        var tile = (byte)RoomTerrain.TileAt(position, yOffset: 4);
        var surface = SurfaceAt(ground, tiles, surfaces, tile);
        if (suppressedTile is { } blocked)
        {
            // The original also suppresses the other half of a door when
            // it is the warp tile immediately left of the entered tile.
            if (tile == blocked || tile == unchecked((byte)(blocked - 1)) && surface != WarpSurface.None)
                return null;
            suppressedTile = null;
        }

        if (surface != WarpSurface.Ordinary)
            return null;

        var collision = tiles.Collisions[tile];
        var multiTile = SurfaceAt(ground, tiles, surfaces, unchecked((byte)(tile - 1))) != WarpSurface.None ||
            SurfaceAt(ground, tiles, surfaces, unchecked((byte)(tile + 1))) != WarpSurface.None;
        if (multiTile)
        {
            var partial = destinations.Game == Game.Seasons ? collision == 0x0c : collision != 0;
            var y = (position.Y >> 8) + (partial ? 2 : 4);
            if ((y & 15) is < 4 or > 13)
                return null;
        }
        else if (!TileWarpPlacement.Accepts(position, tile, collision != 0, suppressed: false))
            return null;

        // A default source, relocated Seasons group two, or side-view
        // destination needs its own native context and is not an ordinary warp.
        if (destinations.FindTile(room.Group, room.Index, tile) is not { UsedDefault: false } source ||
            source.Request.Group == 2 && destinations.Game == Game.Seasons || source.Request.Group >= 6 ||
            destinations.Resolve(source.Request) is not { } target)
            return null;

        var bottomWalkIn = source.Request.Transition == 4 &&
            target is { Tile: 0xff, Kind: 3 } && (target.Transition & 0x40) == 0;
        // The native loader adds bit $80 after reading the destination row.
        var directAges = destinations.Game == Game.Ages && source.Request.Transition is 2 or 4 &&
            target is { Tile: not 0xff, Transition: 1 };
        return bottomWalkIn || directAges ? new(new(source.Request.Group, target.Room), tile, target) : null;
    }

    internal static WarpSurface SurfaceAt(RoomWarpTiles ground, RoomTileState tiles, WarpSurfaces surfaces, byte cell)
    {
        var x = cell & 15;
        var y = cell >> 4;
        if (x >= ground.Layout.Width || y >= ground.Layout.Height)
            return WarpSurface.None;
        return surfaces.Find(ground.CollisionIndex, tiles.MetatileOr(cell, ground.Layout.TileAt(x, y)));
    }
}

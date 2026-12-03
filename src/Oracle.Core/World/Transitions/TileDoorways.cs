namespace Oracle.Core;

/// <summary>The room's actual metatiles and its native warp lookup profile.</summary>
public readonly record struct RoomWarpTiles(RoomLayout Layout, byte CollisionIndex);

internal readonly record struct TileDoorwayPlan(LayoutAddress Address, DoorwayPlacement Placement);

/// <summary>Propose a supported instant tile door and bottom walk-in from bulk ROM tables.</summary>
internal static class TileDoorways
{
    internal static TileDoorwayPlan? Find(LayoutAddress room, RoomWarpTiles ground, RoomTileState tiles, WalkingPosition position,
        WarpSurfaces surfaces, WarpCatalog destinations, ref byte? suppressedTile)
    {
        if (room.Group >= 6)
            return null;

        var tile = (byte)RoomTerrain.TileAt(position, yOffset: 4);
        var surface = SurfaceAt(tile);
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
        var multiTile = SurfaceAt(unchecked((byte)(tile - 1))) != WarpSurface.None ||
            SurfaceAt(unchecked((byte)(tile + 1))) != WarpSurface.None;
        if (multiTile)
        {
            var partial = destinations.Game == Game.Seasons ? collision == 0x0c : collision != 0;
            var y = (position.Y >> 8) + (partial ? 2 : 4);
            if ((y & 15) is < 4 or > 13)
                return null;
        }
        else if (!TileWarpPlacement.Accepts(position, tile, collision != 0, suppressed: false))
            return null;

        // Native default/fall-through warps may depend on story handlers.
        // Leave those, special chimneys, fades and other destination kinds
        // unsupported rather than admitting them as ordinary doors.
        if (destinations.FindTile(room.Group, room.Index, tile) is not { UsedDefault: false, Request.Transition: 4 } source ||
            source.Request.Group == 2 && destinations.Game == Game.Seasons ||
            destinations.Resolve(source.Request) is not { Tile: 0xff, Kind: 3 } target ||
            (target.Transition & 0x40) != 0 || source.Request.Group >= 6)
            return null;

        var large = source.Request.Group >= 4;
        return new(new(source.Request.Group, target.Room),
            new(tile, large ? (byte)0x78 : (byte)0x50, large ? (byte)0xb0 : (byte)0x80, Angle: 0));

        WarpSurface SurfaceAt(byte cell)
        {
            var x = cell & 15;
            var y = cell >> 4;
            if (x >= ground.Layout.Width || y >= ground.Layout.Height)
                return WarpSurface.None;
            return surfaces.Find(ground.CollisionIndex, tiles.MetatileOr(cell, ground.Layout.TileAt(x, y)));
        }
    }
}

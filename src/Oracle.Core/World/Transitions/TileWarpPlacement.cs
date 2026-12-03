namespace Oracle.Core;

/// <summary>A native top-down position warp between two logical room addresses.</summary>
public readonly record struct TileWarpPlacement(byte SourceGroup, byte SourceRoom, byte SourceTile,
    byte DestinationGroup, byte DestinationRoom, byte DestinationTile, byte ArrivalFacing)
{
    internal WalkingPosition LandAt(WalkingPosition from)
    {
        // Position warps write only the pixel bytes of Link's coordinates.
        var x = ((DestinationTile & 15) * 16 + 8) << 8;
        var y = ((DestinationTile >> 4) * 16 + 8) << 8;
        return new((ushort)(x | (from.X & 255)), (ushort)(y | (from.Y & 255)));
    }

    internal static bool Accepts(WalkingPosition position, byte tile, bool partiallySolid, bool suppressed)
    {
        if (suppressed || RoomTerrain.TileAt(position, yOffset: 4) != tile)
            return false;
        var y = (position.Y >> 8) + (partiallySolid ? 2 : 4);
        return (y & 15) is >= 4 and <= 13 &&
            (partiallySolid || ((position.X >> 8) & 15) is >= 4 and <= 13);
    }
}

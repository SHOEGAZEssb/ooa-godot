namespace Oracle.Core;

/// <summary>A native top-down position warp between two logical room addresses.</summary>
public readonly record struct TileWarpPlacement(byte SourceGroup, byte SourceRoom, byte SourceTile,
    byte DestinationGroup, byte DestinationRoom, byte DestinationTile, byte ArrivalFacing)
{
    internal WalkingPosition LandAt(WalkingPosition from)
        => new DirectRoomLanding(DestinationTile, ArrivalFacing).LandAt(from);

    internal static bool Accepts(WalkingPosition position, byte tile, bool partiallySolid, bool suppressed)
    {
        if (suppressed || RoomTerrain.TileAt(position, yOffset: 4) != tile)
            return false;
        var y = (position.Y >> 8) + (partiallySolid ? 2 : 4);
        return (y & 15) is >= 4 and <= 13 &&
            (partiallySolid || ((position.X >> 8) & 15) is >= 4 and <= 13);
    }
}

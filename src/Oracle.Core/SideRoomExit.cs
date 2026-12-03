namespace Oracle.Core;

/// <summary>Shared upward edge warp out of a side-view chamber.</summary>
public sealed class SideRoomExit
{
    private WalkingPosition _start;
    public int Updates { get; private set; }
    public bool Active => Updates != 0;
    public WalkingPosition Position => VerticalWarpWalk.SourcePosition(_start, Updates - 1, angle: 0);

    public void Observe(SideViewWalking movement, Game game, byte room, bool large)
    {
        if (Active)
            return;
        var edge = RoomBoundary.Check(game, room, large, outdoors: false,
            movement.Position, movement.Angle, delay: 0, disabled: movement.Airborne);
        movement.Position = edge.Position;
        if (edge.Request == ScreenEdge.Up)
        {
            Updates = 1;
            _start = edge.Position;
        }
    }

    /// <summary>Return true on the destination update after the 17 source updates.</summary>
    public bool Advance()
    {
        if (!Active || ++Updates <= VerticalWarpWalk.SourceUpdates + 1)
            return false;
        Updates = 0;
        return true;
    }
}

public static class StairAperture
{
    internal static bool IsOver(WalkingPosition position, byte tile) => RoomTerrain.TileAt(position, yOffset: 4) == tile;

    internal static bool Accepts(WalkingPosition position, byte tile)
    {
        var y = (position.Y >> 8) + 4;
        var x = position.X >> 8;
        return IsOver(position, tile) &&
            (y & 15) is >= 4 and <= 13 && (x & 15) is >= 4 and <= 13;
    }
}

/// <summary>A side-view room and its registered top-down stair source, without a second player session.</summary>
public sealed record SideRoomPassage(byte SourceRoom, byte DestinationRoom, RoomRewardSession Reward);

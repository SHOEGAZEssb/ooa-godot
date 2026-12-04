namespace Oracle.Core;

/// <summary>Shared upward edge warp out of a side-view chamber.</summary>
public sealed class SideRoomExit
{
    private WalkingPosition _start;
    private DirectRoomLanding _landing;
    public int Updates { get; private set; }
    public bool Active => Updates != 0;
    public WalkingPosition Position => VerticalWarpWalk.SourcePosition(_start, Updates - 1, angle: 0);

    public void Observe(SideViewWalking movement, SideViewStairLink passage, bool recoiling = false)
    {
        if (Active)
            return;
        var edge = RoomBoundary.Check(passage.Game, passage.Destination.Index, large: true, outdoors: false,
            movement.Position, movement.Angle, delay: 0, disabled: movement.Airborne || recoiling, knockback: recoiling);
        movement.Position = edge.Position;
        if (edge.Request == ScreenEdge.Up && passage.ReturnAt((byte)(edge.Position.X >> 8)) is { } landing)
        {
            Updates = 1;
            _start = edge.Position;
            _landing = landing;
        }
    }

    /// <summary>Return the resolved landing on the destination update after the 17 source updates.</summary>
    public DirectRoomLanding? Advance()
    {
        if (!Active || ++Updates <= VerticalWarpWalk.SourceUpdates + 1)
            return null;
        Updates = 0;
        return _landing;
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
public sealed record SideRoomPassage(SideViewStairLink Link, LogicalRoomGround Ground, SideViewRewardAdmission Reward);

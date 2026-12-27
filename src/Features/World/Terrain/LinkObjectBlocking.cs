
namespace Oracles;

// bank0.s:preventObjectHFromPassingObjectD, for an interaction and Link.
internal static class LinkObjectBlocking
{
    internal static bool PreventPassing(Player player, Vector2 obstacle, float collisionRadiusY, float collisionRadiusX)
    {
        if (player.PassesNpcs) return false;
        return PreventPhysicalOverlap(player, obstacle, collisionRadiusY, collisionRadiusX);
    }

    // Raw preventObjectHFromPassingObjectD callers (such as a moving enemy)
    // do not pass through the NPC-specific wLinkCanPassNpcs guard.
    internal static bool PreventPhysicalOverlap(Player player, Vector2 obstacle, float collisionRadiusY, float collisionRadiusX)
    {
        // The native collision routine uses logical high bytes even when
        // Godot projects Link to a different position during scrolling.
        Vector2 link = OracleObjectMath.ToPixelPosition(player.PrecisePosition);
        obstacle = OracleObjectMath.ToPixelPosition(obstacle);
        float radiusY = collisionRadiusY + 6;
        float radiusX = collisionRadiusX + 6;
        float differenceY = Mathf.Abs(link.Y - obstacle.Y);
        float differenceX = Mathf.Abs(link.X - obstacle.X);
        // the unsigned comparison includes -radius and excludes +radius.
        if (!OracleObjectMath.ObjectAxisOverlaps((int)(link.Y - obstacle.Y), (int)collisionRadiusY, 6) ||
            !OracleObjectMath.ObjectAxisOverlaps((int)(link.X - obstacle.X), (int)collisionRadiusX, 6))
            return false;
        // CP's equal-overlap path resolves horizontally. Only the coordinate
        // high byte is written; a fractional approach retains its low byte.
        bool horizontal = radiusY - differenceY >= radiusX - differenceX;
        float coordinate = horizontal ? link.X : link.Y;
        float origin = horizontal ? obstacle.X : obstacle.Y;
        int side = coordinate > origin ? 1 : -1;
        player.SetScriptedCoordinateHigh(horizontal, unchecked((byte)(Mathf.FloorToInt(origin) +
            side * Mathf.RoundToInt(horizontal ? radiusX : radiusY))));
        return true;
    }
}

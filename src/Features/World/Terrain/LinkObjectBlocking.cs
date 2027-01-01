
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
        var correction = ResolveOverlap(player.PrecisePosition, 6, 6, obstacle, (int)collisionRadiusY, (int)collisionRadiusX);
        if (correction is not { } hit) return false;
        player.SetScriptedCoordinateHigh(hit.Horizontal, hit.Coordinate);
        return true;
    }

    internal static (bool Horizontal, byte Coordinate)? ResolveOverlap(Vector2 position, int movingRadiusY, int movingRadiusX,
        Vector2 obstacle, int collisionRadiusY, int collisionRadiusX)
    {
        Vector2 moving = OracleObjectMath.ToPixelPosition(position);
        obstacle = OracleObjectMath.ToPixelPosition(obstacle);
        float radiusY = collisionRadiusY + movingRadiusY;
        float radiusX = collisionRadiusX + movingRadiusX;
        float differenceY = Mathf.Abs(moving.Y - obstacle.Y);
        float differenceX = Mathf.Abs(moving.X - obstacle.X);
        // the unsigned comparison includes -radius and excludes +radius.
        if (!OracleObjectMath.ObjectAxisOverlaps((int)(moving.Y - obstacle.Y), collisionRadiusY, movingRadiusY) ||
            !OracleObjectMath.ObjectAxisOverlaps((int)(moving.X - obstacle.X), collisionRadiusX, movingRadiusX))
            return null;
        // CP's equal-overlap path resolves horizontally. Only the coordinate
        // high byte is written; a fractional approach retains its low byte.
        bool horizontal = radiusY - differenceY >= radiusX - differenceX;
        float coordinate = horizontal ? moving.X : moving.Y;
        float origin = horizontal ? obstacle.X : obstacle.Y;
        int side = coordinate > origin ? 1 : -1;
        return (horizontal, unchecked((byte)(Mathf.FloorToInt(origin) +
            side * Mathf.RoundToInt(horizontal ? radiusX : radiusY))));
    }
}

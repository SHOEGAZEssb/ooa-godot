namespace Oracle.Core;

/// <summary>Native half-open hitboxes and shared angle quantization for damage reactions.</summary>
internal static class ContactGeometry
{
    internal static bool Overlaps(WalkingPosition source, WalkingPosition target, int radiusY, int radiusX)
        => unchecked((byte)((target.Y >> 8) - (source.Y >> 8) + radiusY)) < radiusY * 2 &&
           unchecked((byte)((target.X >> 8) - (source.X >> 8) + radiusX)) < radiusX * 2;

    internal static bool OverlapsHeight(int actorHeight, int otherHeight)
        => unchecked((byte)(actorHeight - otherHeight + 7)) < 14;

    /// <summary>Separate a ground actor along the lesser overlap; native ties separate horizontally.</summary>
    internal static WalkingPosition Separate(WalkingPosition solid, WalkingPosition mover, int radiusY, int radiusX)
    {
        if (!Overlaps(solid, mover, radiusY, radiusX))
            return mover;
        var (x, y) = (solid.X >> 8, solid.Y >> 8);
        var (dx, dy) = ((mover.X >> 8) - x, (mover.Y >> 8) - y);
        var overlapX = radiusX - Math.Abs(dx);
        var overlapY = radiusY - Math.Abs(dy);
        // Only the integer component is corrected.
        return overlapY < overlapX
            ? mover with { Y = (ushort)(((y + (dy > 0 ? radiusY : -radiusY)) << 8) | (mover.Y & 255)) }
            : mover with { X = (ushort)(((x + (dx > 0 ? radiusX : -radiusX)) << 8) | (mover.X & 255)) };
    }

    internal static byte AngleToward(WalkingPosition position, WalkingPosition target, ReadOnlySpan<byte> table)
    {
        var y = (target.Y >> 8) - (position.Y >> 8);
        var x = (target.X >> 8) - (position.X >> 8);
        var ay = Math.Abs(y);
        var ax = Math.Abs(x);
        var octant = (y > 0 ? 4 : 0) | (x > 0 ? 2 : 0) | (ax < ay ? 1 : 0);
        var minor = Math.Min(ax, ay);
        var increment = Math.Max(ax, ay) / 8 * 2;
        var index = 0;
        while (index < 4 && increment * (index + 1) < minor)
            index++;
        return table[octant * 8 + index];
    }
}

/// <summary>Original body hitbox, damage and Link reaction values.</summary>
public readonly record struct BodyContact(byte RadiusY, byte RadiusX, byte Damage, byte Protection, byte Knockback)
{
    internal LinkHit? Hit(WalkingPosition body, WalkingPosition link, ReadOnlySpan<byte> angles)
    {
        const int linkRadius = 6;
        return ContactGeometry.Overlaps(body, link, RadiusY + linkRadius, RadiusX + linkRadius)
            ? new LinkHit(Damage, ContactGeometry.AngleToward(body, link, angles), Protection, Knockback, EnemyContact.Body)
            : null;
    }
}

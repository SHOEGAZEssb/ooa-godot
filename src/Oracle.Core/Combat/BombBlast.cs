namespace Oracle.Core;

/// <summary>The native expanding item hitbox of an inventory bomb.</summary>
internal readonly record struct BombBlast(WalkingPosition Center, short Elevation, byte Radius)
{
    internal const byte Damage = 0xfc;

    internal bool Overlaps(WalkingPosition position, short elevation, int radiusY, int radiusX)
        => Radius != 0 && unchecked((byte)((elevation >> 8) - (Elevation >> 8) + Radius)) < Radius * 2 &&
            ContactGeometry.Overlaps(position, Center, Radius + radiusY, Radius + radiusX);
}

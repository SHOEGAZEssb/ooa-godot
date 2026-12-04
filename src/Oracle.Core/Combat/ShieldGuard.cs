namespace Oracle.Core;

/// <summary>The native shield's collision area, offset from Link rather than his body.</summary>
public readonly record struct ShieldGuard(WalkingPosition Center, byte RadiusY, byte RadiusX)
{
    internal static ShieldGuard? FromInput(ItemInventory inventory, ItemButtons held, WalkingPosition link,
        int facing, bool usable)
    {
        if (!usable || inventory.Level(InventoryItem.Shield) != 1 || !inventory.IsHeld(InventoryItem.Shield, held))
            return null;

        var (y, x, ry, rx) = facing switch
        {
            0 => (-7, 1, 1, 6),
            1 => (0, 6, 7, 1),
            2 => (6, -1, 1, 6),
            3 => (0, -7, 7, 1),
            _ => throw new ArgumentOutOfRangeException(nameof(facing)),
        };
        return new(new(unchecked((ushort)(link.X + x * 256)), unchecked((ushort)(link.Y + y * 256))),
            (byte)ry, (byte)rx);
    }

    internal bool Blocks(WalkingPosition projectile, int radiusY, int radiusX)
        => ContactGeometry.Overlaps(projectile, Center, RadiusY + radiusY, RadiusX + radiusX);
}

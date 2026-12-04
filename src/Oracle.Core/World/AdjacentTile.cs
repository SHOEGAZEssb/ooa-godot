namespace Oracle.Core;

/// <summary>Original room-tile probe used by Link's adjacent interactions.</summary>
public static class AdjacentTile
{
    internal static bool FacesWall(byte facing, byte walls)
    {
        ReadOnlySpan<byte> masks = [0xc0, 0x03, 0x30, 0x0c];
        return facing < masks.Length && (walls & masks[facing]) == masks[facing];
    }

    internal static byte InFront(WalkingPosition position, byte facing)
    {
        var (dx, dy) = facing switch
        {
            0 => (0, -4), 1 => (7, 0), 2 => (0, 8), 3 => (-8, 0),
            _ => throw new ArgumentOutOfRangeException(nameof(facing))
        };
        return (byte)((((position.Y >> 8) + dy) & 0xf0) | ((((position.X >> 8) + dx) >> 4) & 15));
    }
}

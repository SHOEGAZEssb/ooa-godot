
namespace Oracles;

internal static class CompanionMovement
{
    // objectCheckLinkWithinDistance checks a strict $09 Manhattan radius.
    // Preserve unwrapped world high coordinates at the companion boundary.
    internal static bool LinkWithinMountDistance(Vector2 companionPosition, Vector2 linkPosition) =>
        Math.Abs(Mathf.FloorToInt(linkPosition.X) - Mathf.FloorToInt(companionPosition.X)) +
        Math.Abs(Mathf.FloorToInt(linkPosition.Y) - Mathf.FloorToInt(companionPosition.Y)) < 9;

    internal static int FacingWallMask(int angle, int walls)
    {
        if (angle == 0xff) return 0;
        int mask = 0;
        if (angle is not (ObjectAngle.Right or ObjectAngle.Left)) mask |= ((angle >> 3) & 3) == 0 ? 0xc0 : 0x30;
        if ((angle & 15) != 0) mask |= (angle & 0x10) == 0 ? 3 : 0x0c;
        return walls & mask;
    }

    internal static int AngleForInput(Vector2 input)
    {
        int x = Math.Sign(input.X);
        int y = Math.Sign(input.Y);
        return (x, y) switch
        {
            (0, -1) => 0x00,
            (1, -1) => 0x04,
            (1, 0) => 0x08,
            (1, 1) => 0x0c,
            (0, 1) => 0x10,
            (-1, 1) => 0x14,
            (-1, 0) => 0x18,
            (-1, -1) => 0x1c,
            _ => 0xff
        };
    }

    internal static int DirectionForAngle(int angle, int currentDirection)
    {
        if (angle == 0xff)
            return currentDirection;
        int firstDirection = (angle >> 3) & 0x03;
        if ((angle & 0x04) == 0)
            return firstDirection;
        int secondDirection = (firstDirection + 1) & 0x03;
        return currentDirection == firstDirection ||
            currentDirection == secondDirection
                ? currentDirection
                : firstDirection;
    }
}

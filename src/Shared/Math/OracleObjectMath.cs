
namespace Oracles;

/// <summary>Renders wrapping 8.8 coordinates by taking the high byte without rounding.</summary>
internal static class OracleObjectMath
{
    // ecom_setZAboveScreen writes zh only and discards the camera offset on byte overflow.
    internal static int ZAboveScreen(Vector2 position, int cameraY, int clearance, int zFixed = 0)
    {
        int offset = (-(OracleObjectPosition.HighByte(position.Y) + clearance)) & 0xff;
        int height = (cameraY & 0xff) + offset;
        if (height > 0xff) height = offset;
        if (height < 0x80) height = 0x80;
        return ((height - 0x100) << 8) | (zFixed & 0xff);
    }

    // bank0.objectNudgeAngleTowards chooses +1 on an exact half-turn.
    internal static int NudgeAngleTowards(int current, int target)
    {
        int delta = (current - target) & 0x1f;
        return (delta == 0 ? current : current + (delta < 0x10 ? -1 : 1)) & 0x1f;
    }

    public static Vector2 ToPixelPosition(Vector2 position) => new(
        Mathf.Floor(position.X),
        Mathf.Floor(position.Y));

    // Keep host coordinates unwrapped, and preserve the original addition/subtraction order.
    internal static Vector2 CopyPositionHighRetainingFraction(Vector2 source, Vector2 recipient) =>
        source.Floor() + recipient - recipient.Floor();

    // The Octogon object family explicitly copies wrapped source high bytes
    // while retaining the recipient's existing fractional coordinates.
    internal static Vector2 CopyWrappedPositionHighRetainingFraction(Vector2 source, Vector2 recipient) =>
        CopyPositionHighRetainingFraction(new(OracleObjectPosition.HighByte(source.X),
            OracleObjectPosition.HighByte(source.Y)), recipient);

    // companionScript_restrict* writes one high coordinate, keeping its fractional byte.
    internal static void SetCoordinateHighRetainingFraction(ref Vector2 position, bool horizontal, int coordinate)
    {
        if (horizontal) position.X = coordinate + position.X - Mathf.Floor(position.X);
        else position.Y = coordinate + position.Y - Mathf.Floor(position.Y);
    }

    // bank0.objectCopyPositionWithOffset writes independent wrapping high
    // bytes. A newly cleared destination retains zero coordinate fractions.
    internal static Vector2 CopyPositionWithOffset(Vector2 position, Vector2I offset) => new(
        (OracleObjectPosition.HighByte(position.X) + offset.X) & 0xff,
        (OracleObjectPosition.HighByte(position.Y) + offset.Y) & 0xff);

    // bank0.add16BitRefs treats adjacent Y/X bytes as one little-endian word.
    // Carry from the Y addition therefore increments X, unlike independent axes.
    internal static Vector2 AddPackedPosition(Vector2 position, byte yOffset, byte xOffset)
    {
        int packed = (OracleObjectPosition.HighByte(position.X) << 8) | OracleObjectPosition.HighByte(position.Y);
        int delta = (xOffset << 8) | yOffset;
        ushort sum = unchecked((ushort)(packed + delta));
        return new(sum >> 8, sum & 0xff);
    }

    // checkObjectsCollidedFromVariables wraps radii, coordinate differences and doubled widths as bytes.
    // The overlap interval is [-radius, radius).
    internal static bool ObjectAxisOverlaps(int coordinateDifference, int firstRadius, int secondRadius)
    {
        int radius = (firstRadius + secondRadius) & 0xff;
        return ((coordinateDifference + radius) & 0xff) < ((radius * 2) & 0xff);
    }

    // objectHCheckContainsPoint compares the absolute difference of unsigned
    // high bytes, and rejects equality at either collision radius boundary.
    internal static bool ObjectContainsPoint(Vector2 center, Vector2 point, int radiusX, int radiusY)
    {
        int x = Math.Abs((Mathf.FloorToInt(center.X) & 0xff) - (Mathf.FloorToInt(point.X) & 0xff));
        int y = Math.Abs((Mathf.FloorToInt(center.Y) & 0xff) - (Mathf.FloorToInt(point.Y) & 0xff));
        return x < radiusX && y < radiusY;
    }

    // objectCheckCenteredWithLink uses unsigned byte subtraction and accepts
    // either axis, including both endpoints of the specified centering range.
    internal static bool ObjectCenteredOnEitherAxis(Vector2 center, Vector2 point, int margin)
    {
        return ((Mathf.FloorToInt(point.X) - Mathf.FloorToInt(center.X) + margin) & 0xff) < 2 * margin + 1 ||
            ((Mathf.FloorToInt(point.Y) - Mathf.FloorToInt(center.Y) + margin) & 0xff) < 2 * margin + 1;
    }

    // objectCheckLinkWithinDistance uses strict Manhattan distance and
    // chooses the horizontal direction for equal unsigned high-byte distances.
    internal static bool TryObjectDirectionWithinDistance(Vector2 center, Vector2 point, int limit, out int direction)
    {
        int x = (Mathf.FloorToInt(point.X) & 0xff) - (Mathf.FloorToInt(center.X) & 0xff);
        int y = (Mathf.FloorToInt(point.Y) & 0xff) - (Mathf.FloorToInt(center.Y) & 0xff);
        direction = Math.Abs(x) >= Math.Abs(y)
            ? (x < 0 ? ObjectDirection.Left : ObjectDirection.Right)
            : (y < 0 ? ObjectDirection.Up : ObjectDirection.Down);
        return Math.Abs(x) + Math.Abs(y) < limit;
    }

    /// <summary>
    /// Integrates 8.8 Z with airborne gravity. Landing clamps Z to zero and preserves impact speed for
    /// bounces.
    /// </summary>
    public static bool UpdateSpeedZ(ref int zFixed, ref int speedZ, int gravity)
    {
        // bank0.add16BitRefs wraps the position word before the caller tests
        // bit 7 of its high byte; speedZ's gravity addition also wraps at 16 bits.
        zFixed = unchecked((short)(zFixed + speedZ));
        if (zFixed < 0)
        {
            speedZ = unchecked((short)(speedZ + gravity));
            return false;
        }

        zFixed = 0;
        return true;
    }

    // bank0.objectNegateAndHalveSpeedZ: signed word negation followed by
    // arithmetic shift; a small bounce returns carry without replacing speedZ.
    public static bool NegateAndHalveSpeedZ(ref int speedZ)
    {
        int bounce = unchecked((short)-speedZ) >> 1;
        if ((ushort)bounce > 0xff80) return true;
        speedZ = bounce;
        return bounce == 0;
    }

    /// <summary>Discards the low three angle bits to select a cardinal direction.</summary>
    public static Vector2 CardinalVector(int angle) => (angle & ObjectAngle.CardinalMask) switch
    {
        0x00 => Vector2.Up,
        0x08 => Vector2.Right,
        0x10 => Vector2.Down,
        _ => Vector2.Left
    };

    /// <summary>Encodes an exactly cardinal vector as the native Object.direction.</summary>
    public static int StrictCardinalDirectionIndex(Vector2I direction) =>
        direction == Vector2I.Up ? 0
        : direction == Vector2I.Right ? 1
        : direction == Vector2I.Down ? 2
        : direction == Vector2I.Left ? 3
        : throw new ArgumentOutOfRangeException(nameof(direction));

    /// <summary>Decodes a native Object.direction index without accepting non-cardinal values.</summary>
    internal static Vector2I StrictDirectionVector(int direction) => direction switch
    {
        ObjectDirection.Up => Vector2I.Up,
        ObjectDirection.Right => Vector2I.Right,
        ObjectDirection.Down => Vector2I.Down,
        ObjectDirection.Left => Vector2I.Left,
        _ => throw new ArgumentOutOfRangeException(nameof(direction))
    };

    /// <summary>Encodes an exactly cardinal vector as the native Object.angle.</summary>
    public static int StrictCardinalAngle(Vector2I direction) =>
        StrictCardinalDirectionIndex(direction) * ObjectAngle.Right;

    /// <summary>Decodes an imported angle that must already be exactly cardinal.</summary>
    public static Vector2 StrictCardinalVector(int angle) => angle switch
    {
        ObjectAngle.Up => Vector2.Up,
        ObjectAngle.Right => Vector2.Right,
        ObjectAngle.Down => Vector2.Down,
        ObjectAngle.Left => Vector2.Left,
        _ => throw new InvalidOperationException(
            $"Unsupported cardinal object angle ${angle:x2}.")
    };

    public static bool IsInsideOriginalScreenBoundary(Vector2 position) =>
        // bank0.objectCheckWithinScreenBoundary subtracts camera bytes,
        // adds$07 modulo256 and compares unsigned high coordinates.
        ((Mathf.FloorToInt(position.Y)+7)&255)<0x8f &&
        ((Mathf.FloorToInt(position.X)+7)&255)<0xaf;

    /// <summary>Checks the native 16-bit OAM draw bounds during a room scroll.</summary>
    internal static bool IsInsideScrollDrawBoundary(Vector2 gameplayScreenPosition)
    {
        // bank0._getObjectPositionOnScreen_duringScreenTransition adds the
        // HUD's $10 to yh, then admits Y=-$20..$af and X=-$18..$b7.
        int y = Mathf.FloorToInt(gameplayScreenPosition.Y) + 0x10;
        int x = Mathf.FloorToInt(gameplayScreenPosition.X);
        return y >= -0x20 && y < 0xb0 && x >= -0x18 && x < 0xb8;
    }

    /// <summary>
    /// OAM wraps $f8-$ff to -8 through -1 at the screen edge. Negative host coordinates pass through.
    /// </summary>
    public static Vector2 NormalizeSourceScreenPosition(Vector2 position) => new(
        NormalizeSourceScreenCoordinate(position.X),
        NormalizeSourceScreenCoordinate(position.Y));

    public static Vector2 SourceOamWrapOffset(Vector2 screenPosition) =>
        NormalizeSourceScreenPosition(screenPosition) - screenPosition;

    private static float NormalizeSourceScreenCoordinate(float coordinate) =>
        coordinate is >= 0xf8 and < 0x100
            ? coordinate - 0x100
            : coordinate;
}

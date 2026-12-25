
namespace Oracles;

// executed bank0 movement helpers. Pure geometry keeps using
// OracleObjectMovement; room-owned updates supply their authoritative WRAM.
internal static class NativeObjectMovement
{
    internal static Vector2 ApplySpeed(OracleRuntimeState? memory, ref Vector2 precisePosition, int speed, int angle)
    {
        var position = ApplySpeed(memory, OracleObjectPosition.FromPixels(precisePosition), speed, angle);
        precisePosition = position.PrecisePosition;
        return position.PixelPosition;
    }

    internal static OracleObjectPosition ApplySpeed(OracleRuntimeState? memory, OracleObjectPosition position, int speed, int angle)
    {
        var velocity = Velocity(memory, speed, angle);
        return position.Add(velocity.YFixed, velocity.XFixed);
    }

    internal static OracleObjectVelocity Velocity(OracleRuntimeState? memory, int speed, int angle)
    {
        OracleObjectVelocity velocity = speed == 0 || (angle & 0x80) != 0
            ? new(speed, 0, angle, 0, 0)
            : angle >= 32 || speed % 5 != 0
                ? OracleObjectMovement.Shared.RawVelocity(speed, angle)
                : OracleObjectMovement.Shared.Velocity(speed, angle);
        Write(memory, velocity.YFixed, velocity.XFixed);
        return velocity;
    }

    // agesInteractionsBank08.interactionOscillateXRandomly consumes one
    // RNG sample and writes only xh, relative to the actor's saved anchor.
    internal static OracleObjectPosition OscillateXRandomly(
        OracleRandom random, OracleObjectPosition position, int anchorX)
    {
        int x = unchecked((byte)(anchorX + (random.Next().Value & 1) - 1));
        return new(position.YFixed, (ushort)((x << 8) | (position.XFixed & 0xff)));
    }

    internal static Vector2I CircleArcOffset(OracleRuntimeState? memory, int distance, int angle)
    {
        var velocity = ScaledVelocity(memory, 0x28, angle, distance);
        return new(unchecked((sbyte)(velocity.XFixed >> 8)), unchecked((sbyte)(velocity.YFixed >> 8)));
    }

    internal static OracleObjectVelocity ScaledVelocity(OracleRuntimeState? memory, int speed, int angle, int scale)
    {
        if (scale is < 0 or > 255) throw new ArgumentOutOfRangeException(nameof(scale));
        var velocity = Velocity(memory, speed, angle);
        // getScaledPositionOffsetForVelocity multiplies each word modulo
        // $10000; objectSetPositionInCircleArc adds only the high bytes.
        short y = unchecked((short)(velocity.YFixed * scale));
        short x = unchecked((short)(velocity.XFixed * scale));
        Write(memory, y, x);
        return velocity with { YFixed = y, XFixed = x };
    }

    private static void Write(OracleRuntimeState? memory, int y, int x)
    {
        if (memory is null) return; // standalone object fixtures have no room WRAM.
        memory.SetField("wTmpcec0", unchecked((byte)y));
        memory.SetField("wTmpcec0", unchecked((byte)(y >> 8)), 1);
        memory.SetField("wTmpcec0", unchecked((byte)x), 2);
        memory.SetField("wTmpcec0", unchecked((byte)(x >> 8)), 3);
    }
}

namespace Oracle.Core;

/// <summary>Native direction values for an ordinary screen-edge request.</summary>
public enum ScreenEdge : byte
{
    Up, Right, Down, Left,
}

/// <summary>Result of the edge check before the scroll owner takes over.</summary>
public readonly record struct BoundaryFrame(WalkingPosition Position, byte Delay, ScreenEdge? Request);

/// <summary>Post-movement room-edge checks for grounded Link on dry land.</summary>
public static class RoomBoundary
{
    private const byte LowEdge = 5;

    /// <summary>
    /// Clamps integer coordinates while retaining fractions. Samples Y before X, so a
    /// valid X request replaces an earlier Y request at a corner.
    /// </summary>
    public static BoundaryFrame Check(Game game, byte room, bool large, bool outdoors,
        WalkingPosition position, byte angle, byte delay, bool linkEnabled = true,
        bool disabled = false, bool knockback = false)
    {
        if (game is not (Game.Ages or Game.Seasons))
            throw new ArgumentOutOfRangeException(nameof(game));
        var directions = TravelDirections(angle);
        var x = position.X;
        var y = position.Y;
        ScreenEdge? request = null;

        var bottom = large ? (byte)169 : (byte)121;
        var right = large ? (byte)234 : (byte)154;
        if ((y >> 8) <= LowEdge)
            Clamp(ref y, LowEdge + 1, ScreenEdge.Up, DPad.Up);
        else if ((y >> 8) > bottom)
            Clamp(ref y, bottom, ScreenEdge.Down, DPad.Down);

        if ((x >> 8) <= LowEdge)
            Clamp(ref x, LowEdge + 1, ScreenEdge.Left, DPad.Left);
        else if ((x >> 8) > right)
            Clamp(ref x, right, ScreenEdge.Right, DPad.Right);

        return new BoundaryFrame(new WalkingPosition(x, y), delay, request);

        void Clamp(ref ushort value, byte pixel, ScreenEdge edge, DPad direction)
        {
            value = (ushort)((pixel << 8) | (value & 255));
            if (!linkEnabled || disabled)
                return;
            if (delay != 0)
            {
                delay--;
                return;
            }
            if (knockback || (directions & direction) == 0)
                return;

            // Ages outdoors guards the 14×14 overworld; Seasons takes the request.
            if (game == Game.Ages && outdoors && edge switch
                {
                    ScreenEdge.Left => (room & 15) == 0,
                    ScreenEdge.Right => (room & 15) == 13,
                    ScreenEdge.Down => room >= 13 * 16,
                    _ => false,
                })
                return;

            request = edge;
        }
    }

    private static DPad TravelDirections(byte angle)
    {
        if ((angle & 0x80) != 0)
            return DPad.None;
        if (angle >= 32)
            throw new ArgumentOutOfRangeException(nameof(angle));

        ReadOnlySpan<DPad> directions =
        [
            DPad.Up, DPad.Up | DPad.Right, DPad.Right, DPad.Down | DPad.Right,
            DPad.Down, DPad.Down | DPad.Left, DPad.Left, DPad.Up | DPad.Left,
        ];
        return directions[angle >> 2];
    }
}

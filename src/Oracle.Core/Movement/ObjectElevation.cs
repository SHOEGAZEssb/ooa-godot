namespace Oracle.Core;

/// <summary>One native 8.8 vertical step. Elevation clamps to zero before gravity can affect a landed object.</summary>
internal static class ObjectElevation
{
    internal static (short Position, short Speed) Advance(short position, short speed, byte gravity)
    {
        var next = unchecked((short)(position + speed));
        return next < 0 ? (next, unchecked((short)(speed + gravity))) : ((short)0, speed);
    }
}

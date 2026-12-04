namespace Oracle.Core;

/// <summary>Native top-down velocity steering shared by swimming and jumping.</summary>
internal static class NativeSteering
{
    internal static (int Turn, int SpeedDelta) Adjust(ref byte angle, byte input)
    {
        if (input == 0xff)
            return (0, -1);

        var delta = (input - angle + 4) & 31;
        if (delta < 9)
        {
            if (delta < 3)
                return (-1, 1);
            if (delta >= 6)
                return (1, 1);
            angle = input;
            return (0, 1);
        }

        var reverse = delta - 16;
        if (reverse is >= 0 and < 9)
        {
            if (reverse < 3)
                return (1, -1);
            if (reverse >= 6)
                return (-1, -1);
            angle = (byte)(input ^ 16);
            return (0, -1);
        }
        return (reverse < 0 ? 1 : -1, 0);
    }
}

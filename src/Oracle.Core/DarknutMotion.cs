using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Original side-view enemy probes, angle selection and velocity for the Darknut.</summary>
internal sealed class DarknutMotion(byte[] tables)
{
    internal const int ByteCount = 64 + 16 + 64 + 32 + 2 * 32 * 4;
    private const int CollisionTable = 64;
    private const int TargetAngles = CollisionTable + 16;
    private const int AnimationAngles = TargetAngles + 64;
    private const int Velocities = AnimationAngles + 32;

    internal int Animation(int angle) => tables[AnimationAngles + angle];

    internal int AngleToward(WalkingPosition position, WalkingPosition target)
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
        return tables[TargetAngles + octant * 8 + index];
    }

    internal int Walls(WalkingPosition position, int angle, ReadOnlySpan<byte> collision)
    {
        var x = position.X >> 8;
        var y = position.Y >> 8;
        var offset = (angle & 7) == 0 ? angle * 2 : (angle * 2 & 0xf0) + 8;
        var mask = 0;
        for (var probe = 0; probe < 4; probe++)
        {
            y = (y + unchecked((sbyte)tables[offset + 2 * probe])) & 255;
            x = (x + unchecked((sbyte)tables[offset + 2 * probe + 1])) & 255;
            mask = (mask << 1) | (Blocked(x, y, collision) ? 1 : 0);
        }

        return mask;
    }

    private bool Blocked(int x, int y, ReadOnlySpan<byte> collision)
    {
        var tile = (y & 0xf0) | (x >> 4);
        if (tile >= collision.Length)
            return true;
        var value = collision[tile];
        if (value < 16)
        {
            var quadrant = ((y & 8) == 0 ? 2 : 0) + ((x & 8) == 0 ? 1 : 0);
            return ((value >> quadrant) & 1) != 0;
        }

        var index = value & 15;
        var stripe = ((index < 8 ? x : y) >> 1) & 7;
        return ((tables[CollisionTable + index] >> stripe) & 1) != 0;
    }

    internal (WalkingPosition Position, bool Moved) Move(WalkingPosition position, int angle, bool chasing,
        ReadOnlySpan<byte> collision)
    {
        var walls = Walls(position, angle, collision);
        var offset = Velocities + (chasing ? 128 : 0) + angle * 4;
        var dy = BinaryPrimitives.ReadInt16LittleEndian(tables.AsSpan(offset, 2));
        var dx = BinaryPrimitives.ReadInt16LittleEndian(tables.AsSpan(offset + 2, 2));
        var (x, y) = position;
        var moved = false;
        switch (walls & 12)
        {
            case 0:
                y = Apply(y, dy, ref moved);
                break;
            case 8 when angle <= 16:
                x = Apply(x, 0x60, ref moved);
                break;
            case 4 when (angle ^ 16) <= 16:
                x = Apply(x, -0x60, ref moved);
                break;
        }

        switch (walls & 3)
        {
            case 0:
                x = Apply(x, dx, ref moved);
                break;
            case 1 when ((angle - 16 + 8) & 31) <= 16:
                y = Apply(y, -0x60, ref moved);
                break;
            case 2 when ((angle + 8) & 31) <= 16:
                y = Apply(y, 0x60, ref moved);
                break;
        }

        return (new WalkingPosition(x, y), moved);
    }

    private static ushort Apply(ushort position, int delta, ref bool moved)
    {
        var target = unchecked((ushort)(position + delta));
        moved |= (position >> 8) != (target >> 8) || (delta & 255) >= 0x20;
        return target;
    }
}

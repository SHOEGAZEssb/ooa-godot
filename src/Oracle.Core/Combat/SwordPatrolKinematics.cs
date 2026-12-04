using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Native side-view wall probes, heading and fixed-point movement of a sword enemy.</summary>
internal sealed class SwordPatrolKinematics(byte[] tables, int recoilCollision = 0, int recoilVelocity = 0)
{
    internal const int ByteCount = Velocities + 2 * 32 * 4;
    private const int CollisionTable = 64;
    private const int TargetAngles = CollisionTable + 16;
    private const int AnimationAngles = TargetAngles + 64;
    private const int Velocities = AnimationAngles + 32;

    internal int Animation(int angle) => tables[AnimationAngles + angle];

    internal int AngleToward(WalkingPosition position, WalkingPosition target)
        => ContactGeometry.AngleToward(position, target, tables.AsSpan(TargetAngles, 64));

    internal int Walls(WalkingPosition position, int angle, ReadOnlySpan<byte> collision, bool recoiling = false)
    {
        var x = position.X >> 8;
        var y = position.Y >> 8;
        var offset = (angle & 7) == 0 ? angle * 2 : (angle * 2 & 0xf0) + 8;
        var mask = 0;
        for (var probe = 0; probe < 4; probe++)
        {
            y = (y + unchecked((sbyte)tables[offset + 2 * probe])) & 255;
            x = (x + unchecked((sbyte)tables[offset + 2 * probe + 1])) & 255;
            mask = (mask << 1) | (Blocked(x, y, collision, recoiling) ? 1 : 0);
        }

        return mask;
    }

    private bool Blocked(int x, int y, ReadOnlySpan<byte> collision, bool recoiling)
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
        return (recoiling && value == 0xff) ||
            ((tables[(recoiling ? recoilCollision : CollisionTable) + index] >> stripe) & 1) != 0;
    }

    internal (WalkingPosition Position, bool Moved) Move(WalkingPosition position, int angle, bool chasing,
        ReadOnlySpan<byte> collision, bool recoiling = false)
    {
        var walls = Walls(position, angle, collision, recoiling);
        var offset = (recoiling ? recoilVelocity : Velocities + (chasing ? 128 : 0)) + angle * 4;
        var dy = BinaryPrimitives.ReadInt16LittleEndian(tables.AsSpan(offset, 2));
        var dx = BinaryPrimitives.ReadInt16LittleEndian(tables.AsSpan(offset + 2, 2));
        var (x, y) = position;
        var moved = false;
        switch (walls & 12)
        {
            case 0:
                y = Apply(y, dy, ref moved, recoiling);
                break;
            case 8 when angle <= 16:
                x = Apply(x, 0x60, ref moved, recoiling, slide: true);
                break;
            case 4 when (angle ^ 16) <= 16:
                x = Apply(x, -0x60, ref moved, recoiling, slide: true);
                break;
        }

        switch (walls & 3)
        {
            case 0:
                x = Apply(x, dx, ref moved, recoiling);
                break;
            case 1 when ((angle - 16 + 8) & 31) <= 16:
                y = Apply(y, -0x60, ref moved, recoiling, slide: true);
                break;
            case 2 when ((angle + 8) & 31) <= 16:
                y = Apply(y, 0x60, ref moved, recoiling, slide: true);
                break;
        }

        return (new WalkingPosition(x, y), moved);
    }

    private static ushort Apply(ushort position, int delta, ref bool moved, bool recoiling, bool slide = false)
    {
        var target = unchecked((ushort)(position + delta));
        if (!recoiling || !slide)
            moved |= (position >> 8) != (target >> 8) || (delta & 255) >= (recoiling ? 0x60 : 0x20);
        return target;
    }
}

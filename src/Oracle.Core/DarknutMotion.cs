using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Original side-view enemy probes, angle selection and velocity for the Darknut.</summary>
internal sealed class DarknutMotion(byte[] tables)
{
    internal const int ByteCount = Contact + 26;
    private const int CollisionTable = 64;
    private const int TargetAngles = CollisionTable + 16;
    private const int AnimationAngles = TargetAngles + 64;
    private const int Velocities = AnimationAngles + 32;
    private const int Contact = Velocities + 2 * 32 * 4;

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

    internal LinkHit? ContactHit(WalkingPosition body, int angle, int frame, WalkingPosition link)
    {
        const int linkRadius = 6;
        if (Overlaps(body, link, tables[Contact + 20] + linkRadius, tables[Contact + 21] + linkRadius))
            return CreateHit(body, link, tables[Contact + 22], DarknutContact.Body);

        var swordDirection = ((angle + 4) & 24) >> 3;
        var offset = Contact + swordDirection * 4 + frame * 2;
        var x = (body.X >> 8) + unchecked((sbyte)tables[offset + 1]);
        var y = (body.Y >> 8) + unchecked((sbyte)tables[offset]);
        var sword = new WalkingPosition(unchecked((ushort)(x << 8)), unchecked((ushort)(y << 8)));
        var radii = Contact + 16 + (swordDirection & 1) * 2;
        if (Overlaps(sword, link, tables[radii] + linkRadius, tables[radii + 1] + linkRadius))
            return CreateHit(sword, link, tables[Contact + 23], DarknutContact.Sword);

        return null;
    }

    private LinkHit CreateHit(WalkingPosition attacker, WalkingPosition link, byte damage, DarknutContact contact)
        => new(damage, (byte)AngleToward(attacker, link), tables[Contact + 24], tables[Contact + 25], contact);

    private static bool Overlaps(WalkingPosition source, WalkingPosition target, int radiusY, int radiusX)
        // The native unsigned compare accepts -radius and rejects +radius.
        => unchecked((byte)((target.Y >> 8) - (source.Y >> 8) + radiusY)) < radiusY * 2 &&
           unchecked((byte)((target.X >> 8) - (source.X >> 8) + radiusX)) < radiusX * 2;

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

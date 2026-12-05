using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Native actor velocities and side/top-down wall probes in fixed-point coordinates.</summary>
public sealed class ActorMotion
{
    private const int Angles = 32;
    private const int ProbeBytes = 64;
    private const int SpeedRows = 25;
    private static ReadOnlySpan<byte> LegacySpeedCodes => [5, 10, 20, 30, 0x50, 0x28, 0x3c];
    internal const int SpeedC0 = 3;
    internal const int Speed180 = 6;
    private const int AngleTable = 6 + ProbeBytes + SpeedRows * Angles * 4;
    private const int CollisionTables = AngleTable + 64;
    private const int TopDownProbeTable = CollisionTables + 32;
    private readonly byte[] _tables;
    internal Game Game => (Game)_tables[5];
    internal ReadOnlySpan<byte> ContactAngles => _tables.AsSpan(AngleTable, 64);

    private ActorMotion(byte[] tables) => _tables = tables;

    public static ActorMotion Read(Stream source, Game game)
    {
        var data = new byte[TopDownProbeTable + ProbeBytes];
        try
        {
            source.ReadExactly(data);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated actor motion tables.", error);
        }

        if (source.ReadByte() != -1 || !data.AsSpan(0, 4).SequenceEqual("ORFL"u8) ||
            data[4] != 7 || data[5] != (byte)game)
            throw new InvalidDataException("Invalid actor motion table header.");
        return new ActorMotion(data);
    }

    internal WalkingPosition Recoil(WalkingPosition position, int angle)
        => Step(position, angle, speed: 4);

    internal WalkingPosition Step(WalkingPosition position, int angle, int speed)
        => StepAtNativeSpeed(position, angle, LegacySpeedCodes[speed]);

    internal WalkingPosition StepAtNativeSpeed(WalkingPosition position, int angle, byte speedCode)
        => AddVelocity(position, VelocityAtNativeSpeed(speedCode).Slice(angle * 4, 4));

    internal (WalkingPosition Position, bool Arrived) Approach(WalkingPosition position, WalkingPosition target,
        byte speed, byte radius)
    {
        var angle = ContactGeometry.AngleToward(position, target, ContactAngles);
        var moved = StepAtNativeSpeed(position, angle, speed);
        var arrived = Math.Abs((target.X >> 8) - (moved.X >> 8)) <= radius &&
            Math.Abs((target.Y >> 8) - (moved.Y >> 8)) <= radius;
        if (arrived)
            moved = new((ushort)((target.X & 0xff00) | (moved.X & 0xff)),
                (ushort)((target.Y & 0xff00) | (moved.Y & 0xff)));
        return (moved, arrived);
    }

    internal static bool SupportsNativeSpeed(byte code) => code % 5 == 0 && code / 5 < SpeedRows;

    internal ReadOnlySpan<byte> VelocityAtNativeSpeed(byte speedCode)
    {
        if (!SupportsNativeSpeed(speedCode))
            throw new ArgumentOutOfRangeException(nameof(speedCode));
        return _tables.AsSpan(6 + ProbeBytes + speedCode / 5 * Angles * 4, Angles * 4);
    }

    internal static WalkingPosition AddVelocity(WalkingPosition position, ReadOnlySpan<byte> nativeVelocity)
    {
        var dy = BinaryPrimitives.ReadInt16LittleEndian(nativeVelocity);
        var dx = BinaryPrimitives.ReadInt16LittleEndian(nativeVelocity[2..]);
        return new WalkingPosition(unchecked((ushort)(position.X + dx)), unchecked((ushort)(position.Y + dy)));
    }

    /// <summary>Apply the native four-probe movement, including sliding along one blocked corner.</summary>
    internal WalkingPosition StepOnGround(WalkingPosition position, int angle, bool hopping,
        ReadOnlySpan<byte> collision)
        => StepWithWalls(position, angle, hopping ? 5 : 1, collision,
            holesAreWalls: !hopping, out _); // Native speed $100 or $40.

    /// <summary>Ordinary native $80 ground movement, treating holes as walls.</summary>
    internal WalkingPosition WalkUntilBlocked(WalkingPosition position, int angle, ReadOnlySpan<byte> collision, out bool progressed)
        => StepWithWalls(position, angle, 2, collision, holesAreWalls: true, out progressed);

    /// <summary>Ordinary native $80 ground movement for top-down creatures, treating holes as walls.</summary>
    internal WalkingPosition WalkTopDownUntilBlocked(WalkingPosition position, int angle, ReadOnlySpan<byte> collision, out bool progressed)
        => MoveTopDown(position, angle, 2, collision, out progressed);

    internal bool TopDownBlocked(WalkingPosition position, int angle, ReadOnlySpan<byte> collision)
        => Scan(position, angle, collision, boundariesOnly: false, holesAreWalls: true, topDownProfile: true) != 0;

    internal WalkingPosition MoveTopDown(WalkingPosition position, int angle, int speed,
        ReadOnlySpan<byte> collision, out bool progressed)
        => StepWithWalls(position, angle, Step(position, angle, speed), collision, holesAreWalls: true,
            out progressed, topDownProfile: true, fastMovement: speed == Speed180);

    internal WalkingPosition MoveWithSideProbes(WalkingPosition position, int angle, byte speedCode,
        ReadOnlySpan<byte> collision, bool holesAreWalls, out bool progressed)
        => StepWithWalls(position, angle, StepAtNativeSpeed(position, angle, speedCode), collision, holesAreWalls,
            out progressed, fastMovement: speedCode >= 0x32);

    internal WalkingPosition RecoilOnGround(WalkingPosition position, int angle,
        ReadOnlySpan<byte> collision, out bool progressed)
        => StepWithWalls(position, angle, 4, collision, holesAreWalls: false, out progressed);

    private WalkingPosition StepWithWalls(WalkingPosition position, int angle, int speed,
        ReadOnlySpan<byte> collision, bool holesAreWalls, out bool progressed)
        => StepWithWalls(position, angle, Step(position, angle, speed), collision, holesAreWalls, out progressed);

    internal WalkingPosition StepWithWalls(WalkingPosition position, int angle, WalkingPosition moved,
        ReadOnlySpan<byte> collision, bool holesAreWalls, out bool progressed, bool topDownProfile = false, bool fastMovement = false)
    {
        var walls = Scan(position, angle, collision, boundariesOnly: false, holesAreWalls, topDownProfile);
        var (x, y) = (position.X, position.Y);
        var (dx, dy) = ((short)(moved.X - x), (short)(moved.Y - y));
        progressed = false;
        switch (walls & 12)
        {
            case 0:
                y = moved.Y;
                progressed = MotionProgress(moved.Y, position.Y, dy, fastMovement);
                break;
            case 8 when angle <= 16:
                x = unchecked((ushort)(x + 0x60));
                progressed = !fastMovement;
                break;
            case 4 when (angle ^ 16) <= 16:
                x = unchecked((ushort)(x - 0x60));
                progressed = !fastMovement;
                break;
        }
        switch (walls & 3)
        {
            case 0:
                var beforeX = x;
                x = unchecked((ushort)(x + dx));
                progressed |= MotionProgress(x, beforeX, dx, fastMovement);
                break;
            case 2 when ((angle + 8) & 31) <= 16:
                y = unchecked((ushort)(y + 0x60));
                progressed |= !fastMovement;
                break;
            case 1 when ((angle - 8) & 31) <= 16:
                y = unchecked((ushort)(y - 0x60));
                progressed |= !fastMovement;
                break;
        }
        return new(x, y);
    }

    // Native fast movement requires a larger fractional step to count and ignores slide-only progress.
    private static bool MotionProgress(ushort after, ushort before, short velocity, bool fastMovement)
        => (after >> 8) != (before >> 8) || unchecked((byte)velocity) >= (fastMovement ? 0x60 : 0x20);

    internal static byte TileCollision(WalkingPosition position, ReadOnlySpan<byte> collision)
    {
        var tile = ((position.Y >> 8) & 0xf0) | (position.X >> 12);
        return (uint)tile < collision.Length ? collision[tile] : (byte)0xff;
    }

    internal bool BlocksProjectile(WalkingPosition position, byte collision)
        => RoomCollision.BlocksProbe(collision, position.X >> 8, position.Y >> 8, _tables.AsSpan(CollisionTables, 16));

    private int Scan(WalkingPosition origin, int angle, ReadOnlySpan<byte> collision, bool boundariesOnly, bool holesAreWalls, bool topDownProfile = false)
    {
        var probe = (topDownProfile ? TopDownProbeTable : 6) + ((angle & 7) == 0 ? angle * 2 : (angle * 2 & 0xf0) + 8);
        var (x, y) = (origin.X >> 8, origin.Y >> 8);
        var walls = 0;
        var stripes = _tables.AsSpan(CollisionTables + (holesAreWalls ? 16 : 0), 16);
        for (var index = 0; index < 4; index++)
        {
            y = (y + unchecked((sbyte)_tables[probe + index * 2])) & 255;
            x = (x + unchecked((sbyte)_tables[probe + index * 2 + 1])) & 255;
            var tile = (y & 0xf0) | (x >> 4);
            var value = (uint)tile >= collision.Length ? (byte)0xff : collision[tile];
            var blocked = value == 0xff || (!boundariesOnly && RoomCollision.BlocksProbe(value, x, y, stripes));
            walls = (walls << 1) | (blocked ? 1 : 0);
        }
        return walls;
    }

    /// <summary>Reflect before moving at native speed $80 or $100, treating holes as walls.</summary>
    internal (WalkingPosition Position, byte Angle) BounceAndWalk(WalkingPosition position, byte angle,
        ReadOnlySpan<byte> collision, bool onePixelSpeed = false)
    {
        var walls = Scan(position, angle, collision, boundariesOnly: false, holesAreWalls: true);
        var bounced = (byte)Reflect(angle, walls);
        return (Step(position, bounced, speed: onePixelSpeed ? 5 : 2), bounced);
    }

    /// <summary>Ignore floor solids and reflect only on native screen-boundary probes.</summary>
    internal (WalkingPosition Position, int Angle) Advance(WalkingPosition position, int angle, int speed,
        ReadOnlySpan<byte> collision)
    {
        var moved = Step(position, angle, speed);
        var walls = Scan(moved, angle, collision, boundariesOnly: true, holesAreWalls: false);
        return (moved, Reflect(angle, walls));
    }

    internal int ReflectBoundary(WalkingPosition position, int angle, ReadOnlySpan<byte> collision)
        => Reflect(angle, Scan(position, angle, collision, boundariesOnly: true, holesAreWalls: false));

    private static int Reflect(int angle, int walls) => ((walls & 3) != 0, (walls & 12) != 0) switch
        {
            (true, true) => (angle + 16) & 31,
            // The original reflection table rounds these two diagonals one step further.
            (true, false) when angle is 22 or 23 => 31 - angle,
            (true, false) => (-angle) & 31,
            (false, true) => (16 - angle) & 31,
            _ => angle,
    };
}

using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Fixed-point actor velocities and native boundary probes for flying top-down actors.</summary>
public sealed class FlyingMotion
{
    private const int Angles = 32;
    private const int ProbeBytes = 64;
    private readonly byte[] _tables;
    internal ReadOnlySpan<byte> ContactAngles => _tables.AsSpan(6 + ProbeBytes + 5 * Angles * 4, 64);

    private FlyingMotion(byte[] tables) => _tables = tables;

    public static FlyingMotion Read(Stream source, Game game)
    {
        var data = new byte[6 + ProbeBytes + 5 * Angles * 4 + 64];
        try
        {
            source.ReadExactly(data);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated flying actor tables.", error);
        }

        if (source.ReadByte() != -1 || !data.AsSpan(0, 4).SequenceEqual("ORFL"u8) ||
            data[4] != 3 || data[5] != (byte)game)
            throw new InvalidDataException("Invalid flying actor table header.");
        return new FlyingMotion(data);
    }

    internal WalkingPosition Recoil(WalkingPosition position, int angle)
        => Step(position, angle, speed: 4);

    private WalkingPosition Step(WalkingPosition position, int angle, int speed)
    {
        var velocity = 6 + ProbeBytes + (speed * Angles + angle) * 4;
        var dy = BinaryPrimitives.ReadInt16LittleEndian(_tables.AsSpan(velocity, 2));
        var dx = BinaryPrimitives.ReadInt16LittleEndian(_tables.AsSpan(velocity + 2, 2));
        return new WalkingPosition(unchecked((ushort)(position.X + dx)), unchecked((ushort)(position.Y + dy)));
    }

    /// <summary>Ignore floor solids and reflect only on native screen-boundary probes.</summary>
    internal (WalkingPosition Position, int Angle) Advance(WalkingPosition position, int angle, int speed,
        ReadOnlySpan<byte> collision)
    {
        var moved = Step(position, angle, speed);
        var probe = 6 + ((angle & 7) == 0 ? angle * 2 : (angle * 2 & 0xf0) + 8);
        var (x, y) = (moved.X >> 8, moved.Y >> 8);
        var walls = 0;
        for (var index = 0; index < 4; index++)
        {
            y = (y + unchecked((sbyte)_tables[probe + index * 2])) & 255;
            x = (x + unchecked((sbyte)_tables[probe + index * 2 + 1])) & 255;
            var tile = (y & 0xf0) | (x >> 4);
            walls = (walls << 1) | ((uint)tile >= collision.Length || collision[tile] == 0xff ? 1 : 0);
        }

        var horizontal = (walls & 3) != 0;
        var vertical = (walls & 12) != 0;
        var bounced = (horizontal, vertical) switch
        {
            (true, true) => (angle + 16) & 31,
            (true, false) => (-angle) & 31,
            (false, true) => (16 - angle) & 31,
            _ => angle,
        };
        return (moved, bounced);
    }
}

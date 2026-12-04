namespace Oracle.Core;

/// <summary>Original top-down movement speed rows and fixed-point steps used on ice.</summary>
public sealed class IceMotion
{
    private const int VelocityLength = 32 * 4;
    private readonly byte[] _speeds;
    private readonly byte[] _velocities;

    private IceMotion(byte[] speeds, byte[] velocities)
        => (_speeds, _velocities) = (speeds, velocities);

    public static IceMotion Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[6];
        source.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORIC\x01"u8) || header[5] != (byte)game)
            throw new InvalidDataException("Invalid slippery ground motion pack.");
        var speeds = new byte[16];
        source.ReadExactly(speeds);
        var maximum = speeds[15];
        if (maximum == 0 || maximum > 0x78 || maximum % 5 != 0 || speeds[9] == 0 ||
            speeds.AsSpan(10).ContainsAnyExceptInRange((byte)5, maximum))
            throw new InvalidDataException("Invalid slippery ground speed rows.");
        var velocities = new byte[maximum / 5 * VelocityLength];
        source.ReadExactly(velocities);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the slippery ground motion pack.");
        return new(speeds, velocities);
    }

    internal byte InitialSpeed => _speeds[8];
    internal byte AdjustPeriod => _speeds[9];
    internal byte DrySpeed(LinkTerrain surface, bool boosted)
        => _speeds[(surface switch { LinkTerrain.Grass or LinkTerrain.Pit => 2, LinkTerrain.Stairs or LinkTerrain.Vines => 3, _ => 4 }) + (boosted ? 3 : 0)];
    internal byte TopSpeed(bool boosted) => _speeds[boosted ? 15 : 12];
    internal ReadOnlySpan<byte> Velocity(byte speed)
        => speed == 0 ? [] : _velocities.AsSpan((speed / 5 - 1) * VelocityLength, VelocityLength);
}

/// <summary>Steering and inertia for the native overhead slippery floor mode.</summary>
internal sealed class IceMomentum(IceMotion motion)
{
    private bool _onIce;
    private int _periodTick;
    internal byte Angle { get; private set; } = 0xff;
    internal byte Speed { get; private set; }

    internal void ObserveDry(byte angle, LinkTerrain surface, bool moved, bool boosted)
    {
        if ((angle & 0x80) == 0)
            _onIce = false;
        Angle = angle;
        Speed = moved ? motion.DrySpeed(surface, boosted) : (byte)0;
    }

    internal void Advance(byte requested, bool boosted)
    {
        if (!_onIce)
        {
            _onIce = true;
            _periodTick = 0;
            if (motion.InitialSpeed != 0)
                Speed = motion.InitialSpeed;
        }
        if ((Angle & 0x80) != 0)
        {
            Angle = requested;
            return;
        }

        var steering = 0;
        var acceleration = -5;
        if ((requested & 0x80) == 0)
        {
            var turn = (requested - Angle + 4) & 31;
            if (turn < 9)
            {
                acceleration = 5;
                if (turn is >= 3 and < 6)
                    Angle = requested;
                else
                    steering = turn < 3 ? -1 : 1;
            }
            else if (turn is >= 16 and < 25)
            {
                turn -= 16;
                if (turn is >= 3 and < 6)
                    Angle = (byte)(requested ^ 16);
                else
                    steering = turn < 3 ? 1 : -1;
            }
            else
            {
                acceleration = 0;
                steering = turn < 16 ? 1 : -1;
            }
        }

        if (++_periodTick < motion.AdjustPeriod)
            return;
        _periodTick = 0;
        Angle = (byte)((Angle + steering) & 31);
        Speed = (byte)Math.Clamp(Speed + acceleration, 0, motion.TopSpeed(boosted));
        if (Speed != 0)
            return;
        // reaching zero speed resets the heading and primes the next acceleration
        _periodTick = 0x12;
        Angle = 0xff;
    }

    internal void Obstructed() => Speed = 0;
    internal ReadOnlySpan<byte> Velocity => motion.Velocity(Speed);
}

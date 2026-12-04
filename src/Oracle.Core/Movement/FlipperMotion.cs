namespace Oracle.Core;

public enum FlipperStage : byte { Dry = 0, Entering = 2, Swimming = 3 }

/// <summary>Original flipper velocities from the Game Boy object movement tables.</summary>
public sealed class FlipperMotion
{
    private const int RowSize = 32 * 4;
    private readonly byte[] _velocities;

    private FlipperMotion(byte[] velocities) => _velocities = velocities;

    public static FlipperMotion Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[6];
        source.ReadExactly(header);
        if (!header[..4].SequenceEqual("ORFI"u8) || header[4] is not (1 or 2) || header[5] != (byte)game)
            throw new InvalidDataException("Invalid flipper movement data.");
        var velocity = new byte[(header[4] == 1 ? 4 : 11) * RowSize];
        source.ReadExactly(velocity);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the flipper data.");
        return new(velocity);
    }

    internal bool SupportsStrokes => _velocities.Length > 4 * RowSize;
    internal ReadOnlySpan<byte> Velocity(int speed) => _velocities.AsSpan((speed - 1) * RowSize, RowSize);
}

/// <summary>Ordinary above-water entry, inertia and exit for the shared flippers.</summary>
internal sealed class SurfaceSwim
{
    private const byte Stopped = 0xff;
    private const int OrdinarySpeed = 4;
    private const int RingSpeed = 7;
    private const int DiveDuration = 0x78;
    private int _diveRemaining;
    private int _entry;
    private int _steer;
    private int _speed, _speedLimit, _strokePhase, _strokeCounter;
    private byte _angle = Stopped;
    private byte _dryAngle = Stopped;
    internal FlipperStage Stage { get; private set; }
    internal bool Submerged { get; private set; }
    internal int DiveAge { get; private set; } = -1;
    internal int SurfacingAge { get; private set; } = -1;
    internal bool BeganStroke { get; private set; }
    internal byte TravelAngle => _angle;
    internal int Speed => Stage == FlipperStage.Swimming ? _speed * 5 : 0;
    internal int StrokePhase => Stage == FlipperStage.Swimming ? _strokePhase : 0;

    internal (byte Angle, int Speed)? Tick(bool water, byte input, bool divePressed = false, bool zoraRing = false,
        bool strokePressed = false, bool swimmersRing = false, byte facing = 0, bool mermaidSuit = false)
    {
        BeganStroke = false;
        var baseSpeed = swimmersRing ? RingSpeed : OrdinarySpeed;
        if ((input & 0x80) != 0)
            input = Stopped;
        if (!water)
        {
            Reset();
            _dryAngle = input;
            return null;
        }
        if (Stage == FlipperStage.Dry)
        {
            Stage = FlipperStage.Entering;
            _entry = mermaidSuit ? 2 : 10;
            _steer = 0;
            _speed = _speedLimit = baseSpeed;
            (_strokePhase, _strokeCounter) = (0, 0);
            _angle = _dryAngle;
            return (Stopped, 0);
        }
        if (Stage == FlipperStage.Entering && --_entry > 0)
            return (_angle, _speed);
        Stage = FlipperStage.Swimming;
        UpdateDive(divePressed, zoraRing);
        if (_strokePhase == 0)
        {
            _speedLimit = baseSpeed;
            if (strokePressed)
            {
                BeganStroke = true;
                (_strokePhase, _strokeCounter) = (1, 13);
                for (var prep = 0; prep < 8; prep++)
                    AdvanceVelocity((byte)(facing * 8));
            }
        }
        if (_strokePhase != 0)
        {
            var change = _strokePhase == 1 ? 1 : -1;
            if (--_strokeCounter == 0)
            {
                if (_strokePhase == 1)
                {
                    (_strokePhase, _strokeCounter) = (2, 12);
                    _speedLimit += change;
                }
                else
                {
                    _strokePhase = 0;
                    _speed = _speedLimit = baseSpeed;
                }
            }
            else if ((_strokeCounter & 3) == 0)
                _speedLimit += change;
            if (input == Stopped)
                input = (byte)(facing * 8);
        }
        AdvanceVelocity(input);
        return (_angle, _speed);
    }

    private void AdvanceVelocity(byte input)
    {
        if (_angle == Stopped)
        {
            _angle = input;
            return;
        }

        // Every third update, approach the swimming velocity and steer by one native angle unit.
        // Small changes along the current heading align immediately.
        var (turn, speedDelta) = NativeSteering.Adjust(ref _angle, input);
        if (++_steer >= 3)
        {
            _steer = 0;
            _speed = Math.Clamp(_speed + speedDelta, 0, _speedLimit);
            _angle = _speed == 0 ? Stopped : (byte)((_angle + turn) & 31);
            if (_speed == 0)
                _steer = 3;
        }
    }

    private void UpdateDive(bool pressed, bool zoraRing)
    {
        if (pressed)
        {
            Submerged = !Submerged;
            _diveRemaining = DiveDuration;
            DiveAge = Submerged ? 0 : -1;
            SurfacingAge = Submerged ? -1 : 0;
        }
        else if (Submerged)
        {
            if (!zoraRing && --_diveRemaining == 0)
            {
                Submerged = false;
                DiveAge = -1;
                SurfacingAge = 0;
            }
            else
                DiveAge++;
        }
        else if (SurfacingAge >= 0)
            SurfacingAge++;
    }

    internal void Reset()
    {
        Stage = FlipperStage.Dry;
        _dryAngle = Stopped;
        Submerged = false;
        (DiveAge, SurfacingAge) = (-1, -1);
    }
}

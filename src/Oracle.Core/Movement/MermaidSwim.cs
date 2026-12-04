namespace Oracle.Core;

/// <summary>Ages' five-update inertial swim, with a burst after a fresh directional press.</summary>
internal sealed class MermaidSwim
{
    private byte _angle = 0xff;
    private int _speed, _steeringCounter, _quickUpdates;
    internal bool Active { get; private set; }

    internal void Start(byte angle = 0xff, int speed = 0)
    {
        Active = true;
        (_angle, _speed, _steeringCounter, _quickUpdates) = (angle, speed, 0, 0);
    }

    internal void Reset() => Active = false;

    internal (byte Angle, int Speed) Tick(byte input, bool directionPressed, bool swimmersRing)
    {
        if (!Active)
            Start();
        if (directionPressed)
            _quickUpdates = 5;
        if (_quickUpdates != 0)
        {
            _quickUpdates--;
            _steeringCounter = 20;
        }
        else
            input = 0xff;
        if (_angle >= 0x80)
        {
            _angle = input;
            return (_angle, _speed);
        }
        var (turn, speedDelta) = NativeSteering.Adjust(ref _angle, input);
        if (++_steeringCounter >= 5)
        {
            _steeringCounter = 0;
            _speed = Math.Clamp(_speed + speedDelta, 0, swimmersRing ? 11 : 9);
            _angle = _speed == 0 ? (byte)0xff : (byte)((_angle + turn) & 31);
            if (_speed == 0)
                _steeringCounter = 18;
        }
        return (_angle, _speed);
    }
}

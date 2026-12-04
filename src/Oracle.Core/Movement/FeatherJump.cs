namespace Oracle.Core;

/// <summary>One ordinary Level 1 top-down jump, with locked ascent and steerable descent.</summary>
internal sealed class FeatherJump(FeatherMotion motion, byte input)
{
    private const byte Stopped = 0xff;
    private const int MaximumSpeed = 8;
    private byte _angle = input < 32 ? input : Stopped;
    private int _speed = input < 32 ? MaximumSpeed : 0;
    private short _vertical = motion.Impulse;

    internal short Z { get; private set; }
    internal int Frame { get; private set; }
    internal byte Angle => _angle;
    internal int Speed => _speed;

    internal bool Advance(byte requested)
    {
        (Z, _vertical) = ObjectElevation.Advance(Z, _vertical, motion.Gravity);
        if (Z == 0)
            return false;
        Frame++;
        if (_vertical < 0)
            return true;
        requested = requested < 32 ? requested : Stopped;
        if (_angle == Stopped)
            _angle = requested;
        else
        {
            var (turn, speedDelta) = NativeSteering.Adjust(ref _angle, requested);
            _speed = Math.Clamp(_speed + speedDelta, 0, MaximumSpeed);
            _angle = _speed == 0 ? Stopped : (byte)((_angle + turn) & 31);
        }
        return true;
    }
}

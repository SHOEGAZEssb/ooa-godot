namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private IceMotion? _iceMotion;
    private IceMomentum? _iceMomentum;

    public bool OnIce { get; private set; }
    public byte IceSpeed => _iceMomentum?.Speed ?? 0;
    public byte IceMotionAngle => _iceMomentum?.Angle ?? 0xff;

    public void EnableIceMotion(IceMotion motion)
    {
        _iceMotion = motion;
        ResetIceMotion();
    }

    private void ResetIceMotion()
    {
        OnIce = false;
        _iceMomentum = _iceMotion is { } motion ? new(motion) : null;
    }
}

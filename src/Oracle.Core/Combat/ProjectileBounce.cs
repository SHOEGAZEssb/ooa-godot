namespace Oracle.Core;

/// <summary>The native rebound arc shared by ordinary enemy projectiles.</summary>
internal struct ProjectileBounce
{
    internal int Remaining { get; private set; }
    internal short Height { get; private set; }
    private short _verticalSpeed;

    internal void Begin()
    {
        Remaining = 32;
        _verticalSpeed = -0xe0;
    }

    internal bool Advance()
    {
        if (--Remaining == 0)
            return false;
        (Height, _verticalSpeed) = ObjectElevation.Advance(Height, _verticalSpeed, 0x0e);
        return true;
    }
}

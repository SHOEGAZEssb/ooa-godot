namespace Oracle.Core;

/// <summary>Ordinary dry landing from the shared native falling warp transition.</summary>
internal sealed class FallingRoomLanding(WalkingPosition center, int cameraY)
{
    private short _speed = 0x20;
    private byte _collapse;
    internal short Z { get; private set; }
    internal byte Phase { get; private set; }
    internal WalkingPosition Position { get; private set; } = center;
    internal bool Complete => Phase == 3;

    internal void Tick()
    {
        switch (Phase)
        {
            case 0:
                // the height is computed before the native four-pixel shadow offset
                Z = (short)(Math.Clamp(cameraY - (Position.Y >> 8) - 8, -128, -1) << 8);
                Position = Position with { Y = (ushort)(Position.Y - 0x400) };
                Phase = 1;
                break;
            case 1:
                (Z, _speed) = ObjectElevation.Advance(Z, _speed, 0x20);
                if (Z == 0)
                {
                    Phase = 2;
                    _collapse = 30;
                }
                break;
            case 2:
                if (--_collapse == 0)
                    Phase = 3;
                break;
        }
    }
}

namespace Oracle.Core;

/// <summary>The ordinary stationary item part over stable ground, with the original 8.8 bounce.</summary>
public sealed class GroundItemDrop(byte kind, WalkingPosition position, byte slot, short initialZ = 0)
{
    internal const byte Heart = 1;
    internal const byte HeartRefill = 4;
    internal const byte OneRupee = 2;
    internal const byte FiveRupees = 3;

    internal static bool Supports(byte kind) => kind is Heart or OneRupee or FiveRupees;

    public byte Kind { get; } = kind;
    public WalkingPosition Position { get; } = position;
    public byte Slot { get; } = slot;
    public byte State { get; private set; }
    public byte Countdown { get; private set; }
    public short Z { get; private set; } = initialZ;
    public short SpeedZ { get; private set; }
    public byte OamMode { get; private set; }
    public bool CanCollect { get; private set; }
    public bool Removed { get; private set; }
    public bool Visible => (OamMode & 0x80) != 0;

    /// <summary>Advance the native part and report a collected item to the owning inventory.</summary>
    public bool Tick(int frame, WalkingPosition link, int linkHeight = 0)
    {
        if (Removed)
            return false;
        if (CanCollect && Inside(linkHeight - (Z >> 8), 7) &&
            Inside((link.X >> 8) - (Position.X >> 8), 10) &&
            Inside((link.Y >> 8) - (Position.Y >> 8), 10))
        {
            Remove();
            return true;
        }

        switch (State)
        {
            case 0:
                State = 1;
                SpeedZ = -0x160;
                OamMode = 0xc1;
                break;
            case 1:
                if (Z + SpeedZ < 0)
                {
                    Z += SpeedZ;
                    SpeedZ += 0x20;
                    if (SpeedZ >= 0)
                        CanCollect = true;
                    break;
                }
                Z = 0;
                var rebound = (short)(-SpeedZ >> 1);
                if (rebound > -0x80)
                {
                    State = 2;
                    Countdown = 240;
                    OamMode = 0xc3;
                }
                else
                    SpeedZ = rebound;
                break;
            case 2:
                if (((frame ^ Slot) & 1) != 0)
                {
                    if (--Countdown == 0)
                        Remove();
                    else if (Countdown < 60)
                        OamMode ^= 0x80;
                }
                break;
        }
        return false;
    }

    private void Remove()
    {
        Removed = true;
        State = Countdown = OamMode = 0;
        Z = SpeedZ = 0;
        CanCollect = false;
    }

    private static bool Inside(int delta, int radius) => (uint)(delta + radius) < 2 * radius;
}

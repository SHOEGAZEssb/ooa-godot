namespace Oracle.Core;

/// <summary>The native dormant, sparkling, and speaking phases of an interactive owl part.</summary>
public sealed class OwlStatue(byte tile, byte hint)
{
    public WalkingPosition Position { get; } = RoomTileState.CellCenter(tile);
    public ushort Hint { get; } = (ushort)(0x3900 | hint);
    public byte State { get; private set; } = 1;
    public byte Remaining { get; private set; }
    internal void Activate()
    {
        if (State == 1)
            (State, Remaining) = (2, 50);
    }

    internal bool Intersects(WalkingPosition seed, short height)
        => State == 1 && ContactGeometry.OverlapsHeight(height >> 8, 0) &&
            ContactGeometry.Overlaps(Position, seed, 11, 11); // Owl radius 7 plus seed radius 4.

    internal bool Tick()
    {
        if (State == 1)
            return false;
        if (--Remaining == 0)
            (State, Remaining) = State == 2 ? ((byte)3, (byte)30) : ((byte)1, (byte)0);
        return State == 3 && Remaining == 22;
    }
}

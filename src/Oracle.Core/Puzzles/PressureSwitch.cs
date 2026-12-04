namespace Oracle.Core;

/// <summary>Source-backed placement for a native floor button.</summary>
internal readonly record struct PressureSwitchPlacement(byte Tile, byte Bit, byte InitialMetatile, bool HoldDown)
{
    internal WalkingPosition Center => new((ushort)(((Tile & 15) * 16 + 8) << 8), (ushort)(((Tile >> 4) * 16 + 8) << 8));
}

internal sealed class PressureSwitch(RoomTileState tiles, PressureSwitchPlacement placement)
{
    internal const byte ReleasedMetatile = 0x0c;
    private const byte PressedMetatile = 0x0d;
    private const int CoveredReleaseDelay = 28;
    private const int ContactRadius = 8; // native button radius 2 plus Link's radius 6
    private int _releaseDelay;
    private bool _pressed, _covered;

    public byte Tile => placement.Tile;
    public byte Trigger => (byte)(1 << placement.Bit);
    public bool ShowingPressed => tiles.MetatileOr(Tile, placement.InitialMetatile) == PressedMetatile;

    /// <summary>Return state changes in part-update order so consumers see the original shared bits.</summary>
    public bool? Observe(WalkingPosition actor, bool grounded)
    {
        var metatile = tiles.MetatileOr(Tile, placement.InitialMetatile);
        if (_pressed && !placement.HoldDown)
        {
            if (_covered && metatile is ReleasedMetatile or PressedMetatile)
                Uncover(metatile);
            return null;
        }
        if (ContactGeometry.Overlaps(placement.Center, actor, ContactRadius, ContactRadius))
        {
            if (!grounded || _pressed)
                return null;
            Publish(PressedMetatile);
            _pressed = true;
            return true;
        }

        if (metatile is not (ReleasedMetatile or PressedMetatile))
        {
            _covered = true;
            if (_pressed)
                return null;
            _releaseDelay = CoveredReleaseDelay;
            _pressed = true;
            return true; // do not paint the button over the object covering it
        }

        if (_covered)
            Uncover(metatile);

        if (!_pressed || (_releaseDelay > 0 && --_releaseDelay > 0))
            return null;
        Publish(ReleasedMetatile);
        _pressed = false;
        return false;
    }

    private void Uncover(byte metatile)
    {
        _covered = false;
        if (_pressed && metatile == ReleasedMetatile)
            Publish(PressedMetatile); // restore the underlying pressed tile as the object leaves
    }

    private void Publish(byte metatile) => tiles.Replace(Tile, metatile, tiles.Collisions[Tile]);
}

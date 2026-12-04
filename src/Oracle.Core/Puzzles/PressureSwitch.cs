namespace Oracle.Core;

/// <summary>Source-backed placement for an ordinary latching floor button.</summary>
internal readonly record struct PressureSwitchPlacement(byte Tile, byte Bit, byte PressedTile, byte RadiusY, byte RadiusX)
{
    internal WalkingPosition Center => new((ushort)(((Tile & 15) * 16 + 8) << 8), (ushort)(((Tile >> 4) * 16 + 8) << 8));
}

internal sealed class PressureSwitch(RoomTileState tiles, PressureSwitchPlacement placement)
{
    public byte Tile => placement.Tile;
    public byte Trigger => Pressed ? (byte)(1 << placement.Bit) : (byte)0;
    public bool Pressed { get; private set; }

    /// <summary>A grounded eligible actor permanently presses the one-shot version.</summary>
    public void Observe(WalkingPosition actor, int radiusY, int radiusX, bool grounded)
    {
        if (Pressed || !grounded || !ContactGeometry.Overlaps(placement.Center, actor,
            placement.RadiusY + radiusY, placement.RadiusX + radiusX))
            return;

        Pressed = true;
        tiles.Replace(placement.Tile, placement.PressedTile, tiles.Collisions[placement.Tile]);
    }
}

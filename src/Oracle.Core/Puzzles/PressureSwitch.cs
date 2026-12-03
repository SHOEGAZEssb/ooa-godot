namespace Oracle.Core;

/// <summary>Source-backed placement for an ordinary latching floor button.</summary>
public readonly record struct PressureSwitchPlacement(byte Tile, byte Bit, byte PressedTile, byte RadiusY, byte RadiusX)
{
    internal WalkingPosition Center => new((ushort)(((Tile & 15) * 16 + 8) << 8), (ushort)(((Tile >> 4) * 16 + 8) << 8));
}

public sealed class PressureSwitch(RoomTileState tiles, PressureSwitchPlacement placement)
{
    internal static PressureSwitch[]? AdmitLatching(RoomTileState tiles, IEnumerable<RoomObjectRecord> objects)
    {
        var buttons = objects.Where(record => record is { Kind: RoomObjectKind.TilePart, Id: 0x09 }).ToArray();
        // Hold-down buttons require additional occupancy rules; do not make a partial trigger byte available.
        if (buttons.Length == 0 || buttons.Any(button => (button.Subtype & 0x80) != 0))
            return null;
        return buttons.Select(button => new PressureSwitch(tiles,
            new(button.Parameter, (byte)(button.Subtype & 7), PressedTile: 0x0d, RadiusY: 2, RadiusX: 2))).ToArray();
    }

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

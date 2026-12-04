namespace Oracle.Core;

/// <summary>One room visit's native latching floor parts and their shared trigger byte.</summary>
public sealed class RoomFloorSwitches
{
    private readonly PressureSwitch[] _buttons;
    private RoomFloorSwitches(PressureSwitch[] buttons) => _buttons = buttons;

    public IEnumerable<byte> PressedTiles => _buttons.Where(button => button.Pressed).Select(button => button.Tile);
    public byte ActiveTriggers { get; private set; }

    /// <summary>Admit native one-shot buttons; a hold-down button needs occupancy tracking.</summary>
    public static RoomFloorSwitches? Admit(RoomTileState tiles, IEnumerable<RoomObjectRecord> objects)
    {
        var buttons = objects.Where(record => record is { Kind: RoomObjectKind.TilePart, Id: 0x09 }).ToArray();
        // A partial trigger byte could falsely satisfy a script's exact equality check.
        if (buttons.Length == 0 || buttons.Any(button => (button.Subtype & 0x80) != 0 ||
            button.Parameter >= tiles.Collisions.Length || (button.Parameter & 15) == 15))
            return null;
        return new(buttons.Select(button => new PressureSwitch(tiles,
            new(button.Parameter, (byte)(button.Subtype & 7), PressedTile: 0x0d, RadiusY: 2, RadiusX: 2))).ToArray());
    }

    /// <summary>Observe floor parts after the room interactions have read the preceding trigger byte.</summary>
    public void Observe(WalkingPosition position, bool grounded)
    {
        if (!grounded)
            return;
        byte mask = 0;
        foreach (var button in _buttons)
        {
            button.Observe(position, radiusY: 6, radiusX: 6, grounded);
            mask |= button.Trigger;
        }
        ActiveTriggers = mask;
    }
}

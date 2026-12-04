namespace Oracle.Core;

/// <summary>One room visit's native floor parts and their shared trigger byte.</summary>
public sealed class RoomFloorSwitches
{
    private readonly PressureSwitch[] _buttons;
    private RoomFloorSwitches(PressureSwitch[] buttons) => _buttons = buttons;

    public IEnumerable<byte> PressedTiles => _buttons.Where(button => button.ShowingPressed).Select(button => button.Tile);
    public byte ActiveTriggers { get; private set; }

    /// <summary>Admit native latching and hold-down button parts.</summary>
    public static RoomFloorSwitches? Admit(RoomTileState tiles, IEnumerable<RoomObjectRecord> objects,
        Func<byte, byte>? originalMetatile = null)
    {
        var buttons = objects.Where(record => record is { Kind: RoomObjectKind.TilePart, Id: 0x09 }).ToArray();
        if (buttons.Length == 0 || buttons.Any(button => button.Parameter >= tiles.Collisions.Length ||
            (button.Parameter & 15) == 15))
            return null;
        return new(buttons.Select(button => new PressureSwitch(tiles,
            new(button.Parameter, (byte)(button.Subtype & 7), originalMetatile?.Invoke(button.Parameter) ??
                PressureSwitch.ReleasedMetatile, HoldDown: (button.Subtype & 0x80) != 0))).ToArray());
    }

    /// <summary>Observe floor parts after the room interactions have read the preceding trigger byte.</summary>
    public void Observe(WalkingPosition position, bool grounded)
    {
        foreach (var button in _buttons)
            if (button.Observe(position, grounded) is bool pressed)
                ActiveTriggers = pressed
                    ? (byte)(ActiveTriggers | button.Trigger)
                    : (byte)(ActiveTriggers & ~button.Trigger);
    }
}

namespace Oracle.Core;

/// <summary>A source tile leading to the native large-room walk-in.</summary>
public readonly record struct DoorwayPlacement(byte SourceTile, byte ArrivalX, byte ArrivalY, byte Angle)
{
    internal WalkingPosition Arrival => new((ushort)(ArrivalX << 8), (ushort)(ArrivalY << 8));
    public int Facing => Angle >> 3;
}

/// <summary>Arrival suppression, handoff and original vertical doorway walk-in.</summary>
public sealed class RoomDoorway(DoorwayPlacement placement, bool suppressed)
{
    private const int HandoffUpdates = 2;
    private const int WalkInUpdates = 28;
    private const int TotalUpdates = HandoffUpdates + WalkInUpdates;
    private int _updates = -1;

    public bool BlocksControl => _updates is >= 0 and < TotalUpdates;
    public bool Loaded => _updates >= HandoffUpdates;

    public bool TryRequest(WalkingPosition position, ReadOnlySpan<byte> collision)
    {
        if (_updates != -1)
            return false;
        if (RoomTerrain.TileAt(position, yOffset: 4) != placement.SourceTile)
            suppressed = false;
        if (!TileWarpPlacement.Accepts(position, placement.SourceTile, collision[placement.SourceTile] != 0, suppressed))
            return false;
        Begin();
        return true;
    }

    // The catalog executor has already checked the full native trigger geometry.
    internal void Begin() => _updates = 0;

    public WalkingPosition Tick(WalkingPosition position)
    {
        if (!BlocksControl)
            return position;
        return ++_updates switch
        {
            HandoffUpdates => new((ushort)(placement.Arrival.X | (position.X & 255)),
                (ushort)(placement.Arrival.Y | (position.Y & 255))),
            > HandoffUpdates and < TotalUpdates => VerticalWarpWalk.Step(position, placement.Angle),
            _ => position,
        };
    }
}

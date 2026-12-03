namespace Oracle.Core;

/// <summary>Native script parameters for a tile revealed after a short puff.</summary>
public readonly record struct TriggeredTilePlacement(byte Tile, byte Trigger, byte RevealTile, byte Collision, byte Wait)
{
    public WalkingPosition Center => new((ushort)(((Tile & 15) * 16 + 8) << 8), (ushort)(((Tile >> 4) * 16 + 8) << 8));
}

public sealed class TriggeredTileReveal(RoomTileState tiles, TriggeredTilePlacement placement)
{
    private const int PuffAt = 2;
    private int _updates = -1;
    public byte Tile => placement.Tile;
    public bool Revealed { get; private set; }
    public int? PuffFrame => RoomRevealPuff.FrameAt(_updates - PuffAt);
    public WalkingPosition Position => placement.Center;

    /// <summary>Observe the trigger in the native interaction slot, before current-frame floor parts.</summary>
    public void Tick(byte triggers)
    {
        if (_updates < 0 && triggers != placement.Trigger)
            return;
        var publishAt = PuffAt + 1 + placement.Wait;
        _updates = Math.Min(Math.Max(publishAt, PuffAt + RoomRevealPuff.Duration), _updates + 1);
        if (!Revealed && _updates == publishAt)
        {
            tiles.Replace(placement.Tile, placement.RevealTile, placement.Collision);
            Revealed = true;
        }
    }
}

/// <summary>Original paired producers bound to the same room and trigger byte.</summary>
public readonly record struct PressureRevealRule(byte Room, PressureSwitchPlacement Switch, TriggeredTilePlacement Reveal);

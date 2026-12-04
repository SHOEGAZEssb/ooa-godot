namespace Oracle.Core;

/// <summary>Ordinary top-down pit pull, fall, and local recovery. Warp pits are separate.</summary>
public sealed class OrdinaryPit(WalkingPosition entrance)
{
    private int _previousTile = -1;
    private WalkingPosition _respawn = OnWholePixels(entrance);
    private int _elapsed;
    private readonly LocalTerrainRecovery _recovery = new();

    public int TicksOverPit { get; private set; }
    public int FallFrame => _elapsed switch { < 16 => 0, < 26 => 1, _ => 2 };
    public PitPhase Phase { get; private set; }
    public bool ControlsLocked => Phase != PitPhase.None;
    internal bool CanSteer => TicksOverPit < 16;

    private static WalkingPosition OnWholePixels(WalkingPosition position)
        => new((ushort)(position.X & 0xff00), (ushort)(position.Y & 0xff00));

    internal void RememberEntrance(WalkingPosition position)
    {
        _respawn = OnWholePixels(position);
        LeavePit();
    }

    internal LinkTerrain SampleFloor(ref WalkingPosition position, RoomTerrain? terrain)
    {
        var tile = RoomTerrain.TileUnder(position);
        var surface = terrain?.At(tile) ?? LinkTerrain.Normal;
        if (surface == LinkTerrain.Pit)
            position = Pull(position, tile);
        else
            LeavePit();
        return surface;
    }

    internal void BeginPitAtCollapse(int tile)
        => (_previousTile, TicksOverPit) = (tile, -1);

    private void LeavePit()
    {
        TicksOverPit = 0;
        _previousTile = -1;
    }

    private WalkingPosition Pull(WalkingPosition position, int tile)
    {
        TicksOverPit = _previousTile < 0 ? 1 : _previousTile != tile ? 14 : TicksOverPit + 1;
        _previousTile = tile;
        var x = position.X >> 8;
        var y = position.Y >> 8;
        switch (TicksOverPit & 3)
        {
            case 0:
                y += y <= ((y + 5) & 0xf0) + 8 ? 1 : -1;
                break;
            case 1:
                x += (x & 15) <= 8 ? 1 : -1;
                break;
            default:
                return position;
        }

        if ((x & 15) is >= 7 and <= 9 && (y & 15) is >= 7 and <= 9)
            Phase = PitPhase.BeginFall;
        return new WalkingPosition((ushort)((x << 8) | (position.X & 0xff)),
            (ushort)((y << 8) | (position.Y & 0xff)));
    }

    internal WalkingPosition AdvanceRecovery(WalkingPosition position, LinkVitality vitality)
    {
        switch (Phase)
        {
            case PitPhase.BeginFall:
                Phase = PitPhase.Falling;
                _elapsed = 0;
                return new WalkingPosition((ushort)((position.X & 0xf000) | 0x0800),
                    (ushort)((position.Y & 0xf000) | 0x0800));
            case PitPhase.Falling when ++_elapsed >= 37:
                Phase = PitPhase.Hidden;
                return _recovery.Begin(position, _respawn, hidden: 2, recovery: 16);
            case PitPhase.Hidden:
            case PitPhase.Recovering:
                _recovery.Advance(vitality);
                Phase = _recovery.Phase switch
                {
                    LocalRecoveryPhase.Hidden => PitPhase.Hidden,
                    LocalRecoveryPhase.Recovering => PitPhase.Recovering,
                    _ => PitPhase.None,
                };
                break;
        }

        return position;
    }
}

public enum PitPhase : byte
{
    None, BeginFall, Falling, Hidden, Recovering,
}

namespace Oracle.Core;

/// <summary>One shutter's tile and native proximity rule.</summary>
public readonly record struct ShutterPlacement(byte Room, byte Tile, ScreenEdge Edge, byte Closed, byte Open,
    byte RadiusY, byte RadiusX)
{
    internal WalkingPosition Center => new((ushort)(((Tile & 15) * 16 + 8) << 8), (ushort)(((Tile >> 4) * 16 + 8) << 8));

    internal WalkingPosition InteriorCheckpoint
    {
        get
        {
            var tile = Tile + (Edge switch
            {
                ScreenEdge.Up => 16,
                ScreenEdge.Right => -1,
                ScreenEdge.Down => -16,
                ScreenEdge.Left => 1,
                _ => throw new ArgumentOutOfRangeException(nameof(Edge)),
            });
            return new((ushort)(((tile & 15) * 16 + 8) << 8), (ushort)(((tile >> 4) * 16 + 8) << 8));
        }
    }

    internal bool Touches(WalkingPosition link)
        => ContactGeometry.Overlaps(link, Center, RadiusY + 6, RadiusX + 6);
}

/// <summary>Native edge shutter tile substituted when Link is about to enter through it.</summary>
public readonly record struct EntryShutterPlacement(byte Tile, ScreenEdge Edge, byte Open)
{
    internal static bool Matches(byte tile, ScreenEdge edge, ScreenEdge fromTravel, WalkingPosition landing)
        => edge == (ScreenEdge)((int)fromTravel ^ 2) && RoomTerrain.TileAt(landing) == tile;

    internal static EntryShutterPlacement? OpenOnArrival(RoomTileState tiles, IEnumerable<EntryShutterPlacement> entries,
        ScreenEdge travel, WalkingPosition landing)
    {
        foreach (var entry in entries)
        {
            if (!Matches(entry.Tile, entry.Edge, travel, landing))
                continue;
            tiles.Replace(entry.Tile, entry.Open, 0);
            return entry;
        }

        return null;
    }
}

/// <summary>Shared shutter transitions; art changes before collision on opening.</summary>
internal sealed class DungeonShutter(RoomTileState tiles, int tile, byte closedMetatile, byte openMetatile)
{
    private const int CollisionDelay = 6;
    private int _updatesLeft;
    private bool _targetOpen;

    public bool ShowingOpen => tiles.MetatileOr(tile, Passable ? openMetatile : closedMetatile) == openMetatile;
    public bool Passable => (tiles.Collisions[tile] & 15) == 0;
    public bool IsMoving => _updatesLeft > 0;

    public void StartOpen(int delay)
    {
        if (Passable || IsMoving)
            return;
        _targetOpen = true;
        _updatesLeft = delay + CollisionDelay;
    }

    public void StartClose(int delay = 3)
    {
        if (!Passable || IsMoving)
            return;
        _targetOpen = false;
        _updatesLeft = delay + CollisionDelay;
    }

    public void Tick()
    {
        if (_updatesLeft == 0)
            return;
        _updatesLeft--;
        if (_targetOpen && _updatesLeft == CollisionDelay)
            tiles.Replace(tile, openMetatile, tiles.Collisions[tile]);
        else if (_updatesLeft == 0)
            tiles.Replace(tile, _targetOpen ? openMetatile : closedMetatile, _targetOpen ? (byte)0 : (byte)15);
    }
}

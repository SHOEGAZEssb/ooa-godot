namespace Oracle.Core;

/// <summary>The native half-open graphics shown during a rail door's transition.</summary>
public readonly record struct RailDoorVisual(int Cell, ScreenEdge Side, byte Open, byte Closed);

/// <summary>Runs a closed rail door's open request and the incoming door's delayed close.</summary>
internal sealed class RailDoorVisit(RailDoorRules rules, RoomFloorMap floor, RoomTileState tiles)
{
    private const int CloseScriptDispatchUpdates = 3;
    private int? _queuedOpen;
    private Closing? _closing;
    private Transition? _transition;

    private sealed record Transition(RailDoorVisual Visual, int Remaining, bool Opening);
    private sealed record Closing(RailDoorVisual Visual, int RadiusY, int RadiusX, int? Delay = null);
    internal RailDoorVisual? Visual => _transition?.Visual;

    internal void QueueOpen(int cell) => _queuedOpen = cell;

    internal void SetIncoming(int cell, ScreenEdge side)
    {
        var (open, closed, radiusY, radiusX) = rules.Facing(side);
        var baseTile = BaseTile(cell);
        if (baseTile != closed && baseTile != open)
            return;
        _closing = new(new(cell, side, open, closed), radiusY, radiusX);
    }

    internal static void OpenIncoming(RailDoorRules rules, RoomFloorMap floor, RoomTileState tiles,
        int cell, ScreenEdge side)
    {
        var (open, closed, _, _) = rules.Facing(side);
        if (TileAt(floor, cell) == closed)
            tiles.Replace(cell, open, floor.Metatiles.CollisionFor(open));
    }

    internal void Tick(WalkingPosition cart)
    {
        if (_transition is { } transition)
        {
            if (transition.Remaining == 1)
            {
                Commit(transition);
                _transition = null;
            }
            else
                _transition = transition with { Remaining = transition.Remaining - 1 };
        }

        if (_queuedOpen is int opening)
        {
            _queuedOpen = null;
            if (rules.Find(tiles.MetatileOr(opening, BaseTile(opening)), out var side, out var open))
            {
                var old = tiles.MetatileOr(opening, BaseTile(opening));
                // The rail is readable before the native interleave publishes its collision.
                tiles.Replace(opening, open, tiles.Collisions[opening]);
                _transition = new(new(opening, side, open, old), rules.InterleaveUpdates, Opening: true);
            }
        }

        if (_closing is { } close)
        {
            if (close.Delay == 1)
            {
                _transition = new(close.Visual, rules.InterleaveUpdates, Opening: false);
                _closing = null;
            }
            else if (close.Delay is int prior)
                _closing = close with { Delay = prior - 1 };
            else if (!ContactGeometry.Overlaps(RoomTileState.CellCenter(close.Visual.Cell), cart, close.RadiusY, close.RadiusX))
                _closing = close with { Delay = CloseScriptDispatchUpdates };
        }
    }

    private void Commit(Transition transition)
    {
        var (cell, _, open, closed) = transition.Visual;
        var tile = transition.Opening ? open : closed;
        tiles.Replace(cell, tile, floor.Metatiles.CollisionFor(tile));
    }

    private byte BaseTile(int cell) => TileAt(floor, cell);

    private static byte TileAt(RoomFloorMap floor, int cell)
        => cell < 0 || (cell & 15) >= floor.Layout.Width || (cell >> 4) >= floor.Layout.Height
            ? (byte)255 : floor.Layout.TileAt(cell & 15, cell >> 4);
}

namespace Oracle.Core;

/// <summary>Consecutive grounded updates on one cracked tile during a room visit.</summary>
internal sealed class CrackedFloor
{
    private int _tile = -1;
    private int _ticks;

    internal bool Tick(int tile, LinkTerrain surface)
    {
        if (surface != LinkTerrain.CrackedFloor)
        {
            Reset();
            return false;
        }

        if (_tile != tile)
            (_tile, _ticks) = (tile, 0);
        if (++_ticks != 32)
            return false;

        Reset();
        return true;
    }

    internal void Reset() => (_tile, _ticks) = (-1, 0);
}

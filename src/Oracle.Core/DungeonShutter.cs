namespace Oracle.Core;

/// <summary>Open a north shutter after the enemy gate clears, publishing art before passability.</summary>
internal sealed class DungeonShutter(RoomTileState tiles, int tile, byte openMetatile)
{
    private const int DrawOpenAt = 11;
    private const int ClearCollisionAt = 17;
    private int _openUpdates = -1;

    public bool ShowingOpen => _openUpdates >= DrawOpenAt;
    public bool Passable => _openUpdates >= ClearCollisionAt;

    public void Tick(bool enemiesCleared)
    {
        if (!enemiesCleared || Passable)
            return;
        _openUpdates++;
        if (_openUpdates == DrawOpenAt)
            tiles.Replace(tile, openMetatile, tiles.Collisions[tile]);
        else if (_openUpdates == ClearCollisionAt)
            tiles.Replace(tile, openMetatile, 0);
    }
}

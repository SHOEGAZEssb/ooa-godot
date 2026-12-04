namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private DungeonBreakEdges? _crackedPassages;

    /// <summary>Use the original flag bindings for cracked dungeon passages.</summary>
    public void EnableDungeonBreakEdges(DungeonBreakEdges passages)
    {
        _crackedPassages = passages;
        RestoreCrackedPassages(Room, _tiles);
    }

    private bool OpenCrackedPassage(byte profile, byte tile, TileBreakRule rule)
    {
        if ((rule.Effect & 0x80) == 0 || _crackedPassages?.Find(profile, tile) is not { } direction ||
            _dungeons?.Neighbor(Room.Address, Room.DungeonIndex, direction) is null)
            return false;
        DoorMemoryFor(Room).Unlock(Room.Address.Index, direction);
        return true;
    }

    private void RestoreCrackedPassages(LogicalRoomGround room, RoomTileState tiles)
    {
        if (_crackedPassages is not { } passages || _bombTiles is not { } breakable ||
            room.DungeonIndex == 0xff || _findBombFloor?.Invoke(room) is not { } floor)
            return;
        var flags = _progress.FlagsAt(room.Address);
        if ((flags & 15) == 0)
            return;
        for (var y = 0; y < floor.Layout.Height; y++)
        for (var x = 0; x < floor.Layout.Width; x++)
        {
            var cell = y * 16 + x;
            var tile = tiles.MetatileOr(cell, floor.Layout.TileAt(x, y));
            if (passages.Find(floor.CollisionIndex, tile) is { } direction && (flags & (1 << (int)direction)) != 0 &&
                breakable.Find(floor.CollisionIndex, tile, source: 4) is { Replacement: not 0 } rule)
                tiles.Replace(cell, rule.Replacement, floor.Metatiles.CollisionFor(rule.Replacement));
        }
    }
}

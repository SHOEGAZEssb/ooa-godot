namespace Oracle.Core;

/// <summary>One view of a dungeon's native floor grid, driven by current session progress.</summary>
public sealed class DungeonMapView(byte dungeon, DungeonLayout layout, DungeonMapRules rules, DungeonInventory items,
    Func<LayoutAddress, byte> roomFlags, LayoutAddress current, byte initialFloor)
{
    public byte Dungeon { get; } = dungeon;
    public int Floor { get; private set; } = initialFloor;
    public int CurrentFloor { get; } = initialFloor;
    public int FloorCount => layout.Floors.Count;
    public bool HasMap => items.HasMap(Dungeon);
    public bool HasBossKey => items.HasBossKey(Dungeon);
    public bool HasCompass => items.HasCompass(Dungeon);
    public int KeyCount => items.Keys.Count(Dungeon);
    public int CurrentCell => Floor == CurrentFloor ? layout.Floors[Floor].Rooms.IndexOf(current.Index) : -1;

    public bool MoveFloor(int direction)
    {
        if (direction is not (-1 or 1))
            return false;
        for (var candidate = Floor + direction; (uint)candidate < FloorCount; candidate += direction)
            if (CanView(candidate))
            {
                Floor = candidate;
                return true;
            }
        return false;
    }

    public byte[] Glyphs()
    {
        var rooms = layout.Floors[Floor].Rooms;
        var glyphs = new byte[DungeonFloor.CellCount];
        for (var index = 0; index < rooms.Length; index++)
        {
            var room = new LayoutAddress(layout.Group, rooms[index]);
            glyphs[index] = rules.Glyph(room, roomFlags(room), HasMap, HasCompass);
        }
        return glyphs;
    }

    private bool CanView(int floor)
    {
        if (HasMap || floor == CurrentFloor)
            return true;
        foreach (var room in layout.Floors[floor].Rooms)
            if (room != 0 && (roomFlags(new(layout.Group, room)) & DungeonMapRules.VisitedFlag) != 0)
                return true;
        return false;
    }
}

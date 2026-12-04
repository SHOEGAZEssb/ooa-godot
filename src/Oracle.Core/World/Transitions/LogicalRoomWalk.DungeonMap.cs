namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private DungeonLayoutCatalog? _mapFloors;
    private DungeonMapRules? _mapRules;

    public void EnableDungeonMap(DungeonLayoutCatalog floors, DungeonMapRules rules)
    {
        (_mapFloors, _mapRules) = (floors, rules);
        MarkDungeonMapVisit();
    }

    private void MarkDungeonMapVisit()
    {
        if (!Room.SideView && _mapFloors?.Get(Room.DungeonIndex) is { } dungeon && dungeon.Group == Room.Address.Group)
            _progress.Merge(Room.Address, DungeonMapRules.VisitedFlag);
    }

    /// <summary>Open a dungeon map from a room that has a unique native floor placement.</summary>
    public DungeonMapView? OpenDungeonMap()
    {
        if (Room.SideView || _mapFloors?.Get(Room.DungeonIndex) is not { } dungeon ||
            _mapRules is not { } rules || dungeon.Group != Room.Address.Group || Room.Address.Index == 0)
            return null;
        var currentFloor = -1;
        for (var floor = 0; floor < dungeon.Floors.Count; floor++)
        {
            var count = dungeon.Floors[floor].Occurrences(Room.Address.Index);
            if (count == 0)
                continue;
            if (count != 1 || currentFloor >= 0)
                return null;
            currentFloor = floor;
        }
        return currentFloor >= 0
            ? new(Room.DungeonIndex, dungeon, rules, DungeonItems, RoomFlagsAt, Room.Address, (byte)currentFloor) : null;
    }
}

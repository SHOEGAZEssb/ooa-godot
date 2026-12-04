namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private RailDoorRules? _railDoorRules;
    private Func<LogicalRoomGround, RoomFloorMap?>? _findRailFloor;
    private RailDoorVisit? _railDoors;

    public RailDoorVisual? RailDoorVisual => _railDoors?.Visual;

    /// <summary>Bind the native rail-door table and admitted metatile properties.</summary>
    public void EnableRailDoors(RailDoorRules rules, Func<LogicalRoomGround, RoomFloorMap?> floor)
    {
        (_railDoorRules, _findRailFloor) = (rules, floor);
        EnterRailDoors(null);
    }

    private void EnterRailDoors(ScreenEdge? incoming)
    {
        _railDoors = !Room.Outdoors && !Room.SideView && _railDoorRules is { } rules && _findRailFloor?.Invoke(Room) is { } floor
            ? new(rules, floor, _tiles) : null;
        if (incoming is { } travel && ActiveMinecart is { Phase: MinecartPhase.Riding })
            _railDoors?.SetIncoming(RoomTerrain.TileAt(Position), OppositeSide(travel));
    }

    private void StageIncomingRailDoor(LogicalRoomGround destination, RoomTileState tiles, WalkingPosition landing, ScreenEdge travel)
    {
        if (_railDoorRules is { } rules && _findRailFloor?.Invoke(destination) is { } floor)
            RailDoorVisit.OpenIncoming(rules, floor, tiles, RoomTerrain.TileAt(landing), OppositeSide(travel));
    }

    private static ScreenEdge OppositeSide(ScreenEdge side) => (ScreenEdge)((byte)side ^ 2);
}

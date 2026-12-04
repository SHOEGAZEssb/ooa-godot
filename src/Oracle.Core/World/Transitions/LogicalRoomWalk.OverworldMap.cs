namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private bool _overworldMapEnabled;

    public void EnableOverworldMap()
    {
        _overworldMapEnabled = true;
        MarkOverworldMapVisit();
    }

    private void MarkOverworldMapVisit()
    {
        if (_overworldMapEnabled && Room.Address.Group is 0 or 1 && Room.Outdoors && !Room.SideView)
            _progress.Merge(Room.Address, DungeonMapRules.VisitedFlag);
    }

    public OverworldMapView? OpenOverworldMap()
        => _overworldMapEnabled && Room.Address.Group == 0 && Room.Outdoors && !Room.SideView &&
            (warps.Game == Game.Seasons || (Room.Address.Index & 15) < 14 && Room.Address.Index >> 4 < 14)
            ? new(warps.Game, Room.Address.Index, RoomFlagsAt) : null;
}

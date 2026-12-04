namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private Func<LogicalRoomGround, RoomTileState, byte, CrystalSwitchVisit?>? _findCrystals;
    private CrystalSwitchVisit? _crystalSwitches;
    public byte CrystalSwitchBits { get; private set; }

    /// <summary>Bind the native switch parts and their linked tile interactions for each dungeon room.</summary>
    public void EnableCrystalSwitches(CrystalSwitchRules rules, RoomObjectCatalog objects, byte mode,
        Func<LogicalRoomGround, RoomFloorMap?> floor)
    {
        _findCrystals = (room, tiles, bits) => floor(room) is { } map
            ? new(tiles, map, rules, objects.Select(room.Address.Group, room.Address.Index, mode), bits) : null;
        EnterCrystalSwitchRoom();
    }

    private void EnterCrystalSwitchRoom()
        => _crystalSwitches = Room.DungeonIndex >= 16 || Room.Outdoors || Room.SideView
            ? null : _findCrystals?.Invoke(Room, _tiles, CrystalSwitchBits);

    private void PrepareCrystalSwitches() => _crystalSwitches?.UpdateLinkedTiles(CrystalSwitchBits);

    private void TickCrystalSwitches()
    {
        if (_crystalSwitches is not { } visit)
            return;
        CrystalSwitchBits = visit.ApplyQueuedHit(CrystalSwitchBits);
        visit.Observe(Boomerang);
    }
}

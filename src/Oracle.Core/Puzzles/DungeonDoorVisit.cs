namespace Oracle.Core;

/// <summary>Door controllers and collision edits for one visit, prepared before landing is tested.</summary>
internal sealed record DungeonDoorVisit(RoomTileState Tiles, DungeonKeyDoors? Keys = null,
    EnemyGateShutters? Gates = null, TriggerShutters? TriggerGates = null, bool PartialCount = false,
    EntryShutterPlacement? Entry = null)
{
    internal static DungeonDoorVisit Prepare(RoomTileState tiles, byte room, byte dungeon,
        DungeonDoorSetup setup, DungeonUnlocks? unlocks, DungeonKeys keys, ScreenEdge? travel, WalkingPosition landing, Func<byte, bool>? hasBossKey = null)
    {
        var locks = unlocks is not null && setup.KeyDoors.Count > 0
            ? new DungeonKeyDoors(tiles, room, dungeon, setup.KeyDoors, unlocks, keys, hasBossKey) : null;
        var opened = travel is { } incoming
            ? EntryShutterPlacement.OpenOnArrival(tiles, setup.EntryShutters, incoming, landing) : null;
        var gates = setup.EnemyGates is { Count: > 0 } placements
            ? new EnemyGateShutters(tiles, placements, travel, landing) : null;
        var triggers = setup.TriggerGates is { Count: > 0 } triggerPlacements
            ? new TriggerShutters(tiles, triggerPlacements) : null;
        return new(tiles, locks, gates, triggers, setup.EnemyCountIsPartial, opened);
    }
}

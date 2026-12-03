using Oracle.Core;

internal static class SmallKeyDoorChecks
{
    internal static void Verify(string directory)
    {
        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
        using var entryPack = Open("ages.orad");
        var entries = RoomEntryCatalog.Read(entryPack, Game.Ages);
        using var layouts = Open("ages.orly");
        var layout = LayoutPack.Read(layouts, Game.Ages);
        var source = entries.PastMakuInterior(0x0a);
        var west = entries.PastMakuInterior(9);
        var placement = entries.SmallKeyDoorsIn(layout.Get(source.Layout)).Single();
        Require(placement is { Tile: 0x50, Kind: { Closed: 0x73, Edge: ScreenEdge.Left, Open: 0xa0 } } &&
            entries.EntryShuttersIn(layout.Get(west.Layout)).Any(shutter => shutter is { Tile: 0x5e, Edge: ScreenEdge.Right, Open: 0xa0 }),
            "The original west lock and opposite entry shutter did not import.");
        using var collisionPack = Open("ages-collision-15.orcl");
        var collision = RoomCollision.Read(collisionPack, Game.Ages, source);
        var inventory = new DungeonKeys();
        var unlocks = new DungeonUnlocks(entries.MakuRoadFloor(past: true));
        var doors = new SmallKeyDoors(new RoomTileState(collision), 10, 13, [placement], unlocks, inventory);
        var link = new WalkingPosition(0x1400, 0x5200);

        void Push() => doors.Tick(link, link, 24, 3, 0x0c, reservedFree: true);
        inventory.Grant(0);
        for (var tick = 0; tick < 11; tick++)
            Push();
        Require(doors.MetatileAt(0x50) == 0x73 && doors.CollisionAt(0x50) == 15 &&
            unlocks.Edges(10) == 0 && inventory.Count(0) == 1, "A foreign dungeon's key opened this door.");
        inventory.Grant(13);
        for (var tick = 0; tick < 9; tick++)
            Push();
        doors.Tick(link, link, 0xff, 3, 0x0c, reservedFree: true);
        Require(doors.Pressure == 20 && inventory.Count(13) == 1, "Released input left pressure latched.");
        for (var tick = 0; tick < 11; tick++)
            Push();
        Require(unlocks.Edges(10) == 8 && unlocks.Edges(9) == 2 && inventory.Count(13) == 0 &&
            doors.MetatileAt(0x50) == 0x73 && doors.CollisionAt(0x50) == 15 && doors.KeySprite?.Height == -4,
            "The key spend did not set both room flags before the controller ran.");
        Push();
        Require(doors.MetatileAt(0x50) == 0xa0 && doors.CollisionAt(0x50) == 15,
            "The open metatile must appear before collision changes.");
        for (var tick = 0; tick < 6; tick++)
            Push();
        Require(doors.CollisionAt(0x50) == 0, "The original six-update collision gate did not settle.");
        var revisit = new SmallKeyDoors(new RoomTileState(collision), 10, 13, [placement], unlocks, inventory);
        Require(revisit.MetatileAt(0x50) == 0xa0 && revisit.CollisionAt(0x50) == 0 && revisit.KeySprite is null,
            "The unlocked door reset or replayed its key effect during re-entry.");
    }

    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidOperationException(problem);
    }
}

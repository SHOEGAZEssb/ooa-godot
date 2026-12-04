using Oracle.Core;
using System.Security.Cryptography;

internal static class NorthChamberChecks
{
    internal static void Verify(string directory)
    {
        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
        using var entryPack = Open("ages.orad");
        var entries = RoomEntryCatalog.Read(entryPack, Game.Ages);
        var room = entries.PastMakuInterior(6);
        using var objectPack = Open("ages.orob");
        var objects = RoomObjectCatalog.Read(objectPack, Game.Ages);
        if (entries.MakuRoadFloor(past: true).Neighbor(9, ScreenEdge.Up) != 6 ||
            !objects.FixedEnemies(4, 6, 0x31, 0).SequenceEqual([new(6, 0, 0x31, 0, 0x68, 0x68), new(6, 0, 0x31, 0, 0x68, 0x98)]))
            throw new InvalidDataException("Ages north chamber layout or original actor placement changed.");
        using var backgroundBytes = Open("ages-bg-18.orbg");
        var pixels = RoomBackground.Read(backgroundBytes, Game.Ages, room).RenderRgb();
        if (Convert.ToHexString(SHA256.HashData(pixels)).ToLowerInvariant() !=
            "976eb99e2d7bdbb77e9ad6d4b2cf81310de2bade5d12b9561208618c350f5060")
            throw new InvalidDataException("The north room entry background differs from the original CGB.");
        using var collisionBytes = Open("ages-collision-18.orcl");
        var roomCollision = RoomCollision.Read(collisionBytes, Game.Ages, room);
        using var shutterPack = Open("ages.ores");
        var shutterRules = DungeonShutterRules.Read(shutterPack);
        var gates = new EnemyGateShutters(roomCollision, shutterRules.In(new(4, 6), objects.Select(4, 6)), ScreenEdge.Up, new(0x7800, 0xa600));
        if (gates.MetatileAt(0xa7) != 0xa0 || gates.Collisions[0xa7] != 0 ||
            gates.MetatileAt(0x8e) != 0x79 || gates.Collisions[0x8e] != 15)
            throw new InvalidDataException("The native entrance must open only the south shutter.");
    }
}

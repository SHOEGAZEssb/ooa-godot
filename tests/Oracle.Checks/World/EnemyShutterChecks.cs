using Oracle.Core;
using System.Security.Cryptography;

internal static class EnemyShutterChecks
{
    internal static void Verify(string directory)
    {
        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
        using var entryPack = Open("ages.orad");
        var entries = RoomEntryCatalog.Read(entryPack, Game.Ages);
        var room = entries.PastMakuInterior(0x0b);
        Require(entries.EnemyDropProbability(0x32) == 0x6cc68f81ccaae3b2ul &&
            entries.EnemyDropProbability(0x43) == 0xd2b2998824495049ul,
            "The original Keese and Gel drop-roll masks differ.");
        var placements = entries.EnemyShuttersIn(room.Layout.Index).ToArray();
        Require(placements.SequenceEqual(new ShutterPlacement[]
        {
            new(0x0b, 7, ScreenEdge.Up, 0x78, 0xa0, 10, 8),
            new(0x0b, 0x50, ScreenEdge.Left, 0x7b, 0xa0, 8, 10),
        }), "Original enemy gate data differs.");

        using var collisionPack = Open($"ages-collision-{room.Variant}.orcl");
        var collision = RoomCollision.Read(collisionPack, Game.Ages, room);
        var roomDoors = new EnemyGateShutters(collision, placements);
        WalkingPosition? respawn = new WalkingPosition(0x0900, 0x5200);
        for (var tick = 1; tick <= 57; tick++)
        {
            var x = 9 + Math.Min(tick, 31);
            respawn = roomDoors.Tick(new WalkingPosition((ushort)(x << 8), 0x5200), respawn, tick >= 40 ? 0 : 3);
            Require(respawn == (tick < 16 ? new WalkingPosition(0x0900, 0x5200) : new WalkingPosition(0x1800, 0x5800)),
                $"The native entered-door checkpoint differs at update {tick}.");
            Require(roomDoors.MetatileAt(0x50) == (tick is >= 25 and < 51 ? 0x7b : 0xa0) &&
                roomDoors.Collisions[0x50] == (tick is >= 25 and < 57 ? 15 : 0) &&
                roomDoors.MetatileAt(7) == (tick < 51 ? 0x78 : 0xa0) &&
                roomDoors.Collisions[7] == (tick < 57 ? 15 : 0),
                $"The native gate tiles or solidity differ at update {tick}.");
        }
        Require(roomDoors.AllPassable && entries.MakuRoadFloor(true).Neighbor(room.Layout.Index, ScreenEdge.Up) == 8,
            "The original clear state or north neighbor differs.");

        using var art = Open("ages-dungeon-shutters.orsh");
        var patches = ShutterArtwork.Read(art);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var (tile, pixels) in patches.OrderBy(entry => entry.Key))
        {
            hash.AppendData([tile]);
            hash.AppendData(pixels);
        }
        Require(Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant() ==
            "2cf54cc69ef9707ac4fbf707669b0e5224c71ef0dfa513dbeb7d2e0a5bf61a9f", "Original shutter metatile pixels differ.");
    }

    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidOperationException(problem);
    }
}

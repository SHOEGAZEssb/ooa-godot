using Oracle.Core;
using System.Security.Cryptography;

internal static class RoomObjectChecks
{
    internal static void Verify(string directory)
    {
        foreach (var (game, digest, records) in new[]
        {
            (Game.Ages, "11ee8ff915bc3fbdc006a482f9ea88d1d0c3812e09e0da70512c5b6300cca406", 3869),
            (Game.Seasons, "bd990441929bf31c9dc63e4a1d17ed1459c2a3cb0e62ccb858d8ac090e772870", 4329),
        })
        {
            var bytes = File.ReadAllBytes(Path.Combine(directory, $"{game.ToString().ToLowerInvariant()}.orob"));
            var pack = RoomObjectCatalog.Read(new MemoryStream(bytes), game);
            var count = 0;
            for (byte group = 0; group < 8; group++)
            for (var index = 0; index < 256; index++)
                count += pack.Records(group, (byte)index).Length;
            Require(count == records, $"Wrong {game} object count: {count}.");
            Require(Convert.ToHexString(SHA256.HashData(bytes)).Equals(digest, StringComparison.OrdinalIgnoreCase),
                $"Wrong complete {game} object catalog digest.");
            using var roundTrip = new MemoryStream();
            pack.Write(roundTrip);
            Require(roundTrip.ToArray().SequenceEqual(bytes), $"{game} object catalog round trip changes data.");

            if (game != Game.Seasons)
                continue;
            Require(pack.Select(4, 4, includePointers: false).Single() is
                { Kind: RoomObjectKind.PositionedInteraction, Id: 0x12, X: 0x78, Y: 0x88 }, "Missing dungeon title record.");
            for (byte mode = 0; mode < 3; mode++)
                Require(pack.Select(0, 0x1b, mode).Select(record => record.Id).SequenceEqual(new byte[] { 0x20, 0x24 }),
                    "Seasons modes 0–2 must keep the original enemy pair.");
            Require(pack.Select(0, 0x1b, 3).Single().Id == 0x4a, "The alternate Seasons mode must swap enemy producers.");
            Require(pack.Select(4, 0x53).Any(record => record.Id == 0x7a) &&
                !pack.Select(4, 0x53, afterEvent: true).Any(record => record.Id == 0x7a), "The pre-event pointer did not gate the enemy.");
            Require(!pack.Select(0, 0x98).Any(record => record.Id == 9) &&
                pack.Select(0, 0x98, afterEvent: true).Any(record => record.Id == 9), "The post-event pointer did not gate the enemy.");
            Require(pack.Records(1, 0x18).SequenceEqual(pack.Records(3, 0x18)), "Seasonal alias changed object ordering.");
            Require(pack.Select(4, 0x52).Count(record => record.Kind == RoomObjectKind.RandomEnemy) == 2,
                "The native no-op aliases must not produce phantom enemies.");
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidDataException(message);
    }
}

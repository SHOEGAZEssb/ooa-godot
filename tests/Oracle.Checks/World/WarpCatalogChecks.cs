using Oracle.Core;
using System.Security.Cryptography;

internal static class WarpCatalogChecks
{
    internal static void Verify(string directory)
    {
        foreach (var (game, sourceCount, destinationCount, packHash, nativeHash, arrivalHash) in new[]
        {
            (Game.Ages, 588, 529, "540fe010ff502bcbee8249248dca9ea3f18559a3f0a08c7d70b1f7ade13c4d5e",
                "45485ebec0432477f8c30a8c7fd7dc0486cbc3b54b1010599618446af9fb18d6",
                "01c67e08a0cf9828cd6abdfe12f5efa42472eb347eabce61fdaff996f1508002"),
            (Game.Seasons, 614, 595, "32622f63c716f41053c3af83f89cae9d56aa656237598eb683477f13f28a4b28",
                "9da633404a2f297619dcb5190ddbeca52cbc2757820b1cf7eab61531f18bb618",
                "c91ea84303950c1f3c54c3797debb409fff7b86befd8010344f441c128b39298"),
        })
        {
            var bytes = File.ReadAllBytes(Path.Combine(directory, $"{game.ToString().ToLowerInvariant()}.orwp"));
            var catalog = WarpCatalog.Read(new MemoryStream(bytes), game);
            Require(catalog.SourceCount == sourceCount && catalog.DestinationCount == destinationCount &&
                Hash(bytes) == packHash, $"{game}: compiled warp catalog differs.");
            using var roundTrip = new MemoryStream();
            catalog.Write(roundTrip);
            Require(roundTrip.ToArray().SequenceEqual(bytes), $"{game}: warp catalog changes on round trip.");
            using var nativeOrder = new MemoryStream();
            ReadOnlySpan<byte> tiles = [0x21, 0x54, 0xad];
            ReadOnlySpan<ScreenEdge> edges = [ScreenEdge.Up, ScreenEdge.Down];
            ReadOnlySpan<byte> xPositions = [0, 255];
            for (byte group = 0; group < 8; group++)
            for (var room = 0; room < 256; room++)
            {
                foreach (var tile in tiles)
                    Record(catalog.FindTile(group, (byte)room, tile)?.Request);
                foreach (var direction in edges)
                foreach (var x in xPositions)
                    Record(catalog.FindEdge(group, (byte)room, direction, x));
            }
            Require(Hash(nativeOrder.ToArray()) == nativeHash, $"{game}: explicit warp selection differs from the native routine.");
            using var arrivals = new MemoryStream();
            for (byte group = 0; group < 8; group++)
            for (var index = 0; index < 256; index++)
            {
                if (catalog.Resolve(new WarpRequest(group, (byte)index, 4)) is not { } arrival)
                    break;
                // The native application routine forcibly sets the high bit.
                arrivals.Write([arrival.Room, arrival.Tile, (byte)(arrival.Transition & 0x7f)]);
            }
            Require(arrivals.Length == destinationCount * 3 && Hash(arrivals.ToArray()) == arrivalHash,
                $"{game}: destination resolution differs from the original application routine.");

            if (game == Game.Seasons)
            {
                var cave = catalog.FindTile(0, 0xd4, 0x54);
                Require(cave is { TileSpecific: true, UsedDefault: false, Request: { Group: 4, Index: 0, Transition: 4 } } &&
                    catalog.Resolve(cave.Value.Request) is { Room: 4, Tile: 0xff, Kind: 3, Parameter: 9 },
                    "The standard cave doorway did not resolve to Hero’s Cave.");
                Require(catalog.FindTile(0, 0xd4, 0x57)?.Request.Index == 1 &&
                    catalog.FindTile(0, 0xd4, 0x55) is { UsedDefault: true, Selector: 0x54 },
                    "The neighbor or native default of the cave doorway was lost.");
                Require(catalog.Resolve(new WarpRequest(2, 0, 8), seasonsGroup2Offset: 1) ==
                    catalog.Resolve(new WarpRequest(2, 1, 8)), "Seasons group-two warp variant did not offset its index.");
            }
            else
            {
                Require(catalog.FindTile(0, 0xfe, 0x11) is null && catalog.FindEdge(0, 0x38, ScreenEdge.Right, 90) is null,
                    "No-match Ages fallback and horizontal scroll must remain outside the explicit catalog.");
                Require(catalog.FindEdge(0, 0x38, ScreenEdge.Down, 0x57) == new WarpRequest(0, 6, 0x43) &&
                    catalog.FindEdge(0, 0x38, ScreenEdge.Down, 0x58) == new WarpRequest(0, 6, 0x43),
                    "Ages Maku passage edge lost a quadrant or direction bit.");
            }

            void Record(WarpRequest? warp)
            {
                if (warp is { } emitted)
                    nativeOrder.Write([emitted.Group, emitted.Index, emitted.Transition]);
                else
                    nativeOrder.Write([0xff, 0xff, 0xff]);
            }
        }
    }

    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidDataException(message);
    }
}

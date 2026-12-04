using System.Security.Cryptography;
using Oracle.Core;

internal static class FlipperChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, 0x56, 0x32, "23435f8dae1c80ed67306636f8a4e1f4be94ed579a78eaffc328783fdbc750fc",
            "837c2ff6798d7fad605dd8f9cbba306f02861bf31e2cd0b438e65da012bf3d5a");
        Verify(Game.Seasons, 0x2c, 0x35, "31057f132315bd9e247a57b7d582681de338a5464dc6c628a2144a681f4d71dc",
            "b73460ac0a4c9acb038a148fb571b7698c1f7d514a61418876ff1941c8ea76c8");

        void Verify(Game game, byte index, byte start, string continuous, string paused)
        {
            var name = game.ToString().ToLowerInvariant();
            var address = new LayoutAddress(0, index);
            using var tilePack = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tilePack, game);
            var choice = game == Game.Ages ? tilesets.AgesRoom(0, index) : tilesets.SeasonsRoom(0, index, Season.Spring);
            using var layoutBytes = Open("orly");
            var layout = LayoutPack.Read(layoutBytes, game).Get(choice.Layout);
            using var propBytes = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var (collisions, terrain) = MetatileProperties.Read(propBytes, game, choice).Compose(layout, false);
            var ground = new LogicalRoomGround(address, choice.Tileset, collisions, terrain);
            using var walkBytes = Open("orwk");
            var walking = GroundWalking.Read(walkBytes, game);
            using var edgesBytes = Open("orst");
            var edges = OverworldEdges.Read(edgesBytes, game);
            using var warpBytes = Open("orwp");
            var warps = WarpCatalog.Read(warpBytes, game);
            using var swimBytes = Open("orfi");
            var swim = FlipperMotion.Read(swimBytes, game);
            Run(false, continuous);
            Run(true, paused);

            void Run(bool interrupted, string expected)
            {
                var walk = new LogicalRoomWalk(walking, edges, warps, _ => null, ground, RoomTileState.CellCenter(start));
                walk.EnableGroundEffects(initialFacing: 1);
                walk.EnableFlipperMotion(swim);
                walk.GrantFlippers();
                using var buffer = new MemoryStream();
                using var writer = new BinaryWriter(buffer);
                for (var tick = 1; tick <= 110; tick++)
                {
                    var move = interrupted ? tick is <= 31 or >= 53 and <= 105 : tick <= 83;
                    walk.Tick(move ? DPad.Right : DPad.None);
                    writer.Write((byte)walk.Swimming);
                    writer.Write(walk.Position.Y);
                    writer.Write(walk.Position.X);
                }
                var hash = Convert.ToHexString(SHA256.HashData(buffer.ToArray())).ToLowerInvariant();
                if (hash != expected)
                    throw new InvalidDataException($"Native {game} {address} flipper trace differs, interrupted={interrupted}: {hash}.");
            }

            Stream Open(string extension, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + extension));
        }
    }
}

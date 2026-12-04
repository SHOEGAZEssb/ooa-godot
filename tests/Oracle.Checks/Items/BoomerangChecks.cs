using System.Security.Cryptography;
using Oracle.Core;

internal static class BoomerangChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, 0x11,
            "eedb110aee6ab42667e8cce1634fe3d953ca0e94267bfa4742f43ef71fa1be2f",
            "0b28d3a3d78c3a15747419198b42782a3fbc27a7b5c634ea2aa54ccab8e5df21");
        Verify(Game.Seasons, 0x53,
            "968c078189655771fa30338d56f7fa41d21f4e2bc451d10302a13f9be30fe63f",
            "251949e0e5791438468355e88bb9e743dd66553d3a99d98413e939b7346b9c66");

        void Verify(Game game, byte start, string outward, string wall)
        {
            var name = game.ToString().ToLowerInvariant();
            var address = new LayoutAddress(0, 0x10);
            using var tilePack = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tilePack, game);
            var choice = game == Game.Ages ? tilesets.AgesRoom(0, 0x10) : tilesets.SeasonsRoom(0, 0x10, Season.Spring);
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
            using var motionBytes = Open("orfl");
            var motion = ActorMotion.Read(motionBytes, game);
            using var rangedBytes = Open("orer");
            var itemTerrain = RangedEmberRules.Read(rangedBytes, game).Terrain;
            using var rulesBytes = Open("orbm");
            var rules = BoomerangRules.Read(rulesBytes, game);
            var room = new RoomMetatileMap(layout, choice.CollisionIndex);

            foreach (var (facing, updates, expected) in new[] { (1, 85, outward), (3, 17, wall) })
            {
                var walk = new LogicalRoomWalk(walking, edges, warps, _ => null, ground, RoomTileState.CellCenter(start));
                walk.EnableGroundEffects(initialFacing: facing);
                walk.EnableBoomerang(rules, motion, itemTerrain, _ => room);
                walk.Inventory.Grant(InventoryItem.Boomerang, 1);
                using var buffer = new MemoryStream();
                using var writer = new BinaryWriter(buffer);
                for (var tick = 1; tick <= updates; tick++)
                {
                    walk.Tick(DPad.None, tick == 1 ? ItemButtons.B : ItemButtons.None);
                    var item = walk.Boomerang;
                    writer.Write(item?.State ?? 0);
                    writer.Write((byte)(item?.Remaining ?? 0));
                    writer.Write((byte)(item?.Angle ?? 0));
                    writer.Write(item?.Position.Y ?? 0);
                    writer.Write(item?.Position.X ?? 0);
                }
                var hash = Convert.ToHexString(SHA256.HashData(buffer.ToArray())).ToLowerInvariant();
                if (hash != expected)
                    throw new InvalidDataException($"Native {game} {address} Level 1 boomerang trace differs (facing {facing}): {hash}.");
            }

            Stream Open(string extension, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + extension));
        }
    }
}

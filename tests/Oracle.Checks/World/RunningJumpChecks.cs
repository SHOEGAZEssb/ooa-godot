using System.Security.Cryptography;
using Oracle.Core;

internal static class RunningJumpChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, 0x12, 0x95, "6bbe8f8a219eb828fbd84c83c60f772e11c087c42d8d2d940fa3aef8eabd8e98");
        Verify(Game.Seasons, 0x2b, 0x63, "b92f188ef574d23738c2b54315b8f03f6efc272bd06bf18a57241eacfed22851");

        void Verify(Game game, byte index, byte start, string expected)
        {
            var name = game.ToString().ToLowerInvariant();
            var address = new LayoutAddress(4, index);
            using var tilePack = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tilePack, game);
            var choice = game == Game.Ages ? tilesets.AgesRoom(4, index) : tilesets.SeasonsRoom(4, index, Season.Spring);
            using var layoutBytes = Open("orly");
            var layout = LayoutPack.Read(layoutBytes, game).Get(choice.Layout);
            using var propBytes = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var (collisions, terrain) = MetatileProperties.Read(propBytes, game, choice).Compose(layout, true);
            var ground = new LogicalRoomGround(address, choice.Tileset, collisions, terrain) { DungeonIndex = choice.DungeonIndex };
            using var walkBytes = Open("orwk");
            var walking = GroundWalking.Read(walkBytes, game);
            using var edgesBytes = Open("orst");
            var edges = OverworldEdges.Read(edgesBytes, game);
            using var warpBytes = Open("orwp");
            var warps = WarpCatalog.Read(warpBytes, game);
            using var featherBytes = Open("orjm");
            var motion = FeatherMotion.Read(featherBytes, game);
            using var pegasusBytes = Open("orpg");
            var pegasus = PegasusMotion.Read(pegasusBytes, game);
            var walk = CreateWalk();
            using var buffer = new MemoryStream();
            using var writer = new BinaryWriter(buffer);
            for (var tick = 1; tick <= 62; tick++)
            {
                walk.Tick(tick is >= 2 and <= 36 ? DPad.Right : DPad.None, tick switch
                {
                    1 => ItemButtons.B,
                    2 => ItemButtons.A,
                    _ => ItemButtons.None,
                });
                writer.Write((byte)(walk.FeatherFrame.HasValue ? 2 : 0));
                writer.Write(walk.Position.Y);
                writer.Write(walk.Position.X);
                writer.Write(walk.FeatherElevation);
            }
            var hash = Convert.ToHexString(SHA256.HashData(buffer.ToArray())).ToLowerInvariant();
            if (hash != expected || walk.Vitality.Health != 12 || terrain.Types[start + 1] != 1 || terrain.Types[start + 2] != 1)
                throw new InvalidDataException($"Native {game} {address} running jump trace differs: {hash}.");

            var plain = CreateWalk();
            for (var tick = 1; tick <= 36; tick++)
                plain.Tick(tick > 1 ? DPad.Right : DPad.None, tick == 2 ? ItemButtons.A : ItemButtons.None);
            if ((plain.Position.X >> 12) >= (start & 15) + 3 || terrain.Types[RoomTerrain.TileUnder(plain.Position)] != 1)
                throw new InvalidDataException($"Native {game} {address} unboosted jump should not clear the gap.");

            LogicalRoomWalk CreateWalk()
            {
                var result = new LogicalRoomWalk(walking, edges, warps, _ => null, ground, RoomTileState.CellCenter(start));
                result.EnableGroundEffects(initialFacing: 1);
                result.EnableFeatherMotion(motion);
                result.EnablePegasusMotion(pegasus);
                result.Inventory.Grant(InventoryItem.SeedSatchel, 1);
                result.Inventory.Grant(InventoryItem.Feather, 1);
                result.SelectSatchelSeed(SatchelSeed.Pegasus);
                result.SetPegasusSeeds(3);
                return result;
            }

            Stream Open(string extension, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + extension));
        }
    }
}

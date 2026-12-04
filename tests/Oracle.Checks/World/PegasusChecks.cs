using System.Security.Cryptography;
using Oracle.Core;

internal static class PegasusChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, 0x11, "cc727b9e1af95985600cdbbd98ef1d0f14d53b251584bf3e0100b5b7794063d3");
        Verify(Game.Seasons, 0x53, "fa58b4b9be84405296667402a15b553917eaf9572cc4aefe955974a204682758");

        void Verify(Game game, byte start, string expected)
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
            using var pegasusBytes = Open("orpg");
            var motion = PegasusMotion.Read(pegasusBytes, game);
            var walk = new LogicalRoomWalk(walking, edges, warps, _ => null, ground, RoomTileState.CellCenter(start));
            walk.EnableGroundEffects(initialFacing: 1);
            walk.EnablePegasusMotion(motion);
            walk.Inventory.Grant(InventoryItem.SeedSatchel, 1);
            walk.SelectSatchelSeed(SatchelSeed.Pegasus);
            walk.SetPegasusSeeds(3);
            using var buffer = new MemoryStream();
            using var writer = new BinaryWriter(buffer);
            for (var tick = 1; tick <= 490; tick++)
            {
                walk.Tick(tick is <= 17 or >= 476 and <= 485 ? DPad.Right : DPad.None,
                    tick is 1 or 9 ? ItemButtons.B : ItemButtons.None);
                writer.Write((ushort)walk.PegasusTime);
                writer.Write((byte)walk.PegasusSeeds);
                writer.Write(walk.Position.Y);
                writer.Write(walk.Position.X);
            }
            var hash = Convert.ToHexString(SHA256.HashData(buffer.ToArray())).ToLowerInvariant();
            if (hash != expected)
                throw new InvalidDataException($"Native {game} {address} Pegasus trace differs: {hash}.");

            Stream Open(string extension, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + extension));
        }
    }
}

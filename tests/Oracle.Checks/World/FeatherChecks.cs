using System.Security.Cryptography;
using Oracle.Core;

internal static class FeatherChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, 0x12, 0x71, "4fd53e1a3d4f226c0e6a5a8b4feb6299c2034b539e76b93a808881c48ea7a873");
        Verify(Game.Seasons, 0x02, 0x25, "eebf52dc2ad47666377a7003213474e6483c697928eefb1f12a31eedfb77c3d1");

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
            var walk = new LogicalRoomWalk(walking, edges, warps, _ => null, ground, RoomTileState.CellCenter(start));
            walk.EnableGroundEffects(initialFacing: 1);
            walk.EnableFeatherMotion(motion);
            walk.Inventory.Grant(InventoryItem.Feather, 1);
            using var buffer = new MemoryStream();
            using var writer = new BinaryWriter(buffer);
            for (var tick = 1; tick <= 62; tick++)
            {
                walk.Tick(tick <= 36 ? DPad.Right : DPad.None, tick == 1 ? ItemButtons.B : ItemButtons.None);
                writer.Write((byte)(walk.FeatherFrame.HasValue ? 2 : 0));
                writer.Write(walk.Position.Y);
                writer.Write(walk.Position.X);
                writer.Write(walk.FeatherElevation);
            }
            var hash = Convert.ToHexString(SHA256.HashData(buffer.ToArray())).ToLowerInvariant();
            if (hash != expected || walk.Vitality.Health != 12 || terrain.Types[start + 1] != 1)
                throw new InvalidDataException($"Native {game} {address} Roc's Feather trace differs: {hash}.");

            var noJump = new LogicalRoomWalk(walking, edges, warps, _ => null, ground, RoomTileState.CellCenter(start));
            noJump.EnableGroundEffects(initialFacing: 1);
            noJump.EnableFeatherMotion(motion);
            noJump.Inventory.Grant(InventoryItem.Feather, 1);
            for (var tick = 1; tick <= 30; tick++)
                noJump.Tick(DPad.Right);
            if (noJump.Pit?.Phase != PitPhase.Falling || (noJump.Position.X >> 12) != (start & 15) + 1)
                throw new InvalidDataException($"Native {game} {address} must still fall in the pit without pressing the Feather button.");

            Stream Open(string extension, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + extension));
        }
    }
}

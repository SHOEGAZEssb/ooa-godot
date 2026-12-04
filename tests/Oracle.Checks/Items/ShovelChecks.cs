using System.Security.Cryptography;
using Oracle.Core;

internal static class ShovelChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, 0xa3, 0x34, 0xbf, "5e46dac228a9511b3d72647e8cf58324a69383a82fb8c952092b56aeca410dd0");
        Verify(Game.Seasons, 0xc9, 0x22, 0x0e, "a2aad332b535066261f26640819a8482a71c08bff6ba7c7614891c08c03c2bd0");

        void Verify(Game game, byte index, byte target, byte baseTile, string expected)
        {
            var name = game.ToString().ToLowerInvariant();
            var address = new LayoutAddress(0, index);
            using var tilePack = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tilePack, game);
            var choice = game == Game.Ages ? tilesets.AgesRoom(0, index) : tilesets.SeasonsRoom(0, index, Season.Spring);
            using var layoutBytes = Open("orly");
            var layout = LayoutPack.Read(layoutBytes, game).Get(choice.Layout);
            using var metatileBytes = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var properties = MetatileProperties.Read(metatileBytes, game, choice);
            var (collision, terrain) = properties.Compose(layout, false);
            var ground = new LogicalRoomGround(address, choice.Tileset, collision, terrain);
            using var walkingBytes = Open("orwk");
            var walking = GroundWalking.Read(walkingBytes, game);
            using var edgeBytes = Open("orst");
            var edges = OverworldEdges.Read(edgeBytes, game);
            using var warpBytes = Open("orwp");
            var warps = WarpCatalog.Read(warpBytes, game);
            using var tileRuleBytes = Open("orbk");
            var tileRules = BreakableTiles.Read(tileRuleBytes, game);
            using var shovelRuleBytes = Open("orsj");
            var shovel = ShovelRules.Read(shovelRuleBytes, game);

            var start = RoomTileState.CellCenter(target);
            start = start with { Y = (ushort)(start.Y + 0x0a00) };
            var walk = new LogicalRoomWalk(walking, edges, warps, _ => null, ground, start);
            walk.EnableGroundEffects(initialFacing: 0);
            walk.EnableShovel(shovel, tileRules, _ => new(layout, choice.CollisionIndex, properties));
            walk.Inventory.Grant(InventoryItem.Shovel, 1);
            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            for (var tick = 1; tick <= 48; tick++)
            {
                walk.Tick(DPad.None, tick is 1 or 25 ? ItemButtons.B : ItemButtons.None);
                writer.Write(walk.ShovelFrame is not null);
                writer.Write(walk.ChangedTiles.GetValueOrDefault(target, baseTile));
                writer.Write(walk.Collisions[target]);
                writer.Write(walk.ShovelDirt is not null);
                writer.Write(walk.Position.Y);
                writer.Write(walk.Position.X);
            }
            var hash = Convert.ToHexString(SHA256.HashData(trace.ToArray())).ToLowerInvariant();
            if (hash != expected)
                throw new InvalidDataException($"Native {game} {address} shovel trace differs: {hash}.");

            Stream Open(string extension, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + extension));
        }
    }
}

using System.Security.Cryptography;
using Oracle.Core;

internal static class BraceletPotChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, 0x15, 0x59, "fac2b8388256fc525018b8fa745b43d111b41c9f78526b1e66dda2b69999c77c");
        Verify(Game.Seasons, 0x28, 0x6c, "b094cf770045aabd92176bf650e4d148babf64be33f48ada03cc1f750a46698c");

        void Verify(Game game, byte index, byte target, string expected)
        {
            var name = game.ToString().ToLowerInvariant();
            var address = new LayoutAddress(4, index);
            using var tilePack = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tilePack, game);
            var choice = game == Game.Ages ? tilesets.AgesRoom(4, index) : tilesets.SeasonsRoom(4, index, Season.Spring);
            using var layoutBytes = Open("orly");
            var layout = LayoutPack.Read(layoutBytes, game).Get(choice.Layout);
            using var propertyBytes = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var properties = MetatileProperties.Read(propertyBytes, game, choice);
            var (collision, terrain) = properties.Compose(layout, true);
            var ground = new LogicalRoomGround(address, choice.Tileset, collision, terrain) { DungeonIndex = choice.DungeonIndex };
            using var walkingBytes = Open("orwk");
            var walking = GroundWalking.Read(walkingBytes, game);
            using var edgeBytes = Open("orst");
            var edges = OverworldEdges.Read(edgeBytes, game);
            using var warpBytes = Open("orwp");
            var warps = WarpCatalog.Read(warpBytes, game);
            using var breakableBytes = Open("orbk");
            var breakable = BreakableTiles.Read(breakableBytes, game);
            using var poseBytes = Open("orlw");
            var pose = LinkWalkSprite.Read(poseBytes, game);

            var start = RoomTileState.CellCenter(target);
            start = start with { Y = (ushort)(start.Y + 0x0a00) };
            var walk = new LogicalRoomWalk(walking, edges, warps, _ => null, ground, start);
            walk.EnableGroundEffects(initialFacing: 0);
            walk.EnableBracelet(pose, breakable, _ => new(layout, choice.CollisionIndex, properties));
            walk.Inventory.Grant(InventoryItem.Bracelet, 1);
            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            for (var tick = 1; tick <= 51; tick++)
            {
                walk.Tick(tick is >= 5 and <= 30 ? DPad.Down : DPad.None,
                    tick <= 30 || tick == 36 ? ItemButtons.B : ItemButtons.None);
                writer.Write((byte)walk.BraceletStage);
                writer.Write(walk.ChangedTiles.GetValueOrDefault(target, (byte)0x10));
                writer.Write(walk.Collisions[target]);
                writer.Write(walk.Position.Y);
                writer.Write(walk.Position.X);
                var flight = walk.ThrownStone;
                writer.Write(flight is not null);
                writer.Write(flight?.Position.Y ?? 0);
                writer.Write(flight?.Position.X ?? 0);
                writer.Write(flight?.Z ?? 0);
            }
            var hash = Convert.ToHexString(SHA256.HashData(trace.ToArray())).ToLowerInvariant();
            if (hash != expected)
                throw new InvalidDataException($"Native {game} {address} pot lift trace differs: {hash}.");

            Stream Open(string extension, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + extension));
        }
    }
}

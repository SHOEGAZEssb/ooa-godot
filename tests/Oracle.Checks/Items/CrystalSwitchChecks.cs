using System.Security.Cryptography;
using Oracle.Core;

internal static class CrystalSwitchChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, 0x2f, 0x79, 0x6c, 2, "2cd09c57842dec3159ce68eee645ed580008a9e934feb001b2bc0b54fcaa5504");
        Verify(Game.Seasons, 0x0f, 0x33, 0x74, 1, "fc04a62ebcb7b3e53dd42e8a2913f2b74c7c1d8dbf74909e1aeba329e0f83735");

        void Verify(Game game, byte index, byte cell, byte linked, byte mask, string expected)
        {
            var name = game.ToString().ToLowerInvariant();
            var address = new LayoutAddress(4, index);
            using var objects = Open("orob");
            var catalog = RoomObjectCatalog.Read(objects, game);
            using var tilePack = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tilePack, game);
            var choice = game == Game.Ages ? tilesets.AgesRoom(4, index) : tilesets.SeasonsRoom(4, index, Season.Spring);
            using var layoutBytes = Open("orly");
            var layout = LayoutPack.Read(layoutBytes, game).Get(choice.Layout);
            using var propBytes = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var metatiles = MetatileProperties.Read(propBytes, game, choice);
            var (collisions, terrain) = metatiles.Compose(layout, true);
            var ground = new LogicalRoomGround(address, choice.Tileset, collisions, terrain) { DungeonIndex = choice.DungeonIndex };
            using var walkBytes = Open("orwk");
            using var edgeBytes = Open("orst");
            using var warpBytes = Open("orwp");
            using var motionBytes = Open("orfl");
            using var rangedBytes = Open("orer");
            using var rulesBytes = Open("orbm");
            using var crystalBytes = Open("orcs");
            var origin = RoomTileState.CellCenter(cell);
            var walk = new LogicalRoomWalk(GroundWalking.Read(walkBytes, game), OverworldEdges.Read(edgeBytes, game),
                WarpCatalog.Read(warpBytes, game), _ => null, ground, origin with { X = (ushort)(origin.X - 0x1800) });
            walk.EnableGroundEffects(initialFacing: 1);
            walk.EnableBoomerang(BoomerangRules.Read(rulesBytes, game), ActorMotion.Read(motionBytes, game),
                RangedEmberRules.Read(rangedBytes, game).Terrain, _ => new(layout, choice.CollisionIndex));
            walk.EnableCrystalSwitches(CrystalSwitchRules.Read(crystalBytes, game), catalog, 0,
                _ => new(layout, choice.CollisionIndex, metatiles));
            walk.Inventory.Grant(InventoryItem.Boomerang, 1);
            using var buffer = new MemoryStream();
            using var writer = new BinaryWriter(buffer);
            for (var tick = 1; tick <= 144; tick++)
            {
                walk.Tick(DPad.None, tick is 1 or 90 ? ItemButtons.B : ItemButtons.None);
                var item = walk.Boomerang;
                var switchTile = walk.ChangedTiles.GetValueOrDefault(cell, layout.TileAt(cell & 15, cell >> 4));
                var linkedTile = walk.ChangedTiles.GetValueOrDefault(linked, layout.TileAt(linked & 15, linked >> 4));
                if (walk.CrystalSwitchBits != (tick is >= 11 and < 100 ? mask : 0) ||
                    switchTile != (tick is >= 11 and < 100 ? 11 : 10) ||
                    linkedTile != (tick is >= 12 and < 101 ? 0x5a : 0x5c))
                    throw new InvalidDataException($"{game} {address} switch replay differs on tick {tick}: bits={walk.CrystalSwitchBits}, switch={switchTile:x2}, linked={linkedTile:x2}.");
                writer.Write(walk.CrystalSwitchBits);
                writer.Write(switchTile);
                writer.Write(linkedTile);
                writer.Write(item?.State ?? 0);
                writer.Write((byte)(item?.Remaining ?? 0));
                writer.Write((byte)(item?.Angle ?? 0));
                writer.Write(item?.Position.Y ?? 0);
                writer.Write(item?.Position.X ?? 0);
            }
            var hash = Convert.ToHexString(SHA256.HashData(buffer.ToArray())).ToLowerInvariant();
            if (hash != expected)
                throw new InvalidDataException($"{game} {address} switch trace differs: {hash}.");

            Stream Open(string extension, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + extension));
        }
    }
}

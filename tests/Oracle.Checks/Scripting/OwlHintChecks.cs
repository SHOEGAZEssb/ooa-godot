using System.Security.Cryptography;
using Oracle.Core;

internal static class OwlHintChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, new(4, 0x37), 0x22, 0x3907, "161ed651269313b14bb840eb8d1fedb003c9f222c1ca0bf29ea43823177b9db7");
        Verify(Game.Seasons, new(4, 0x3e), 0x57, 0x3918, "bba4759ccd583ea62da71761cfad1496a89b69bf90aa3d13f6f6dd3d1e4d79ab");

        void Verify(Game game, LayoutAddress address, byte tile, ushort hint, string digest)
        {
            var name = game.ToString().ToLowerInvariant();
            using var objects = Open("orob");
            var actors = RoomObjectCatalog.Read(objects, game);
            using var tileBytes = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tileBytes, game);
            var choice = game == Game.Ages ? tilesets.AgesRoom(address.Group, address.Index)
                : tilesets.SeasonsRoom(address.Group, address.Index, Season.Spring);
            using var layoutBytes = Open("orly");
            var layout = LayoutPack.Read(layoutBytes, game).Get(choice.Layout);
            using var propBytes = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var (collisions, terrain) = MetatileProperties.Read(propBytes, game, choice).Compose(layout, true);
            using var walkBytes = Open("orwk");
            using var edgeBytes = Open("orst");
            using var warpBytes = Open("orwp");
            using var rules = Open("oret");
            using var motion = Open("orfl");
            using var text = Open("ordg", $"-text-{hint:x4}");
            var ground = new LogicalRoomGround(address, choice.Tileset, collisions, terrain) { DungeonIndex = choice.DungeonIndex };
            var spawn = RoomTileState.CellCenter(tile + 0x20);
            var walk = new LogicalRoomWalk(GroundWalking.Read(walkBytes, game), OverworldEdges.Read(edgeBytes, game),
                WarpCatalog.Read(warpBytes, game), _ => null, ground, spawn);
            walk.EnableGroundEffects(initialFacing: 0);
            var box = NativeTextbox.Read(text, (byte)hint);
            var random = new OracleRandom(0x5070);
            walk.EnableOwlHints(room => actors.Select(room.Address.Group, room.Address.Index), id => id == hint ? box : null,
                EmberSeedRules.Read(rules, game), ActorMotion.Read(motion, game), random);
            walk.Inventory.Grant(InventoryItem.SeedSatchel, 1);
            walk.SelectSatchelSeed(SatchelSeed.Mystery);
            walk.SetMysterySeeds(2);
            var owl = walk.Owls.Single();
            var backgroundTile = layout.TileAt(tile & 15, tile >> 4);
            Check(owl.Hint == hint && backgroundTile == 0xa0 && !walk.ChangedTiles.ContainsKey(tile) &&
                walk.MetatileAt(tile, backgroundTile) == 0, "owl collision tile replaced the visible native pedestal");
            var tileState = new RoomTileState(collisions);
            tileState.ReplaceLogical(tile, 0, 15);
            Check(tileState.Collisions[tile] == 15 && tileState.Revision == 0, "logical override redrew the tile");
            tileState.Replace(tile, 0xf1, 0);
            Check(tileState.MetatileOr(tile, backgroundTile) == 0xf1 && tileState.ChangedTiles[tile] == 0xf1,
                "a later explicit tile redraw did not replace the logical override");
            for (var tick = 0; tick < 16; tick++)
                walk.Tick(DPad.Up);
            Check(walk.Position == RoomTileState.CellCenter(tile + 0x10) && walk.OwlText is null, "normal approach differs");

            using var buffer = new MemoryStream();
            using var trace = new BinaryWriter(buffer);
            for (var tick = 1; tick <= 61; tick++)
            {
                walk.Tick(DPad.None, tick == 1 ? ItemButtons.B : ItemButtons.None);
                trace.Write(owl.State);
                trace.Write(owl.Remaining);
                var seed = walk.ThrownMysterySeed;
                trace.Write(seed?.State ?? 0);
                trace.Write(seed?.Position.Y ?? 0);
                trace.Write(seed?.Position.X ?? 0);
                trace.Write(seed?.Z ?? 0);
                trace.Write((byte)walk.MysterySeeds);
                Check(walk.MysterySeeds == 1, $"mystery seed count differs on update {tick}");
                Check(walk.OwlTextLine == (tick == 61 ? hint : null), $"hint opened at the wrong update: {tick}");
            }
            var hash = Convert.ToHexString(SHA256.HashData(buffer.ToArray())).ToLowerInvariant();
            Check(hash == digest, $"native owl and seed trace differs: {hash}");
            Check(walk.ControlsLocked, "hint did not lock control");

            void Check(bool success, string failure)
            {
                if (!success)
                    throw new InvalidDataException($"{game} {address}: {failure}");
            }

            Stream Open(string suffix, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + suffix));
        }
    }
}

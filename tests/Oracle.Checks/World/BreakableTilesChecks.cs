using System.Security.Cryptography;
using Oracle.Core;

internal static class BreakableTilesChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, "AB0EAAFFAB8970A8AEED7A57160E2E5245578E160EDD1DB7DD36ED05D62AB42D");
        Verify(Game.Seasons, "844EFB2CDB2A30165A16006C05E49E6E0379A246205366A88C2CA2E22620B0A0");
        VerifySwordCut(Game.Ages, 0x63, 0x47, 0x37, 0, 0xc8, 0x3a);
        VerifySwordCut(Game.Seasons, 0x1d, 0x56, 0x57, 1, 0xe5, 0x04);

        void VerifySwordCut(Game game, byte room, byte start, byte cell, int direction, byte original, byte replacement)
        {
            var name = game.ToString().ToLowerInvariant();
            Stream Open(string suffix) => File.OpenRead(Path.Combine(directory, name + suffix));
            var address = new LayoutAddress(0, room);
            using var index = Open(".orat");
            var tilesets = RoomTilesetCatalog.Read(index, game);
            var choice = game == Game.Ages ? tilesets.AgesRoom(0, room) : tilesets.SeasonsRoom(0, room, Season.Spring);
            using var layouts = Open(".orly");
            var layout = LayoutPack.Read(layouts, game).Get(choice.Layout);
            using var metatilePack = Open($"-metatiles-{MetatileProperties.Key(choice)}.ormt");
            var properties = MetatileProperties.Read(metatilePack, game, choice);
            var (collisions, terrain) = properties.Compose(layout, false);
            var ground = new LogicalRoomGround(address, choice.Tileset, collisions, terrain);
            using var walking = Open(".orwk");
            using var edges = Open(".orst");
            using var warps = Open(".orwp");
            using var sword = Open("-link-swing.orsw");
            using var breakable = Open(".orbk");
            var position = new WalkingPosition((ushort)(((start & 15) * 16 + 8) << 8), (ushort)(((start >> 4) * 16 + 8) << 8));
            var walk = new LogicalRoomWalk(GroundWalking.Read(walking, game), OverworldEdges.Read(edges, game),
                WarpCatalog.Read(warps, game), _ => ground, ground, position);
            walk.EnableGroundEffects(direction);
            walk.EnableSword(LinkSwordArtwork.Read(sword, game), direction);
            walk.Inventory.Grant(InventoryItem.Sword, 1);
            var cuts = new SwordTerrainCuts(BreakableTiles.Read(breakable, game), layout, properties, choice.CollisionIndex);
            walk.EnableSwordTerrain(_ => cuts);

            if (layout.TileAt(cell & 15, cell >> 4) != original || walk.Collisions[cell] != 15 || walk.Collisions[start] != 0)
                throw new InvalidDataException($"{game} native outdoor sword fixture admission differs.");
            for (var tick = 1; tick <= 21; tick++)
            {
                walk.Tick(DPad.None, tick == 1 ? ItemButtons.B : ItemButtons.None);
                var tile = walk.ChangedTiles.GetValueOrDefault((int)cell, original);
                if (tile != (tick < 7 ? original : replacement) || walk.Collisions[cell] != (tick < 7 ? 15 : 0) ||
                    walk.ChangedTiles.Count != (tick < 7 ? 0 : 1))
                    throw new InvalidDataException($"{game} native sword tile / collision differs on update {tick}: {tile:x2}/{walk.Collisions[cell]:x2}.");
            }
        }


        void Verify(Game game, string expected)
        {
            using var pack = File.OpenRead(Path.Combine(directory, $"{game.ToString().ToLowerInvariant()}.orbk"));
            var rules = BreakableTiles.Read(pack, game);
            var results = new byte[6 * 256 * 20];
            var offset = 0;
            for (byte profile = 0; profile < 6; profile++)
            for (var metatile = 0; metatile < 256; metatile++)
            for (byte method = 0; method < 20; method++)
                results[offset++] = rules.Find(profile, (byte)metatile, method) is null ? (byte)0 : (byte)1;
            var actual = Convert.ToHexString(SHA256.HashData(results));
            if (actual != expected)
                throw new InvalidDataException($"{game} native breakable metatile query differs: {actual}.");
        }
    }
}

using System.Security.Cryptography;
using Oracle.Core;

internal static class BulkAtlasInventoryChecks
{
    internal static void Verify(string directory)
    {
        foreach (var (game, expectedRooms, expectedSideRooms, expectedArt, expectedProperties) in new[]
        {
            (Game.Ages, 2184, 88, 100, 38),
            (Game.Seasons, 8120, 1048, 214, 55),
        })
        {
            var name = game.ToString().ToLowerInvariant();
            using var admissions = File.OpenRead(Path.Combine(directory, name + ".orat"));
            var choices = RoomTilesetCatalog.Read(admissions, game);
            using var layouts = File.OpenRead(Path.Combine(directory, name + ".orly"));
            var map = LayoutPack.Read(layouts, game);
            var atlases = new HashSet<string>();
            var properties = new HashSet<string>();
            var rooms = 0;
            var sideRooms = 0;
            for (var mode = 0; mode < (game == Game.Ages ? 2 : 4); mode++)
            for (byte group = 0; group < (game == Game.Ages && mode != 0 ? 2 : 8); group++)
            for (var room = 0; room < 256; room++)
            {
                var selection = game == Game.Ages ? choices.AgesRoom(group, (byte)room, mode != 0)
                    : choices.SeasonsRoom(group, (byte)room, (Season)mode);
                var tile = selection.Tileset;
                var layout = map.Get(selection.Layout);
                if (game == Game.Ages && (tile.Flags & 0x40) != 0 ||
                    layout.IsLarge != (group >= 4))
                    continue;

                rooms++;
                var sideView = (tile.Flags & 0x20) != 0;
                if (sideView)
                    sideRooms++;
                var artKey = sideView ? TilesetAtlas.SideViewKey(tile) : TilesetAtlas.Key(tile);
                if (atlases.Add(artKey))
                {
                    using var art = File.OpenRead(Path.Combine(directory, $"{name}-atlas-{artKey}.orta"));
                    TilesetAtlas.Read(art, game, tile);
                }
                var propertyKey = MetatileProperties.Key(selection);
                if (properties.Add(propertyKey))
                {
                    using var data = File.OpenRead(Path.Combine(directory, $"{name}-metatiles-{propertyKey}.ormt"));
                    MetatileProperties.Read(data, game, selection);
                }
            }

            if (rooms != expectedRooms || sideRooms != expectedSideRooms || atlases.Count != expectedArt || properties.Count != expectedProperties)
                throw new InvalidDataException($"{game}: bulk room catalog differs: {rooms} rooms ({sideRooms} side-view), {atlases.Count} atlases, {properties.Count} properties.");
        }

        // The same old graphics signature selects different native pattern bytes by dungeon.
        foreach (var (context, expected) in new[]
        {
            ("34", "860181b486feb95cb73e78566018a673166193c8b37b45e77ea88a40494a5ef9"),
            ("35", "a63fbc06889e6ab4c2207b51750bea6fd9dd760d2626862c1722ef5e5ab1a7f6"),
        })
        {
            using var art = File.OpenRead(Path.Combine(directory, $"ages-atlas-28006d533212-side-{context}.orta"));
            if (Convert.ToHexString(SHA256.HashData(art)).ToLowerInvariant() != expected)
                throw new InvalidDataException($"The original side-view atlas differs for dungeon context {context}.");
        }
    }
}

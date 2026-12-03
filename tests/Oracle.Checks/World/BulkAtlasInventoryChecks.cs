using Oracle.Core;

internal static class BulkAtlasInventoryChecks
{
    internal static void Verify(string directory)
    {
        foreach (var (game, expectedRooms, expectedArt, expectedProperties) in new[]
        {
            (Game.Ages, 2096, 86, 37),
            (Game.Seasons, 7072, 201, 53),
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
            for (var mode = 0; mode < (game == Game.Ages ? 2 : 4); mode++)
            for (byte group = 0; group < (game == Game.Ages && mode != 0 ? 2 : 8); group++)
            for (var room = 0; room < 256; room++)
            {
                var selection = game == Game.Ages ? choices.AgesRoom(group, (byte)room, mode != 0)
                    : choices.SeasonsRoom(group, (byte)room, (Season)mode);
                var tile = selection.Tileset;
                var layout = map.Get(selection.Layout);
                if ((tile.Flags & 0x20) != 0 || game == Game.Ages && (tile.Flags & 0x40) != 0 ||
                    layout.IsLarge != (group >= 4))
                    continue;

                rooms++;
                var artKey = TilesetAtlas.Key(tile);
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

            if (rooms != expectedRooms || atlases.Count != expectedArt || properties.Count != expectedProperties)
                throw new InvalidDataException($"{game}: bulk room catalog differs: {rooms} rooms, {atlases.Count} atlases, {properties.Count} properties.");
        }
    }
}

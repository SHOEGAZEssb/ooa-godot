using Oracle.Core;
using System.Security.Cryptography;

internal static class RoomTilesetChecks
{
    internal static void Verify(string directory)
    {
        foreach (var (game, count, nativeHash) in new[]
        {
            (Game.Ages, 2560, "5361183532d6220e1ff5d2f69595f98e44baeaec364e027bf68cdf5be647f323"),
            (Game.Seasons, 8192, "1fb2d3930d880aff8bc240a2abb41b149e70c81f6e372c0366550921b12cee97"),
        })
        {
            var name = game.ToString().ToLowerInvariant();
            using var pack = File.OpenRead(Path.Combine(directory, name + ".orat"));
            var catalog = RoomTilesetCatalog.Read(pack, game);
            using var layouts = File.OpenRead(Path.Combine(directory, name + ".orly"));
            var maps = LayoutPack.Read(layouts, game);
            using var trace = new MemoryStream();
            for (var mode = 0; mode < (game == Game.Ages ? 2 : 4); mode++)
            for (byte group = 0; group < (game == Game.Ages && mode != 0 ? 2 : 8); group++)
            for (var room = 0; room < 256; room++)
            {
                var selection = game == Game.Ages
                    ? catalog.AgesRoom(group, (byte)room, layoutSwapped: mode != 0)
                    : catalog.SeasonsRoom(group, (byte)room, (Season)mode);
                _ = maps.Get(selection.Layout);
                var fields = selection.Tileset;
                trace.Write([selection.Layout.Index, selection.CollisionIndex, selection.DungeonIndex, fields.Flags,
                    fields.UniqueGraphics, fields.Graphics, fields.Palette, fields.Mapping, fields.LayoutGroup, fields.Animation]);
            }
            var hash = Convert.ToHexString(SHA256.HashData(trace.ToArray())).ToLowerInvariant();
            if (trace.Length != count * 10 || hash != nativeHash)
                throw new InvalidDataException($"{game}: native room selection trace differs: {hash}.");
        }
    }
}

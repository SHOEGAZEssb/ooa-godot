using Oracle.Core;

internal static class TilesetAtlasChecks
{
    internal static void Verify(string directory)
    {
        foreach (var (game, rooms) in new[]
        {
            (Game.Ages, new (byte Group, byte Room, byte Capture)[] { (4, 2, 8), (4, 9, 11) }),
            (Game.Seasons, new (byte Group, byte Room, byte Capture)[] { (0, 0x14, 0), (0, 0x15, 8), (0, 0x24, 9), (4, 4, 12), (4, 6, 10) }),
        })
        {
            var name = game.ToString().ToLowerInvariant();
            Stream Open(string pack) => File.OpenRead(Path.Combine(directory, name + "-" + pack));
            using var admissions = File.OpenRead(Path.Combine(directory, name + ".orat"));
            var choices = RoomTilesetCatalog.Read(admissions, game);
            using var layouts = File.OpenRead(Path.Combine(directory, name + ".orly"));
            var map = LayoutPack.Read(layouts, game);
            var atlases = new Dictionary<string, TilesetAtlas>();

            foreach (var (group, room, capture) in rooms)
            {
                var selected = game == Game.Seasons ? choices.SeasonsRoom(group, room, Season.Spring) : choices.AgesRoom(group, room);
                var fields = selected.Tileset;
                var key = TilesetAtlas.Key(fields);
                if (!atlases.TryGetValue(key, out var atlas))
                {
                    using var atlasBytes = Open($"atlas-{key}.orta");
                    atlas = TilesetAtlas.Read(atlasBytes, game, fields);
                    atlases.Add(key, atlas);
                }

                var origin = new RoomEntry(selected.Layout, fields, capture);
                var layout = map.Get(selected.Layout);
                using var captureBytes = Open($"bg-{capture}.orbg");
                var reference = RoomBackground.Read(captureBytes, game, origin).RenderRgb();
                using var propertyBytes = Open($"metatiles-{MetatileProperties.Key(selected)}.ormt");
                var metatiles = MetatileProperties.Read(propertyBytes, game, selected);
                var (collision, terrain) = metatiles.Compose(layout, group >= 4);
                using var collisionBytes = Open($"collision-{capture}.orcl");
                var expectedCollision = RoomCollision.Read(collisionBytes, game, origin);
                using var terrainBytes = Open($"terrain-{capture}.ortr");
                var expectedTerrain = RoomTerrain.Read(terrainBytes, game, origin);
                for (var y = 0; y < layout.Height; y++)
                for (var x = 0; x < layout.Width; x++)
                {
                    var cell = y * 16 + x;
                    if (collision.Tiles[cell] != expectedCollision.Tiles[cell] || terrain.Types[cell] != expectedTerrain.Types[cell])
                        throw new InvalidDataException($"{game} {selected.Layout}: collision or terrain differs at {x},{y}.");
                }
                for (var y = 0; y < layout.Height; y++)
                    if (collision.Tiles[y * 16 + layout.Width] != 0xff)
                        throw new InvalidDataException("Room has no solid right border.");
                if (!collision.Tiles.Slice(layout.Height * 16, 16).SequenceEqual(expectedCollision.Tiles.Slice(layout.Height * 16, 16)))
                    throw new InvalidDataException("Room bottom sentinel differs from the original.");
                var assembled = atlas.RenderRgb(layout);
                if (!reference.SequenceEqual(assembled))
                {
                    var mismatch = Enumerable.Range(0, reference.Length).First(i => reference[i] != assembled[i]);
                    var (y, x) = Math.DivRem(mismatch / 3, layout.Width * 16);
                    throw new InvalidDataException($"{game} {selected.Layout}: first mismatch at pixel {x},{y}, metatile ${layout.TileAt(x / 16, y / 16):x2}.");
                }

                // A puzzle tile can be drawn from the same artwork without a new room image.
                var replacement = layout.TileAt(1, 0);
                var changed = atlas.RenderRgb(layout, new Dictionary<int, byte> { [0] = replacement });
                var rowBytes = layout.Width * 16 * 3;
                for (var y = 0; y < 16; y++)
                    if (!changed.AsSpan(y * rowBytes, 48).SequenceEqual(assembled.AsSpan(y * rowBytes + 48, 48)) ||
                        !changed.AsSpan(y * rowBytes + 48, rowBytes - 48).SequenceEqual(assembled.AsSpan(y * rowBytes + 48, rowBytes - 48)))
                        throw new InvalidDataException("A metatile substitution changed the wrong pixels.");
                if (!changed.AsSpan(rowBytes * 16).SequenceEqual(assembled.AsSpan(rowBytes * 16)))
                    throw new InvalidDataException("A metatile substitution changed pixels below the tile.");
            }

            var expectedAtlases = 2;
            if (atlases.Count != expectedAtlases)
                throw new InvalidDataException($"{game}: fixtures no longer exercise the expected shared tilesets.");
        }
    }
}

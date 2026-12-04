using Oracle.Core;

internal static class OverworldMapChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, 0x55, 14, [0x56, 0x57, 0x47, 0x46, 0x56]);
        Verify(Game.Seasons, 0x1f, 16, [0x10, 0x11, 0x01, 0x00, 0x10]);

        void Verify(Game game, byte index, int width, byte[] cursorTrace)
        {
            var current = new LayoutAddress(0, index);
            var name = game.ToString().ToLowerInvariant();
            using var tileSelector = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tileSelector, game);
            var selected = game == Game.Ages ? tilesets.AgesRoom(current.Group, current.Index)
                : tilesets.SeasonsRoom(current.Group, current.Index, Season.Spring);
            using var layoutBytes = Open("orly");
            var roomLayout = LayoutPack.Read(layoutBytes, game).Get(selected.Layout);
            using var tileProps = Open("ormt", $"-metatiles-{MetatileProperties.Key(selected)}");
            var (collisions, terrain) = MetatileProperties.Read(tileProps, game, selected).Compose(roomLayout, true);
            using var walking = Open("orwk");
            using var edges = Open("orst");
            using var warps = Open("orwp");
            var walk = new LogicalRoomWalk(GroundWalking.Read(walking, game), OverworldEdges.Read(edges, game),
                WarpCatalog.Read(warps, game), _ => null, new(current, selected.Tileset, collisions, terrain),
                RoomTileState.CellCenter(0x44));
            walk.EnableOverworldMap();
            var view = walk.OpenOverworldMap() ?? throw new InvalidDataException("Native overworld map was not available.");
            Check(view.Current == index && view.Cursor == index && view.Width == width, "initial map view");

            var visible = Enumerable.Range(0, 256).Select(i => (byte)i).Where(view.IsVisible);
            Check(visible.SequenceEqual([index]), "new session did not reveal exactly the current room");
            var inputs = new[] { DPad.Right, DPad.Right, DPad.Up, DPad.Left, DPad.Down };
            foreach (var (direction, expected) in inputs.Zip(cursorTrace))
                Check(view.Move(direction) && view.Cursor == expected, "native cursor sequence");
            Check(view.Current == index && visible.SequenceEqual([index]), "browsing marked rooms as visited");
            walk.SeedRoomFlags(new(0, view.Cursor), 0x20);
            Check(!view.IsVisible(view.Cursor), "treasure flag revealed an unvisited room");
            walk.SeedRoomFlags(new(0, view.Cursor), DungeonMapRules.VisitedFlag);
            Check(view.IsVisible(view.Cursor), "visited flag did not reveal room");

            var corner = new OverworldMapView(game, 0, _ => 0xff);
            Check(corner.Move(DPad.Left) && corner.Cursor == width - 1, "left wrap");
            Check(corner.Move(DPad.Up) && corner.Cursor == (width - 1) * 17, "top wrap");
            Check(!corner.Move(DPad.None), "no input moved cursor");
            if (game == Game.Ages)
                Check(!corner.IsVisible(0x0e) && !corner.IsVisible(0xe0), "padded cells appeared in the Ages grid");
            else
            {
                walk.SeedRoomFlags(new(0, 0xc9), DungeonMapRules.VisitedFlag);
                Check(!view.IsVisible(0xc9), "sword-upgrade icon used the wrong room flag");
                walk.SeedRoomFlags(new(1, 0x0b), DungeonMapRules.VisitedFlag);
                Check(view.IsVisible(0xc9), "Subrosian visit did not reveal the sword-upgrade icon");
            }

            void Check(bool success, string failure)
            {
                if (!success)
                    throw new InvalidDataException($"{game} overworld map: {failure}");
            }

            Stream Open(string suffix, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + suffix));
        }
    }
}

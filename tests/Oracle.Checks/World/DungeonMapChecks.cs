using System.Security.Cryptography;
using Oracle.Core;

internal static class DungeonMapChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, 2, new(4, 0x34), "b8ba3059bd53f6bf6bb5fbc92ce149559f3dbb8e4ce8200f6a8abf7091d30626");
        Verify(Game.Seasons, 3, new(4, 0x3f), "8892958d933b7ca01a54772d3f61f407165b20714cc73e7ecf77e640a18a0869");

        void Verify(Game game, byte dungeon, LayoutAddress current, string expected)
        {
            var name = game.ToString().ToLowerInvariant();
            using var floorBytes = Open("ordl");
            using var rulesBytes = Open("ordm");
            var floors = DungeonLayoutCatalog.Read(floorBytes, game);
            var rules = DungeonMapRules.Read(rulesBytes, game);
            var layout = floors.Get(dungeon) ?? throw new InvalidDataException("Native dungeon layout missing.");
            var trace = new List<byte>(2048);
            foreach (var (map, compass) in new[] { (false, false), (true, false), (false, true), (true, true) })
            foreach (byte flags in new[] { 0, 0x10, 0x20, 0x30 })
            foreach (var floor in layout.Floors)
            foreach (var room in floor.Rooms)
                trace.Add(rules.Glyph(new(layout.Group, room), flags, map, compass));
            Check(trace.Count == 2048, "wrong cell count in native floors");
            var actual = Convert.ToHexString(SHA256.HashData(trace.ToArray())).ToLowerInvariant();
            Check(actual == expected, $"native glyph selection differs: {actual}");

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
                WarpCatalog.Read(warps, game), _ => null,
                new(current, selected.Tileset, collisions, terrain) { DungeonIndex = dungeon }, RoomTileState.CellCenter(0x78));
            walk.EnableDungeonMap(floors, rules);
            var view = walk.OpenDungeonMap() ?? throw new InvalidDataException("Visited room has no native dungeon map placement.");
            Check((walk.RoomFlags & DungeonMapRules.VisitedFlag) != 0 && view.CurrentCell >= 0, "current room was not marked visited");
            Check(!view.MoveFloor(view.CurrentFloor == 0 ? 1 : -1), "an unseen floor was browsable without the Map");
            walk.DungeonItems.GrantMap(dungeon);
            Check(view.MoveFloor(view.CurrentFloor == 0 ? 1 : -1) && view.CurrentCell == -1, "Map did not reveal the other floor");
            var withoutCompass = view.Glyphs();
            walk.DungeonItems.GrantCompass(dungeon);
            Check(!view.Glyphs().SequenceEqual(withoutCompass), "Compass did not reveal an item or boss");
            Check(view.MoveFloor(view.CurrentFloor == 0 ? -1 : 1) && view.CurrentCell >= 0, "didn't return to the current room's floor");

            void Check(bool success, string failure)
            {
                if (!success)
                    throw new InvalidDataException($"{game} dungeon {dungeon}: {failure}");
            }

            Stream Open(string suffix, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + suffix));
        }
    }
}

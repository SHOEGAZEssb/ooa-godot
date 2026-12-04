using Oracle.Core;

internal static class CrackedPassageChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, 0x8d, 0x87, 0x02);
        Verify(Game.Seasons, 0x10, 0x0c, 0x07);

        void Verify(Game game, byte start, byte adjacent, byte edgeCell)
        {
            var name = game.ToString().ToLowerInvariant();
            var source = new LayoutAddress(4, start);
            var neighbor = new LayoutAddress(4, adjacent);
            using var tilePack = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tilePack, game);
            using var layoutBytes = Open("orly");
            var layouts = LayoutPack.Read(layoutBytes, game);
            var rooms = new[] { source, neighbor }.ToDictionary(address => address, Load);
            using var walkingBytes = Open("orwk");
            var walking = GroundWalking.Read(walkingBytes, game);
            using var edgeBytes = Open("orst");
            var edges = OverworldEdges.Read(edgeBytes, game);
            using var warpBytes = Open("orwp");
            var warps = WarpCatalog.Read(warpBytes, game);
            using var tileRuleBytes = Open("orbk");
            var tileRules = BreakableTiles.Read(tileRuleBytes, game);
            using var bombRuleBytes = Open("orbu");
            var bomb = OracleBombRules.Read(bombRuleBytes, game);
            using var roomEdgeBytes = Open("orbe");
            var roomEdges = DungeonBreakEdges.Read(roomEdgeBytes, game);
            using var floorBytes = Open("ordl");
            var floors = DungeonLayoutCatalog.Read(floorBytes, game);
            var origin = new LogicalRoomWalk(walking, edges, warps,
                address => rooms.TryGetValue(address, out var item) ? item.Ground : null, rooms[source].Ground,
                RoomTileState.CellCenter(edgeCell + 16));
            origin.EnableGroundEffects(initialFacing: 0);
            origin.EnableDungeonFloors(floors);
            origin.EnableBombs(bomb, tileRules, room => rooms[room.Address].Floor);
            origin.EnableDungeonBreakEdges(roomEdges);
            origin.Inventory.Grant(InventoryItem.Bomb, 1);
            origin.SetBombStock(3);
            var reciprocalCell = edgeCell + 0xa0;
            if (rooms[source].Floor.Layout.TileAt(edgeCell, 0) != 0x30 ||
                rooms[neighbor].Floor.Layout.TileAt(edgeCell, 10) is not (0x32 or 0x36 or 0x3a) ||
                floors.Neighbor(source, rooms[source].Ground.DungeonIndex, ScreenEdge.Up) != neighbor)
                throw Invalid($"raw tiles {rooms[source].Floor.Layout.TileAt(edgeCell, 0):x2} {rooms[neighbor].Floor.Layout.TileAt(edgeCell, 10):x2}; dungeon {rooms[source].Ground.DungeonIndex}, neighbor {floors.Neighbor(source, rooms[source].Ground.DungeonIndex, ScreenEdge.Up)}");

            for (var tick = 1; tick <= 151; tick++)
            {
                origin.Tick(DPad.None, tick is 1 or 24 ? ItemButtons.B : ItemButtons.None);
                var opened = tick >= 118;
                if (origin.ChangedTiles.GetValueOrDefault(edgeCell, (byte)0x30) != (opened ? 0x34 : 0x30) ||
                    origin.Collisions[edgeCell] != (opened ? 0 : 15) ||
                    origin.RoomFlagsAt(source) != (opened ? 1 : 0) || origin.RoomFlagsAt(neighbor) != (opened ? 4 : 0))
                    throw Invalid($"did not open both sides at native tick {tick}");
            }

            WalkAcross(DPad.Up, neighbor, reciprocalCell, 0x36);
            for (var tick = 0; tick < 12; tick++)
                origin.Tick(DPad.Up);
            WalkAcross(DPad.Down, source, edgeCell, 0x34);

            void WalkAcross(DPad direction, LayoutAddress next, int cell, byte opened)
            {
                for (var tick = 0; tick < 100 && origin.Room.Address != next; tick++)
                    origin.Tick(direction);
                if (origin.Room.Address != next || origin.ChangedTiles.GetValueOrDefault(cell, rooms[next].Floor.Layout.TileAt(cell & 15, cell >> 4)) != opened || origin.Collisions[cell] != 0)
                    throw Invalid($"did not cross and restore the open passage in {next}; at {origin.Room.Address} ({origin.Position.X:x4},{origin.Position.Y:x4})");
            }

            InvalidDataException Invalid(string mismatch) => new($"Native {game} {source} {mismatch}.");

            (LogicalRoomGround Ground, RoomFloorMap Floor) Load(LayoutAddress room)
            {
                var choice = game == Game.Ages ? tilesets.AgesRoom(room.Group, room.Index)
                    : tilesets.SeasonsRoom(room.Group, room.Index, Season.Spring);
                var layout = layouts.Get(choice.Layout);
                using var metatileBytes = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
                var properties = MetatileProperties.Read(metatileBytes, game, choice);
                var (collision, terrain) = properties.Compose(layout, true);
                return (new(room, choice.Tileset, collision, terrain) { DungeonIndex = choice.DungeonIndex },
                    new(layout, choice.CollisionIndex, properties));
            }

            Stream Open(string extension, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + extension));
        }
    }
}

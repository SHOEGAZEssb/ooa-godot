using Oracle.Core;
using System.Security.Cryptography;

internal static class GrottoCoverageChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Ages;
        var exterior = new LayoutAddress(0, 0xba);
        var entrance = new LayoutAddress(4, 0x66);
        using var tilesetPack = Open("ages.orat");
        var tilesets = RoomTilesetCatalog.Read(tilesetPack, game);
        using var layoutPack = Open("ages.orly");
        var layouts = LayoutPack.Read(layoutPack, game);
        using var rulePack = Open("ages.orlr");
        var rules = RoomLoadRules.Read(rulePack, game);
        using var walkingPack = Open("ages.orwk");
        var walking = GroundWalking.Read(walkingPack, game);
        using var edgesPack = Open("ages.orst");
        var edges = OverworldEdges.Read(edgesPack, game);
        using var warpsPack = Open("ages.orwp");
        var warps = WarpCatalog.Read(warpsPack, game);
        using var surfacesPack = Open("ages.orws");
        var surfaces = WarpSurfaces.Read(surfacesPack, game);
        using var titlePack = Open("ages.ordn");
        var titles = DungeonEntryTitles.Read(titlePack, game);
        using var objectPack = Open("ages.orob");
        var objects = RoomObjectCatalog.Read(objectPack, game);
        using var dungeonPack = Open("ages.ordl");
        var floors = DungeonLayoutCatalog.Read(dungeonPack, game);
        var onMap = new HashSet<LayoutAddress>();
        for (byte floor = 0; floors.Floor(3, floor) is { } level; floor++)
            foreach (var room in level.Rooms)
                if (room != 0)
                    onMap.Add(new(4, room));
        Require(onMap.Count == 30, "The original Moonlit Grotto map has thirty distinct rooms across two floors.");
        var rooms = onMap.Append(exterior).ToDictionary(room => room, Load);

        var startingPosition = new WalkingPosition(0x7800, 0x9500);
        var standalone = Start(entrance, startingPosition);
        standalone.Tick(DPad.None);
        Require(standalone.DungeonTitleBox is null && standalone.DungeonEntranceCheckpoint is null,
            "An isolated dungeon room start played a doorway title.");

        var walk = Start(exterior, new(0x5800, 0x5b00));
        for (var tick = 0; tick < 5; tick++)
            walk.Tick(DPad.Down); // leave the suppressed entrance tile before turning back
        for (var tick = 0; tick < 60 && walk.DungeonTitleBox is null; tick++)
            walk.Tick(DPad.Up);
        Require(walk.Room.Address == entrance && walk.Position == startingPosition &&
            walk.DungeonEntranceCheckpoint == (entrance, startingPosition) && walk.DungeonTitleBox is not null,
            $"Moonlit Grotto doorway did not publish its native title and checkpoint: {walk.Room.Address} {walk.Position}; " +
            $"metatile {rooms[exterior].Tiles.Layout.TileAt(5, 5):x2} surface {surfaces.Find(rooms[exterior].Tiles.CollisionIndex, rooms[exterior].Tiles.Layout.TileAt(5, 5))}, " +
            $"source {warps.FindTile(0, 0xba, 0x55)}, target {warps.Resolve(new WarpRequest(4,4,4))}, " +
            $"collision {rooms[exterior].Ground.Collision.Tiles[0x55]:x2}, tile neighbors {rooms[exterior].Tiles.Layout.TileAt(4,5):x2} {rooms[exterior].Tiles.Layout.TileAt(6,5):x2}.");
        using var pictures = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var title = walk.DungeonTitleBox!;
        Require(title.Left == 8 && title.Top == 8 && title.ImageCount == 20, "Moonlit Grotto title bounds differ.");
        for (var image = 0; image < title.ImageCount; image++)
            pictures.AppendData(title.RenderRgb(image));
        Require(Convert.ToHexString(pictures.GetHashAndReset()).ToLowerInvariant() ==
            "5012dc36505cb786fd802627c0e427cade97503c89fe12719cb5c24b4c32b364", "Moonlit Grotto title pixels differ.");

        for (var tick = 0; tick < 178; tick++)
        {
            Require(walk.DungeonTitleBox?.AwaitsInput == (tick == 176), $"The Moonlit Grotto title gate differs at update {tick}.");
            walk.Tick(DPad.None, tick == 176 ? ItemButtons.A : ItemButtons.None);
            Require(walk.Position == startingPosition, "Link moved while the dungeon title was open.");
        }
        Require(walk.DungeonTitleBox is null, "The Moonlit Grotto title did not close in 178 text updates.");
        for (var tick = 0; tick < 120 && walk.Room.Address != exterior; tick++)
            walk.Tick(DPad.Down);
        Require(walk.Room.Address == exterior && walk.Position == new WalkingPosition(0x5800, 0x5800) &&
            walk.Facing == 2 && walk.DungeonTitleBox is null, "The Moonlit Grotto south exit did not return to its native exterior landing.");
        for (var tick = 0; tick < 3; tick++)
            walk.Tick(DPad.Up);
        Require(walk.Room.Address == exterior && !walk.DoorwayActive,
            "The original entrance tile did not suppress an immediate return warp.");


        LogicalRoomWalk Start(LayoutAddress room, WalkingPosition position)
        {
            var walk = new LogicalRoomWalk(walking, edges, warps, address => rooms.GetValueOrDefault(address).Ground,
                rooms[room].Ground, position);
            walk.EnableGroundEffects(initialFacing: 0);
            walk.EnableDungeonFloors(floors);
            walk.EnableTileDoorways(surfaces, ground => rooms[ground.Address].Tiles);
            walk.EnableDungeonTitles(ground =>
            {
                var placement = titles.Find(ground.DungeonIndex, objects.Select(ground.Address.Group, ground.Address.Index));
                if (placement is not { } entry)
                    return null;
                using var source = Open($"ages-dungeon-title-{entry.Text:x4}.ordg");
                return new(entry, NativeTextbox.Read(source, (byte)entry.Text));
            });
            return walk;
        }

        (LogicalRoomGround Ground, RoomMetatileMap Tiles) Load(LayoutAddress room)
        {
            var mask = rules.ActiveMask(room, _ => 0, _ => false);
            var selection = rules.Select(room, tilesets.AgesRoom(room.Group, room.Index), mask, swapped: false);
            var layout = rules.Apply(layouts.Get(selection.Layout), mask);
            using var prop = Open($"ages-metatiles-{MetatileProperties.Key(selection)}.ormt");
            var (collision, terrain) = MetatileProperties.Read(prop, game, selection).Compose(layout, room.Group >= 4);
            if (room.Group == 4)
            {
                Require(selection.DungeonIndex == 3 && layout.IsLarge && collision.Tiles.Length == 192,
                    $"Moonlit Grotto room {room} did not admit its native dungeon tiles and collision.");
                using var atlasBytes = Open($"ages-atlas-{TilesetAtlas.Key(selection.Tileset)}.orta");
                var pixels = TilesetAtlas.Read(atlasBytes, game, selection.Tileset).RenderRgb(layout);
                Require(pixels.Length == RoomLayout.LargePixelWidth * RoomLayout.LargePixelHeight * 3 && pixels.Any(value => value != 0),
                    $"Moonlit Grotto room {room} did not render a full native-sized background.");
            }
            return (new(room, selection.Tileset, collision, terrain) { DungeonIndex = selection.DungeonIndex },
                new(layout, selection.CollisionIndex));
        }

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }

    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidDataException(problem);
    }
}

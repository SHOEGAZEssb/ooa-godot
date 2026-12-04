using Oracle.Core;

internal static class TriggerShutterChecks
{
    internal static void Verify(string directory)
    {
        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
        using var entryPack = Open("ages.orad");
        var entries = RoomEntryCatalog.Read(entryPack, Game.Ages);
        var puzzle = entries.StairPuzzleIn(9) ?? throw new InvalidDataException("Missing native puzzle setup.");
        if (puzzle.Stairs is not { Block: 0x2a, Stair: 0x1a, RevealedTile: 0x45 } ||
            puzzle.Switch is not { Tile: 0x14, Bit: 0 })
            throw new InvalidDataException("Imported block, stair, and trigger records do not agree.");
        using var collisionPack = Open("ages-collision-11.orcl");
        var tiles = new RoomTileState(RoomCollision.Read(collisionPack, Game.Ages, entries.MakuPushRoom()));
        tiles.Replace(0x5e, 0xa0, 0); // native entry substitution
        using var objectPack = Open("ages.orob");
        using var doorPack = Open("ages.ores");
        var objects = RoomObjectCatalog.Read(objectPack, Game.Ages).Select(4, 9);
        var placements = DungeonShutterRules.Read(doorPack).TriggerGatesIn(new(4, 9), objects).ToArray();
        if (placements is not [{ Door: { Tile: 0x07, Edge: ScreenEdge.Up }, TriggerBit: 0 },
                { Door: { Tile: 0x5e, Edge: ScreenEdge.Right }, TriggerBit: 0 }])
            throw new InvalidDataException("Native trigger shutter placements changed.");
        var shutters = new TriggerShutters(tiles, placements);
        WalkingPosition? checkpoint = new(0xe700, 0x5200);
        for (var tick = 1; tick <= 26; tick++)
        {
            checkpoint = shutters.Tick(new WalkingPosition((ushort)((0xe7 - tick) << 8), 0x5200), checkpoint, 0);
            if (checkpoint != (tick < 17 ? new WalkingPosition(0xe700, 0x5200) : new WalkingPosition(0xd800, 0x5800)) ||
                tiles.Collisions[0x5e] != (tick < 26 ? 0 : 15) ||
                shutters.MetatileAt(0x5e) != (tick < 26 ? 0xa0 : 0x79))
                throw new InvalidDataException($"Native east shutter differs at tick {tick}.");
        }
        for (var tick = 1; tick <= 10; tick++)
            checkpoint = shutters.Tick(new WalkingPosition(0x7800, 0x5200), checkpoint, 1);
        if (tiles.Collisions[0x5e] != 0 || tiles.Collisions[7] != 0)
            throw new InvalidDataException("The switch trigger did not open both shared controllers.");

        const Game game = Game.Ages;
        var address = new LayoutAddress(4, 9);
        using var tilePack = Open("ages.orat");
        var selected = RoomTilesetCatalog.Read(tilePack, game).AgesRoom(address.Group, address.Index);
        using var layouts = Open("ages.orly");
        var layout = LayoutPack.Read(layouts, game).Get(selected.Layout);
        using var properties = Open($"ages-metatiles-{MetatileProperties.Key(selected)}.ormt");
        var metatiles = MetatileProperties.Read(properties, game, selected);
        var (collision, terrain) = metatiles.Compose(layout, largeLogicalGroup: true);
        using var inputPack = Open("ages.orwk");
        using var edgePack = Open("ages.orst");
        using var warpPack = Open("ages.orwp");
        using var scriptPack = Open("ages.orsc");
        var scripts = DungeonScriptCatalog.Read(scriptPack, game);
        var room = new LogicalRoomGround(address, selected.Tileset, collision, terrain) { DungeonIndex = selected.DungeonIndex };
        var walk = new LogicalRoomWalk(GroundWalking.Read(inputPack, game), OverworldEdges.Read(edgePack, game),
            WarpCatalog.Read(warpPack, game), _ => null, room, new(0x4800, 0x1800));
        walk.EnableDungeonDoors(_ => new([], [], TriggerGates: placements));
        walk.EnableRewards((_, state) => new(scripts, objects, state, metatiles, selected.DungeonIndex));
        if (walk.TriggerGates is null || walk.Collisions[0x5e] != 15 || walk.Collisions[7] != 15)
            throw new InvalidDataException($"Both trigger gates must start closed when not entering through one: {walk.TriggerGates is not null}, {walk.Collisions[0x5e]:x2}, {walk.Collisions[7]:x2}.");
        walk.Tick(DPad.None);
        if (walk.ChangedTiles.GetValueOrDefault(0x14) != 0x0d ||
            walk.Collisions[0x5e] != 15 || walk.Collisions[7] != 15)
            throw new InvalidDataException("The original part update must press the button before the doors react.");
        for (var tick = 0; tick < 30; tick++)
            walk.Tick(DPad.None);
        if (walk.ChangedTiles.GetValueOrDefault(0x5e) != 0xa0 || walk.ChangedTiles.GetValueOrDefault(7) != 0xa0 ||
            walk.Collisions[0x5e] != 0 || walk.Collisions[7] != 0)
            throw new InvalidDataException("Ordinary room composition did not open the original pair of shutters.");

    }
}

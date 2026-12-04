using System.Security.Cryptography;
using Oracle.Core;

internal static class HoldDownButtonChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Ages;
        const byte tile = 0x5b;
        var address = new LayoutAddress(4, 0x22);
        using var objectPack = Open("ages.orob");
        using var doorPack = Open("ages.ores");
        var objects = RoomObjectCatalog.Read(objectPack, game).Select(address.Group, address.Index).ToArray();
        var original = objects.Single(actor => actor is { Kind: RoomObjectKind.TilePart, Id: 0x09, Subtype: 0x80, Parameter: tile });
        var doors = DungeonShutterRules.Read(doorPack).TriggerGatesIn(address, objects).ToArray();
        if (doors is not [{ Door: { Tile: 0x5e }, TriggerBit: 0 }])
            throw new InvalidDataException("The original hold-down room must supply its own switch and door.");

        using var choices = Open("ages.orat");
        var selected = RoomTilesetCatalog.Read(choices, game).AgesRoom(address.Group, address.Index);
        using var layouts = Open("ages.orly");
        var layout = LayoutPack.Read(layouts, game).Get(selected.Layout);
        using var properties = Open($"ages-metatiles-{MetatileProperties.Key(selected)}.ormt");
        var (collision, terrain) = MetatileProperties.Read(properties, game, selected).Compose(layout, true);

        // These input sequences run actual partCode09 in both native ROMs in tools/verify_floor_buttons.py.
        using var trace = new MemoryStream();
        for (var scenario = 0; scenario < 3; scenario++)
        {
            var tiles = new RoomTileState(collision);
            var switches = RoomFloorSwitches.Admit(tiles, [original])!;
            for (var tick = 0; tick < 38; tick++)
            {
                if (scenario == 2 && tick == 1)
                    tiles.Replace(tile, 0x1d, 15);
                if (scenario == 2 && tick == 5)
                    tiles.Replace(tile, 0x0c, 0);
                var x = scenario < 2 && tick is >= 1 and <= 4 ? 0xb800 : 0x9000;
                switches.Observe(new((ushort)x, 0x5800), grounded: !(scenario == 1 && tick < 3));
                trace.WriteByte(tiles.MetatileOr(tile, 0x0c));
                trace.WriteByte(switches.ActiveTriggers);
            }
        }
        var actual = Convert.ToHexString(SHA256.HashData(trace.ToArray())).ToLowerInvariant();
        if (actual != "84724611bca61b090332438bd7f2afecf82567fe96218dc2db3d2bb2a09d9b05")
            throw new InvalidDataException($"The 114 original hold-down updates differed: {actual}.");

        using var movement = Open("ages.orwk");
        using var edges = Open("ages.orst");
        using var warps = Open("ages.orwp");
        var room = new LogicalRoomGround(address, selected.Tileset, collision, terrain) { DungeonIndex = selected.DungeonIndex };
        var walk = new LogicalRoomWalk(GroundWalking.Read(movement, game), OverworldEdges.Read(edges, game), WarpCatalog.Read(warps, game),
            _ => null, room, new(0xb800, 0x5800));
        walk.EnableDungeonDoors(_ => new([], [], TriggerGates: doors));
        walk.EnableFloorSwitches((_, tiles) => RoomFloorSwitches.Admit(tiles, objects, index => layout.TileAt(index & 15, index >> 4)));
        for (var tick = 0; tick < 20; tick++)
            walk.Tick(DPad.None);
        if (walk.FloorSwitches?.ActiveTriggers != 1 || walk.TriggerGates?.AllPassable != true)
            throw new InvalidDataException("The actual hold-down room did not open its door during occupancy.");
        for (var tick = 0; tick < 30; tick++)
            walk.Tick(DPad.Left);
        if (walk.FloorSwitches?.ActiveTriggers != 0 || walk.TriggerGates?.AllPassable != false)
            throw new InvalidDataException("Stepping off did not release the switch and reclose the original door.");

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }
}

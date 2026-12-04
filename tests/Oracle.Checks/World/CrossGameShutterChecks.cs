using System.Security.Cryptography;
using Oracle.Core;

internal static class CrossGameShutterChecks
{
    internal static void Verify(string directory)
    {
        foreach (var (game, index, doorTile, closed, buttonTile, digest) in new[]
        {
            (Game.Ages, (byte)0x22, (byte)0x5e, (byte)0x79, (byte)0x5b,
                "0c1f87db901499cea48f58f8a91774914a08e87136b439ce6650da67b78f5177"),
            (Game.Seasons, (byte)0x7d, (byte)0x08, (byte)0x78, (byte)0x11,
                "21694066d4e44815d4c2ec3e2647ec848706a70e8a902260fc1cdd2ab40ca4a0"),
        })
        {
            var name = game.ToString().ToLowerInvariant();
            var address = new LayoutAddress(4, index);
            using var objects = Open($"{name}.orob");
            using var shutterPack = Open($"{name}.ores");
            using var choices = Open($"{name}.orat");
            using var layouts = Open($"{name}.orly");
            var records = RoomObjectCatalog.Read(objects, game).Select(address.Group, address.Index).ToArray();
            var doors = DungeonShutterRules.Read(shutterPack).TriggerGatesIn(address, records).ToArray();
            Require(doors is [{ Door: var door, TriggerBit: 0 }] && door.Tile == doorTile && door.Closed == closed,
                $"{game}: The original trigger shutter did not bind.");
            var tileSets = RoomTilesetCatalog.Read(choices, game);
            var choice = game == Game.Ages ? tileSets.AgesRoom(address.Group, address.Index)
                : tileSets.SeasonsRoom(address.Group, address.Index, Season.Spring);
            var layout = LayoutPack.Read(layouts, game).Get(choice.Layout);
            using var properties = Open($"{name}-metatiles-{MetatileProperties.Key(choice)}.ormt");
            var (collision, terrain) = MetatileProperties.Read(properties, game, choice).Compose(layout, true);

            using var trace = new MemoryStream();
            for (var start = 2; start < 9; start++)
            {
                var state = new RoomTileState(collision);
                state.Replace(doorTile, closed, 15);
                var shutter = new TriggerShutters(state, doors);
                for (var update = 0; update < 60; update++)
                {
                    var active = (byte)(update >= start && update < 23 || update >= 37 ? 1 : 0);
                    shutter.Tick(new(0x2800, 0x3800), null, active);
                    trace.WriteByte(shutter.MetatileAt(doorTile));
                    trace.WriteByte(state.Collisions[doorTile]);
                }
            }
            var hash = Convert.ToHexString(SHA256.HashData(trace.ToArray())).ToLowerInvariant();
            Require(hash == digest, $"{game}: The 420 native shutter updates differed: {hash}.");

            using var movement = Open($"{name}.orwk");
            using var edges = Open($"{name}.orst");
            using var warps = Open($"{name}.orwp");
            var room = new LogicalRoomGround(address, choice.Tileset, collision, terrain) { DungeonIndex = choice.DungeonIndex };
            var position = new WalkingPosition((ushort)(((buttonTile & 15) * 16 + 8) << 8), (ushort)(((buttonTile & 0xf0) + 8) << 8));
            var walk = new LogicalRoomWalk(GroundWalking.Read(movement, game), OverworldEdges.Read(edges, game), WarpCatalog.Read(warps, game),
                _ => null, room, position);
            walk.EnableDungeonDoors(_ => new([], [], TriggerGates: doors));
            walk.EnableFloorSwitches((_, tiles) => RoomFloorSwitches.Admit(tiles, records, index => layout.TileAt(index & 15, index >> 4)));
            for (var update = 0; update < 20; update++)
                walk.Tick(DPad.None);
            Require(walk.TriggerGates?.AllPassable == true && walk.FloorSwitches?.ActiveTriggers == 1,
                $"{game}: The ordinary room did not open its imported shutter on the button.");
            for (var update = 0; update < 40; update++)
                walk.Tick(game == Game.Ages ? DPad.Left : DPad.Down);
            Require(walk.TriggerGates?.AllPassable == false && walk.FloorSwitches?.ActiveTriggers == 0,
                $"{game}: Leaving the imported button did not reclose the shutter.");
        }

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }

    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidDataException(problem);
    }
}

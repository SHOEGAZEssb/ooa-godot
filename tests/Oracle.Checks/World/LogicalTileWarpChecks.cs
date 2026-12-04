using Oracle.Core;
using System.Buffers.Binary;

internal static class LogicalTileWarpChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Ages;
        var road = new LayoutAddress(4, 7);
        var tree = new LayoutAddress(1, 0x38);
        using var tilesetBytes = Open("ages.orat");
        var tilesets = RoomTilesetCatalog.Read(tilesetBytes, game);
        using var layoutBytes = Open("ages.orly");
        var layouts = LayoutPack.Read(layoutBytes, game);
        using var walkBytes = Open("ages.orwk");
        using var edgeBytes = Open("ages.orst");
        using var warpBytes = Open("ages.orwp");
        using var surfaceBytes = Open("ages.orws");
        var surfaces = WarpSurfaces.Read(surfaceBytes, game);
        var rooms = new[] { road, tree }.ToDictionary(address => address, Load);
        var walking = GroundWalking.Read(walkBytes, game);
        var edges = OverworldEdges.Read(edgeBytes, game);
        var warps = WarpCatalog.Read(warpBytes, game);

        using var capture = Open("ages-past-tree-route.orpt");
        Span<byte> header = stackalloc byte[5];
        capture.ReadExactly(header);
        Require(header.SequenceEqual("ORPT\x01"u8), "Wrong native tile warp trace.");
        var runner = Begin(new(0x093e, 0x883e), admitDestination: true);
        var camera = RoomCamera.CenterAt(runner.Position, RoomLayout.LargePixelWidth, RoomLayout.LargePixelHeight);
        var visits = new List<(LayoutAddress Address, EnemyRoomArrival Arrival)>();
        using var motionBytes = Open("ages.orfl");
        var motion = ActorMotion.Read(motionBytes, game);
        runner.EnableEnemiesWithArrival((room, arrival, _) =>
        {
            visits.Add((room.Address, arrival));
            return RoomEnemyActors.Admit(room.Address, [], motion, room.Collision, new OracleRandom(0x715a));
        }, default);
        Span<byte> frame = stackalloc byte[12];
        for (var tick = 1; tick <= 269; tick++)
        {
            capture.ReadExactly(frame);
            var expectedRoom = new LayoutAddress(frame[1], frame[2]);
            var expectedPosition = new WalkingPosition(BinaryPrimitives.ReadUInt16LittleEndian(frame[5..]),
                BinaryPrimitives.ReadUInt16LittleEndian(frame[3..]));
            var source = runner.Room.Address;
            runner.Tick((DPad)frame[0]);
            var layout = rooms[runner.Room.Address].Tiles.Layout;
            var (width, height) = (layout.Width * 16, layout.Height * 16);
            camera = runner.Room.Address != source ? RoomCamera.CenterAt(runner.Position, width, height)
                : camera.Follow(runner.Position, width, height);
            Require(runner.Room.Address == expectedRoom && runner.Position == expectedPosition &&
                runner.Facing == frame[9] && (runner.EnteredWarpTile ?? 255) == frame[10] &&
                runner.DoorwayActive == (frame[11] != 0) &&
                camera == new RoomCamera(frame[7], frame[8]),
                $"Native logical tile warp diverged at {tick}: {runner.Room.Address} {runner.Position} facing {runner.Facing} camera {camera} warp {runner.DoorwayActive}; expected {expectedRoom} {expectedPosition} facing {frame[9]} camera {frame[7]},{frame[8]} phase {frame[11]}.");
        }
        Require(capture.ReadByte() == -1 && visits.SequenceEqual([(road, default), (tree, EnemyRoomArrival.FromWarp(0x52)), (road, EnemyRoomArrival.FromWarp(0x17))]),
            "The actual arrivals should admit each room once without pretending to be an edge scroll.");
        var unloaded = Begin(new(0x7800, 0x2500), admitDestination: false);
        for (var tick = 0; tick < 30; tick++)
            unloaded.Tick(DPad.Up);
        Require(unloaded.Room.Address == road && unloaded.Destination is null && !unloaded.DoorwayActive,
            "An absent destination must not interrupt control or replace the current room.");
        return;

        Stream Open(string file) => File.OpenRead(Path.Combine(directory, file));

        LogicalRoomWalk Begin(WalkingPosition position, bool admitDestination)
        {
            var walk = new LogicalRoomWalk(walking, edges, warps,
                address => admitDestination && rooms.TryGetValue(address, out var item) ? item.Ground : null,
                rooms[road].Ground, position);
            walk.EnableGroundEffects(initialFacing: 1);
            walk.EnableTileDoorways(surfaces, room => rooms[room.Address].Tiles);
            return walk;
        }

        (LogicalRoomGround Ground, RoomMetatileMap Tiles) Load(LayoutAddress address)
        {
            var selected = tilesets.AgesRoom(address.Group, address.Index);
            var layout = layouts.Get(selected.Layout);
            using var properties = Open($"ages-metatiles-{MetatileProperties.Key(selected)}.ormt");
            var (collision, terrain) = MetatileProperties.Read(properties, game, selected).Compose(layout, address.Group >= 4);
            return (new(address, selected.Tileset, collision, terrain) { DungeonIndex = selected.DungeonIndex },
                new(layout, selected.CollisionIndex));
        }
    }

    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidDataException(problem);
    }
}

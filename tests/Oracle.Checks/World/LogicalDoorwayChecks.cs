using Oracle.Core;

internal static class LogicalDoorwayChecks
{
    internal static void Verify(string directory)
    {
        foreach (var (game, sourceRoom, tile, targetRoom, season, metatile, proof) in new (Game, byte, byte, byte, Season, byte, string)[]
        {
            (Game.Ages, 0x8d, 0x26, 0x24, default, 0xef, "ages-instant-doorway.orde"),
            (Game.Seasons, 0xd4, 0x54, 4, Season.Winter, 0xe8, "seasons-instant-doorway.orde"),
            (Game.Seasons, 0xd4, 0x54, 4, Season.Winter, 0xe8, "seasons-first-sword.orde"),
        })
            VerifyFixture(directory, game, sourceRoom, tile, targetRoom, season, metatile, proof);
    }

    private static void VerifyFixture(string directory, Game game, byte sourceRoom, byte tile, byte targetRoom,
        Season season, byte metatile, string proof)
    {
        var name = game.ToString().ToLowerInvariant();
        var source = new LayoutAddress(0, sourceRoom);
        var target = new LayoutAddress(4, targetRoom);
        using var tilesetBytes = Pack("orat");
        var tilesets = RoomTilesetCatalog.Read(tilesetBytes, game);
        using var layoutBytes = Pack("orly");
        var layouts = LayoutPack.Read(layoutBytes, game);
        using var walkBytes = Pack("orwk");
        var walking = GroundWalking.Read(walkBytes, game);
        using var edgeBytes = Pack("orst");
        var edges = OverworldEdges.Read(edgeBytes, game);
        using var warpBytes = Pack("orwp");
        var warps = WarpCatalog.Read(warpBytes, game);
        using var surfaceBytes = Pack("orws");
        var surfaces = WarpSurfaces.Read(surfaceBytes, game);
        var rooms = new[] { source, target }.ToDictionary(room => room, Load);

        var sourceTiles = rooms[source].Tiles;
        Require(sourceTiles.Layout.TileAt(tile & 15, tile >> 4) == metatile &&
            surfaces.Find(sourceTiles.CollisionIndex, metatile) == WarpSurface.Ordinary,
            "The original source door was not admitted as an ordinary tile warp.");
        if (game == Game.Seasons)
            Require(surfaces.Find(sourceTiles.CollisionIndex, 0xeb) == WarpSurface.Chimney,
                "Special chimneys must not be reinterpreted as ordinary doors.");

        using var trace = Open(proof);
        var native = DoorwayCapture.Read(trace);
        var fractional = !proof.Contains("first-sword", StringComparison.Ordinal);
        var position = new WalkingPosition((ushort)((((tile & 15) * 16 + 8) << 8) | (fractional ? 0x31 : 0)),
            (ushort)((((tile & 0xf0) + 11) << 8) | (fractional ? 0x19 : 0)));
        var walk = Begin(position);
        while (!native.Complete)
        {
            walk.Tick(native.Input);
            native.Verify(walk.Room.Address.Index, walk.Position, walk.Facing, walk.DoorwayActive);
        }
        var expected = fractional ? new WalkingPosition(0x7831, 0x9519) : new WalkingPosition(0x7800, 0x9500);
        Require(walk.Room.Address == target && walk.Position == expected,
            "The ordinary room runner did not reach the native walk-in landing.");

        if (fractional)
        {
            using var roundTripBytes = Open($"{name}-doorway-roundtrip.orde");
            var roundTrip = DoorwayCapture.Read(roundTripBytes);
            var roundTripWalk = Begin(position);
            while (!roundTrip.Complete)
            {
                roundTripWalk.Tick(roundTrip.Input);
                roundTrip.Verify(roundTripWalk.Room.Address.Index, roundTripWalk.Position, roundTripWalk.Facing, roundTripWalk.DoorwayActive);
            }
            var landing = new WalkingPosition((ushort)((((tile & 15) * 16 + 8) << 8) | 0x31),
                (ushort)((((tile & 0xf0) + 8) << 8) | 0x19));
            Require(roundTripWalk.Room.Address == source && roundTripWalk.Position == landing && roundTripWalk.Facing == 2,
                "The full return did not land outside facing South without bouncing back in.");
        }

        var unloaded = Begin(position, admitTarget: false);
        for (var tick = 0; tick < 5; tick++)
            unloaded.Tick(DPad.Down);
        for (var tick = 0; tick < 12; tick++)
            unloaded.Tick(DPad.Up);
        Require(unloaded.Room.Address == source && !unloaded.DoorwayActive && unloaded.Destination is null,
            "A target without generated room data should not be loaded or replace the active room.");

        LogicalRoomWalk Begin(WalkingPosition initial, bool admitTarget = true)
        {
            var runner = new LogicalRoomWalk(walking, edges, warps,
                address => admitTarget && rooms.TryGetValue(address, out var item) ? item.Ground : null, rooms[source].Ground, initial);
            runner.EnableTileDoorways(surfaces, room => rooms[room.Address].Tiles);
            return runner;
        }

        (LogicalRoomGround Ground, RoomMetatileMap Tiles) Load(LayoutAddress address)
        {
            var selected = game == Game.Seasons ? tilesets.SeasonsRoom(address.Group, address.Index, season)
                : tilesets.AgesRoom(address.Group, address.Index);
            var layout = layouts.Get(selected.Layout);
            using var properties = Open($"{name}-metatiles-{MetatileProperties.Key(selected)}.ormt");
            var (collision, terrain) = MetatileProperties.Read(properties, game, selected).Compose(layout, address.Group >= 4);
            return (new(address, selected.Tileset, collision, terrain), new(layout, selected.CollisionIndex));
        }

        Stream Open(string file) => File.OpenRead(Path.Combine(directory, file));
        Stream Pack(string suffix) => Open($"{name}.{suffix}");
    }

    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidDataException(problem);
    }
}

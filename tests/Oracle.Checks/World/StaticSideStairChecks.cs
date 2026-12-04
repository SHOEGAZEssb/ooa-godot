using Oracle.Core;
using System.Security.Cryptography;

internal static class StaticSideStairChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Ages;
        var source = new LayoutAddress(5, 0x25);
        var side = new LayoutAddress(7, 0x10);
        using var tileBytes = Open("ages.orat");
        var tileSets = RoomTilesetCatalog.Read(tileBytes, game);
        using var layoutBytes = Open("ages.orly");
        var layouts = LayoutPack.Read(layoutBytes, game);
        using var walkingBytes = Open("ages.orwk");
        var walking = GroundWalking.Read(walkingBytes, game);
        using var edgeBytes = Open("ages.orst");
        var edges = OverworldEdges.Read(edgeBytes, game);
        using var warpBytes = Open("ages.orwp");
        var warps = WarpCatalog.Read(warpBytes, game);
        using var surfaceBytes = Open("ages.orws");
        var surfaces = WarpSurfaces.Read(surfaceBytes, game);
        using var actorBytes = Open("ages.orob");
        var objects = RoomObjectCatalog.Read(actorBytes, game);
        using var motionBytes = Open("ages.orfl");
        var motion = ActorMotion.Read(motionBytes, game);
        var (ground, tiles) = Load(source);
        var (sideGround, _) = Load(side);
        Require(tiles.Layout.TileAt(0xc, 8) == 0x45 &&
            SideViewStairLink.Find(warps, surfaces, source, 0x8c, 0x45, tiles.CollisionIndex) is { } link &&
            link.Destination == side && link.ReturnAt(0x28) == new DirectRoomLanding(0x8c, 1) &&
            link.ReturnAt(0xa8) is null, "The original static stair or its exit quadrant changed.");

        var walk = Begin(includeSide: true);
        var rng = new OracleRandom(0x99b3);
        EnemyRoomArrival returned = default;
        ushort afterArrival = 0;
        (byte Slot, byte X, byte Y)[] spawns = [];
        walk.EnableEnemiesWithArrival((room, arrival, defeated) =>
        {
            var rows = arrival.WarpTile is null ? [] : objects.Select(room.Address.Group, room.Address.Index);
            var actors = RoomEnemyActors.Admit(room.Address, rows, motion, room.Collision, rng,
                arrival.Edge, defeated, warpArrivalTile: arrival.WarpTile);
            if (arrival.WarpTile is not null)
            {
                returned = arrival;
                afterArrival = rng.State;
                spawns = actors.Keese?.Actors.Select(actor =>
                    (actor.RoomSlot, (byte)(actor.Position.X >> 8), (byte)(actor.Position.Y >> 8))).ToArray() ?? [];
            }
            return actors;
        }, default);

        using var trace = new MemoryStream();
        using var writer = new BinaryWriter(trace);
        foreach (var (buttons, count) in new (DPad, int)[]
        {
            (DPad.Up, 15), (DPad.None, 2), (DPad.Down, 18), (DPad.Up, 21), (DPad.None, 22),
        })
        {
            for (var tick = 0; tick < count; tick++)
            {
                var active = walk.EnteringSideView || walk.LeavingSideView;
                walk.Tick(buttons);
                var phase = walk.EnteringSideView || walk.LeavingSideView ? (active ? 2 : 1) : 0;
                writer.Write([(byte)buttons, (byte)phase, walk.Room.Address.Group, walk.Room.Address.Index]);
                writer.Write(walk.Position.Y);
                writer.Write(walk.Position.X);
                writer.Write((byte)walk.Facing);
            }
        }
        var digest = Convert.ToHexString(SHA256.HashData(trace.ToArray())).ToLowerInvariant();
        Require(digest == "8681d8ad9c9594fcb89ef3ca3c9f887f72455c513a1f221da8c3940d67348fec", $"Static stair updates differ from native: {digest}.");
        Require(walk.Room.Address == source && !walk.InSideView && !walk.EnteringSideView &&
            walk.Position == new WalkingPosition(0xc880, 0x8880) && returned == EnemyRoomArrival.FromWarp(0x8c) &&
            walk.EnteredWarpTile == 0x8c && afterArrival == 0x136b &&
            spawns.SequenceEqual(new (byte, byte, byte)[] { (1, 0xb8, 0x58), (2, 0x98, 0x28), (3, 0xc8, 0x38) }),
            "The original static stair return did not suppress re-entry or re-admit the native Keese.");

        var missing = Begin(includeSide: false);
        for (var tick = 0; tick < 15; tick++)
            missing.Tick(DPad.Up);
        Require(!missing.EnteringSideView && missing.Room.Address == source, "A missing side room interrupted ordinary movement.");
        return;

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
        LogicalRoomWalk Begin(bool includeSide)
        {
            var runner = new LogicalRoomWalk(walking, edges, warps, _ => null, ground, new(0xc880, 0x9880));
            runner.EnableGroundEffects(initialFacing: 0);
            runner.EnableTileDoorways(surfaces, room => room.Address == source ? tiles : null);
            runner.EnableSideViewStairs(room => includeSide && room == side ? sideGround : null);
            return runner;
        }

        (LogicalRoomGround Ground, RoomMetatileMap Tiles) Load(LayoutAddress address)
        {
            var selected = tileSets.AgesRoom(address.Group, address.Index);
            var layout = layouts.Get(selected.Layout);
            using var properties = Open($"ages-metatiles-{MetatileProperties.Key(selected)}.ormt");
            var (collision, terrain) = MetatileProperties.Read(properties, game, selected).Compose(layout, true);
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

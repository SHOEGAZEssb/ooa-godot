using Oracle.Core;
using System.Security.Cryptography;

internal static class EnemyShutterChecks
{
    internal static void Verify(string directory)
    {
        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
        using var itemPack = Open("ages.orir");
        var itemDrops = ItemDropRules.Read(itemPack, Game.Ages);
        using var entryPack = Open("ages.orad");
        var entries = RoomEntryCatalog.Read(entryPack, Game.Ages);
        var room = entries.PastMakuInterior(0x0b);
        Require(itemDrops.EnemyProbability(0x32) == 0x6cc68f81ccaae3b2ul &&
            itemDrops.EnemyProbability(0x43) == 0xd2b2998824495049ul,
            "The original Keese and Gel drop-roll masks differ.");
        using var rulesPack = Open("ages.ores");
        using var objectPack = Open("ages.orob");
        var rules = DungeonShutterRules.Read(rulesPack);
        var objects = RoomObjectCatalog.Read(objectPack, Game.Ages);
        var address = new LayoutAddress(4, room.Layout.Index);
        var records = objects.Select(address.Group, address.Index).ToArray();
        var placements = rules.In(address, records).ToArray();
        Require(placements.SequenceEqual(new ShutterPlacement[]
        {
            new(0x0b, 7, ScreenEdge.Up, 0x78, 0xa0, 10, 8),
            new(0x0b, 0x50, ScreenEdge.Left, 0x7b, 0xa0, 8, 10),
        }), "Original enemy gate data differs.");

        var additional = new LayoutAddress(4, 0x0c);
        Require(rules.In(additional, objects.Select(additional.Group, additional.Index)).Single() ==
            new ShutterPlacement(0x0c, 7, ScreenEdge.Up, 0x78, 0xa0, 10, 8),
            "An additional native room did not resolve its shutter from objects.");

        using var collisionPack = Open($"ages-collision-{room.Variant}.orcl");
        var collision = RoomCollision.Read(collisionPack, Game.Ages, room);
        var roomDoors = new EnemyGateShutters(collision, placements);
        WalkingPosition? respawn = new WalkingPosition(0x0900, 0x5200);
        for (var tick = 1; tick <= 57; tick++)
        {
            var x = 9 + Math.Min(tick, 31);
            respawn = roomDoors.Tick(new WalkingPosition((ushort)(x << 8), 0x5200), respawn, tick >= 40 ? 0 : 3);
            Require(respawn == (tick < 16 ? new WalkingPosition(0x0900, 0x5200) : new WalkingPosition(0x1800, 0x5800)),
                $"The native entered-door checkpoint differs at update {tick}.");
            Require(roomDoors.MetatileAt(0x50) == (tick is >= 25 and < 51 ? 0x7b : 0xa0) &&
                roomDoors.Collisions[0x50] == (tick is >= 25 and < 57 ? 15 : 0) &&
                roomDoors.MetatileAt(7) == (tick < 51 ? 0x78 : 0xa0) &&
                roomDoors.Collisions[7] == (tick < 57 ? 15 : 0),
                $"The native gate tiles or solidity differ at update {tick}.");
        }
        Require(roomDoors.AllPassable && entries.MakuRoadFloor(true).Neighbor(room.Layout.Index, ScreenEdge.Up) == 8,
            "The original clear state or north neighbor differs.");

        using var layoutPack = Open("ages.orly");
        using var terrainPack = Open($"ages-terrain-{room.Variant}.ortr");
        using var walkingPack = Open("ages.orwk");
        using var warpPack = Open("ages.orwp");
        using var edgePack = Open("ages.orst");
        using var motionPack = Open("ages.orfl");
        using var tilePack = Open("ages.orat");
        using var surfacesPack = Open("ages.orsp");
        var selected = RoomTilesetCatalog.Read(tilePack, Game.Ages).AgesRoom(address.Group, address.Index);
        var surfaces = EnemySpawnSurfaces.Read(surfacesPack, Game.Ages);
        var layout = LayoutPack.Read(layoutPack, Game.Ages).Get(room.Layout);
        var ground = new LogicalRoomGround(address, room.Tileset, collision, RoomTerrain.Read(terrainPack, Game.Ages, room))
        {
            DungeonIndex = (byte)(room.Tileset.DungeonAndCollision & 15),
        };
        var walking = GroundWalking.Read(walkingPack, Game.Ages);
        var edges = OverworldEdges.Read(edgePack, Game.Ages);
        var warps = WarpCatalog.Read(warpPack, Game.Ages);
        var motion = ActorMotion.Read(motionPack, Game.Ages);
        VerifyLogicalDoors(partial: false);
        VerifyLogicalDoors(partial: true);

        void VerifyLogicalDoors(bool partial)
        {
            var walk = new LogicalRoomWalk(walking, edges, warps, _ => null, ground, new(0x0900, 0x5200));
            walk.EnableDungeonDoors(_ => new([], entries.EntryShuttersIn(layout).ToArray(), placements, partial), ScreenEdge.Right);
            var random = new OracleRandom(0xa2e3);
            walk.EnableEnemies((_, edge, defeated) => RoomEnemyActors.Admit(address, records, motion, collision,
                random, edge, defeated, tile => surfaces.CanSpawn(selected.CollisionIndex, layout, collision, tile)), default, ScreenEdge.Right);
            var gates = walk.EnemyGates!;
            for (var tick = 1; tick <= 30; tick++)
            {
                walk.Tick(DPad.Right);
                Require(gates.MetatileAt(0x50) == (tick < 25 ? 0xa0 : 0x7b) &&
                    gates.Collisions[0x50] == (tick < 25 ? 0 : 15) && gates.Collisions[7] == 15,
                    $"Logical room did not match the native shutter close at update {tick}.");
            }

            // Inject hits through the same shared hitbox used by the sword, independent of Link's approach.
            foreach (var actor in walk.Enemies!.Gels!.Actors)
                Require(actor.TrySword(new SwordBlade(actor.Position, 0, 0, 0xff)), "Test hit did not begin Gel defeat.");
            var cleared = 0;
            for (var tick = 1; tick <= 45; tick++)
            {
                walk.Tick(DPad.None);
                if (cleared == 0 && walk.Enemies.EnemyCount == 0)
                    cleared = tick;
                Require(gates.AllPassable == (!partial && cleared > 0 && tick >= cleared + 18),
                    $"Logical gates opened before the puff count or at the wrong delay: {tick}, clear {cleared}.");
            }
            Require(cleared > 0, "The original Gels did not finish their counted defeat parts.");
        }

        using var art = Open("ages-dungeon-shutters.orsh");
        var patches = ShutterArtwork.Read(art);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var (tile, pixels) in patches.OrderBy(entry => entry.Key))
        {
            hash.AppendData([tile]);
            hash.AppendData(pixels);
        }
        Require(Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant() ==
            "2cf54cc69ef9707ac4fbf707669b0e5224c71ef0dfa513dbeb7d2e0a5bf61a9f", "Original shutter metatile pixels differ.");
    }

    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidOperationException(problem);
    }
}

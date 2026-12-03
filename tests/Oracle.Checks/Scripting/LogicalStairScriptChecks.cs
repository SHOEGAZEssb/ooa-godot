using Oracle.Core;

internal static class LogicalStairScriptChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Ages;
        var address = new LayoutAddress(4, 9);
        using var entryPack = Open("ages.orad");
        using var tilesetPack = Open("ages.orat");
        using var layoutPack = Open("ages.orly");
        using var objectPack = Open("ages.orob");
        using var scriptPack = Open("ages.orsc");
        using var walkPack = Open("ages.orwk");
        using var edgePack = Open("ages.orst");
        using var warpPack = Open("ages.orwp");
        using var motionPack = Open("ages.orfl");
        using var proofPack = Open("ages-maku-push.orpb");
        using var surfacePack = Open("ages.orws");
        var entries = RoomEntryCatalog.Read(entryPack, game);
        var tilesets = RoomTilesetCatalog.Read(tilesetPack, game);
        var layouts = LayoutPack.Read(layoutPack, game);
        var selected = tilesets.AgesRoom(address.Group, address.Index);
        var layout = layouts.Get(selected.Layout);
        var objects = RoomObjectCatalog.Read(objectPack, game);
        var records = objects.Select(address.Group, address.Index).ToArray();
        var scripts = DungeonScriptCatalog.Read(scriptPack, game);
        var binding = objects.InitialFloorBlockTrigger(address, layout, scripts: scripts);
        Require(binding is { Placement.Tile: 0x2a, Placement.ReleaseThreshold: 1, Target: FloorBlockTriggerTarget.RoomScript },
            "The original block trigger and its following script were not linked from native objects.");
        var stairs = scripts.Admit(records).Single();
        Require(stairs is { Interaction: 0x20, Subtype: 1, Tile: 0x1a }, "The imported stair script did not retain its object position.");

        var walking = GroundWalking.Read(walkPack, game);
        var warps = WarpCatalog.Read(warpPack, game);
        var edges = OverworldEdges.Read(edgePack, game);
        var motion = ActorMotion.Read(motionPack, game);
        var proof = MakuPushCapture.Read(proofPack);
        var entry = entries.MakuPushRoom();
        using var collisionPack = Open($"ages-collision-{entry.Variant}.orcl");
        using var terrainPack = Open($"ages-terrain-{entry.Variant}.ortr");
        using var propertyPack = Open($"ages-metatiles-{MetatileProperties.Key(selected)}.ormt");
        var collision = RoomCollision.Read(collisionPack, game, entry);
        var terrain = RoomTerrain.Read(terrainPack, game, entry);
        var warpSurfaces = WarpSurfaces.Read(surfacePack, game);
        var properties = MetatileProperties.Read(propertyPack, game, selected);
        var ground = new LogicalRoomGround(address, selected.Tileset, collision, terrain) { DungeonIndex = selected.DungeonIndex };
        var destination = new LayoutAddress((byte)(proof.ArrivalRoom >> 8), (byte)proof.ArrivalRoom);
        var sideSelection = tilesets.AgesRoom(destination.Group, destination.Index);
        var sideRoom = entries.MakuRupeeRoom();
        using var sidePropertiesPack = Open($"ages-metatiles-{MetatileProperties.Key(sideSelection)}.ormt");
        using var sideCollisionPack = Open($"ages-collision-{sideRoom.Variant}.orcl");
        using var sideTerrainPack = Open($"ages-terrain-{sideRoom.Variant}.ortr");
        var (sideCollision, sideTerrain) = MetatileProperties.Read(sidePropertiesPack, game, sideSelection)
            .Compose(layouts.Get(sideSelection.Layout), largeLogicalGroup: true);
        Require(sideCollision.Tiles.SequenceEqual(RoomCollision.Read(sideCollisionPack, game, sideRoom).Tiles) &&
            sideTerrain.Types.SequenceEqual(RoomTerrain.Read(sideTerrainPack, game, sideRoom).Types),
            "Native side-room atlas properties lost the original ladder classes or collisions.");
        var sideGround = new LogicalRoomGround(destination, sideSelection.Tileset, sideCollision, sideTerrain);
        const int Source = 0x2a, Destination = 0x2b, Stair = 0x1a;

        for (var scenario = 0; scenario < proof.Traces.Count; scenario++)
        {
            var walk = new LogicalRoomWalk(walking, edges, warps, _ => null, ground, new(0x9600, 0x2800));
            walk.EnableGroundEffects(initialFacing: 1);
            walk.EnableTileDoorways(warpSurfaces, _ => new RoomWarpTiles(layout, selected.CollisionIndex));
            walk.EnableSideViewStairs(room => room == destination ? sideGround : null);
            walk.EnableFloorBlocks(_ => new(entries.FloorBlocksIn(layout).ToArray(),
                objects.BlockGatesIn(address).Select(gate => (int)gate.Tile).ToHashSet(), binding));
            walk.EnableEnemies((_, edge, defeated) => RoomEnemyActors.Admit(address, records, motion, collision,
                new OracleRandom(0x715a), edge, defeated), default, ScreenEdge.Right);
            walk.EnableRewards((_, tiles) => new(scripts, records, tiles, properties));

            var trace = proof.Traces[scenario];
            for (var tick = 0; tick < trace.Length; tick++)
            {
                var expected = trace[tick];
                walk.Tick(expected.Keys);
                Require(walk.Position == expected.Link && walk.MovingBlock?.Position == expected.Block &&
                    Tile(Source) == expected.Source && Tile(Destination) == expected.Destination && Tile(Stair) == expected.Stair &&
                    walk.Collisions[Source] == expected.SourceCollision && walk.Collisions[Destination] == expected.DestinationCollision &&
                    walk.Collisions[Stair] == expected.StairCollision && walk.RoomEnemyCount == expected.EnemyGate &&
                    (walk.RoomFlags & 0x80) == (expected.RoomFlags & 0x80) && walk.RewardPuffs.Any() == expected.Puff,
                    $"Native stair script mismatch scenario {scenario} update {tick + 1}: Link {walk.Position}, " +
                    $"block {walk.MovingBlock?.Position}, tiles {Tile(Source):x2}/{Tile(Destination):x2}/{Tile(Stair):x2}, " +
                    $"gate {walk.RoomEnemyCount}, flags {walk.RoomFlags:x2}, puff {walk.RewardPuffs.Any()}; expected {expected}.");
            }

            if (scenario == 0)
            {
                Require(walk.EnteringSideView && walk.Room.Address == address, "The original stair tile did not request its side-view warp.");
                walk.Tick(DPad.Up);
                Require(walk.EnteringSideView && !walk.InSideView, "The stair skipped the original handoff update.");
                walk.Tick(DPad.Up);
                Require(walk.InSideView && walk.Room.Address == destination && walk.Position == proof.ArrivalPosition &&
                    walk.Facing == proof.ArrivalFacing, "The original landing was not resolved from the warp tables.");

                for (var tick = 0; tick < 18; tick++)
                    walk.Tick(DPad.Down);
                Require(walk.Position == new WalkingPosition(0x2800, 0x1a00), "The generic visit did not use side-view ladder movement.");
                for (var tick = 0; tick < 21; tick++)
                    walk.Tick(DPad.Up);
                Require(walk.LeavingSideView && walk.Position == new WalkingPosition(0x2800, 0x0600),
                    "The original upward exit did not start at the clamped ladder edge.");
                for (var tick = 1; tick <= 17; tick++)
                {
                    walk.Tick(DPad.Right);
                    Require(walk.InSideView && walk.Position == new WalkingPosition(0x2800,
                        unchecked((ushort)(0x0600 - Math.Clamp(tick - 1, 0, 15) * 0x100))),
                        $"The original side-room walk-off differs at update {tick}.");
                }
                walk.Tick(DPad.None);
                Require(!walk.InSideView && walk.Room.Address == address && walk.Position == new WalkingPosition(0xa800, 0x1800) &&
                    walk.Facing == 1 && walk.PersistentRevealVisible && Tile(Stair) == 0x45 &&
                    Tile(Source) == 0x19 && Tile(Destination) == 0xa2 && !walk.RewardPuffs.Any(),
                    "The return didn't restore the native stair flag, fresh block state and arrival location.");
                walk.Tick(DPad.None);
                Require(!walk.EnteringSideView, "The original return suppresses the entered stair until Link leaves it.");
            }

            byte Tile(int index) => walk.ChangedTiles.GetValueOrDefault(index, layout.TileAt(index & 15, index >> 4));
        }

        // A cleared save exits the original script immediately instead of replaying the reveal.
        Require(stairs.Tick(enemyCount: 0, roomFlags: 0x80).Count == 0 && stairs.Complete,
            "The saved room flag did not stop the original staircase script.");
        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }

    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidDataException(problem);
    }
}

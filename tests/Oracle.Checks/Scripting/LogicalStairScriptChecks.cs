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
        var entries = RoomEntryCatalog.Read(entryPack, game);
        var selected = RoomTilesetCatalog.Read(tilesetPack, game).AgesRoom(address.Group, address.Index);
        var layout = LayoutPack.Read(layoutPack, game).Get(selected.Layout);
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
        var properties = MetatileProperties.Read(propertyPack, game, selected);
        var ground = new LogicalRoomGround(address, selected.Tileset, collision, terrain) { DungeonIndex = selected.DungeonIndex };
        const int Source = 0x2a, Destination = 0x2b, Stair = 0x1a;

        for (var scenario = 0; scenario < proof.Traces.Count; scenario++)
        {
            var walk = new LogicalRoomWalk(walking, edges, warps, _ => null, ground, new(0x9600, 0x2800));
            walk.EnableGroundEffects(initialFacing: 1);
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

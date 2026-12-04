using Oracle.Core;

internal static class RoomTileSequenceChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Ages;
        var address = new LayoutAddress(1, 0x38);
        using var entryBytes = Open("ages.orad");
        var entries = RoomEntryCatalog.Read(entryBytes, game);
        var entry = entries.PastMakuTree();
        var recipe = entries.TileSequenceIn(address.Group, address.Index) ??
            throw new InvalidDataException("Missing the native tile sequence.");
        using var collisionBytes = Open("ages-collision-20.orcl");
        using var terrainBytes = Open("ages-terrain-20.ortr");
        using var tilesetBytes = Open("ages.orat");
        var collision = RoomCollision.Read(collisionBytes, game, entry);
        var terrain = RoomTerrain.Read(terrainBytes, game, entry);
        var choice = RoomTilesetCatalog.Read(tilesetBytes, game).AgesRoom(address.Group, address.Index);
        var room = new LogicalRoomGround(address, choice.Tileset, collision, terrain);
        using var walking = Open("ages.orwk");
        using var edges = Open("ages.orst");
        using var warps = Open("ages.orwp");
        var runner = new LogicalRoomWalk(GroundWalking.Read(walking, game), OverworldEdges.Read(edges, game),
            WarpCatalog.Read(warps, game), _ => null, room, new(0x5000, 0x6800));

        var random = new OracleRandom(0x715a);
        var expectedRandom = new OracleRandom(0x715a);
        runner.EnableTileSequences(roomAddress => entries.TileSequenceIn(roomAddress.Group, roomAddress.Index), random);
        Require(runner.TileSequence is null && runner.TryStartTileSequence() && !runner.TryStartTileSequence(),
            "The imported event must start only once per room visit.");
        int[] displacement = [-2, -1, 1, 2];
        for (var tick = 1; tick <= 110; tick++)
        {
            runner.Tick(DPad.None);
            var expectedAge = (tick - 1) % 30;
            (int X, int Y) expectedShake = default;
            if (expectedAge < recipe.ShakeUpdates)
            {
                var y = displacement[expectedRandom.Next().Output & 3];
                var x = displacement[expectedRandom.Next().Output & 3];
                expectedShake = (x, y);
            }
            Require(runner.TileSequence?.Stage == Math.Min(3, (tick - 1) / 30) &&
                (runner.Collisions[0x74] == 0) == (tick >= 31) &&
                (runner.Collisions[0x73] == 0) == (tick >= 91) &&
                runner.RoomFlags == (tick >= 91 ? recipe.CompletionFlag : 0) &&
                runner.ScreenShakeOffset == expectedShake && random.State == expectedRandom.State,
                $"The shared event did not produce the native stage, collision, shake or completion at tick {tick}.");
        }
        // Reload through the same admission path. A completed recipe publishes only its permanent tiles.
        runner.EnableTileSequences(roomAddress => entries.TileSequenceIn(roomAddress.Group, roomAddress.Index), random);
        var before = random.State;
        runner.Tick(DPad.None);
        Require(runner.TileSequence is { Complete: true, Puffs.Count: 0 } &&
            runner.Collisions[0x73..0x77].SequenceEqual(new byte[4]) &&
            runner.ScreenShakeOffset == (0, 0) && random.State == before && !runner.TryStartTileSequence() &&
            runner.RoomFlagsAt(new(2, address.Index)) == 0, "Restoring the event replayed effects or leaked to another logical room.");

        var progress = new RoomProgress();
        progress.Merge(address, recipe.CompletionFlag);
        var freshTiles = new RoomTileState(collision);
        var freshVisit = new RoomTileSequenceVisit();
        freshVisit.Enter(recipe with { Group = 2 }, progress, () => freshTiles);
        Require(freshVisit.Sequence is null && freshTiles.Collisions[0x73] != 0,
            "The completion for one logical address changed its alternate layout.");
        freshVisit.Enter(recipe, progress, () => freshTiles);
        Require(freshVisit.Sequence is { Complete: true, Puffs.Count: 0 } &&
            freshTiles.Collisions[0x73..0x77].SequenceEqual(new byte[4]),
            "Re-entry did not restore the gate to a fresh tile buffer.");
        return;

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }

    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidDataException(problem);
    }
}

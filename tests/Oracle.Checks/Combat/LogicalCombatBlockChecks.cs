using Oracle.Core;

internal static class LogicalCombatBlockChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Ages;
        var address = new LayoutAddress(4, 6);
        using var itemPack = Open("ages.orir");
        var itemDrops = ItemDropRules.Read(itemPack, Game.Ages);
        using var entryPack = Open("ages.orad");
        using var layoutPack = Open("ages.orly");
        using var objectPack = Open("ages.orob");
        using var doorPack = Open("ages.ores");
        using var motionPack = Open("ages.orfl");
        using var walkPack = Open("ages.orwk");
        using var edgePack = Open("ages.orst");
        using var warpPack = Open("ages.orwp");
        using var artPack = Open("ages-stalfos.orst");
        var entries = RoomEntryCatalog.Read(entryPack, game);
        var room = entries.PastMakuInterior(address.Index);
        var layout = LayoutPack.Read(layoutPack, game).Get(room.Layout);
        var objects = RoomObjectCatalog.Read(objectPack, game);
        var records = objects.Select(address.Group, address.Index).ToArray();
        var trigger = objects.InitialFloorBlockTrigger(address, layout);
        var shutters = DungeonShutterRules.Read(doorPack).In(address, records).ToArray();
        var blocks = entries.FloorBlocksIn(layout).ToArray();
        Require(trigger is { Placement.Tile: 0x7a, Placement.ReleaseThreshold: 1, AfterShutters: true } &&
            shutters.Length == 2 && blocks.Any(block => block.Source == 0x7a && (block.Allowed & DPad.Up) != 0),
            $"Native Stalfos room block and gates: {trigger}, shutters {shutters.Length}, blocks {string.Join(", ", blocks)}.");

        using var collisionPack = Open($"ages-collision-{room.Variant}.orcl");
        using var terrainPack = Open($"ages-terrain-{room.Variant}.ortr");
        var collision = RoomCollision.Read(collisionPack, game, room);
        var ground = new LogicalRoomGround(address, room.Tileset, collision, RoomTerrain.Read(terrainPack, game, room))
        {
            DungeonIndex = (byte)(room.Tileset.DungeonAndCollision & 15),
        };
        var motion = ActorMotion.Read(motionPack, game);
        var body = StalfosCapture.Read(artPack).Contact;
        var walk = new LogicalRoomWalk(GroundWalking.Read(walkPack, game), OverworldEdges.Read(edgePack, game),
            WarpCatalog.Read(warpPack, game), _ => null, ground, new(0xa800, 0x8800));
        walk.EnableGroundEffects(initialFacing: 0);
        walk.EnableDungeonDoors(_ => new([], entries.EntryShuttersIn(layout).ToArray(), shutters, EnemyCountIsPartial: true));
        walk.EnableFloorBlocks(_ => new(blocks, new HashSet<int> { 0x7a }, trigger));
        walk.EnableEnemies((_, edge, defeated) => RoomEnemyActors.Admit(address, records, motion, collision, new OracleRandom(0xc27e),
            edge, defeated, stalfosBody: body, itemDrops: itemDrops), body);
        for (var tick = 0; tick < 30; tick++)
            walk.Tick(DPad.Up);
        Require(walk.RoomEnemyCount == 3 && walk.MovingBlock is null && Tile(0x7a) == 0x1d && walk.Collisions[0x8e] == 15,
            "The live enemies did not hold the native block and shutter closed.");

        foreach (var actor in walk.Enemies!.Stalfos!.Actors)
            Require(walk.Enemies.TrySword(new SwordBlade(actor.Position, 0, 0, 0xfe), walk.Position, body), "Test hit missed a live Stalfos.");
        var movedAt = 0;
        var clearedAt = 0;
        var allOpenAt = 0;
        for (var tick = 1; tick <= 125; tick++)
        {
            walk.Tick(DPad.Up);
            if (movedAt == 0 && walk.MovingBlock is not null)
            {
                Require(walk.Enemies.EnemyCount == 0 && walk.RoomEnemyCount == 1, "The block moved before both defeat effects finished.");
                movedAt = tick;
            }
            if (clearedAt == 0 && walk.RoomEnemyCount == 0)
                clearedAt = tick;
            if (allOpenAt == 0 && walk.EnemyGates!.AllPassable)
                allOpenAt = tick;
        }
        Require(movedAt > 0 && clearedAt == movedAt + 30 && allOpenAt == clearedAt + 18 &&
            Tile(0x7a) == 0xa0 && walk.Collisions[0x8e] == 0,
            $"Native trigger/gate order differed: move {movedAt}, clear {clearedAt}, shutters {allOpenAt}, source {Tile(0x7a):x2}.");

        byte Tile(int index) => walk.ChangedTiles.GetValueOrDefault(index, layout.TileAt(index & 15, index >> 4));
        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }

    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidDataException(problem);
    }
}

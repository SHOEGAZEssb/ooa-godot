using System.Security.Cryptography;
using Oracle.Core;

internal static class MakuShutterChecks
{
    internal static void Verify(string directory)
    {
        using var entryPack = Open("ages.orad");
        var entries = RoomEntryCatalog.Read(entryPack, Game.Ages);
        var entry = entries.PastMakuInterior();
        using var capturePack = Open("ages-maku-shutter.orgw");
        using var walkingPack = Open("ages.orwk");
        using var collisionPack = Open($"ages-collision-{entry.Variant}.orcl");
        using var terrainPack = Open($"ages-terrain-{entry.Variant}.ortr");
        var capture = ShutterCapture.Read(capturePack);
        Require(Hash(capture.Trace) == "4544e20b29816a2cb194c59f608853cc1f0669977c9c9b275017e0adc4a98313",
            "Wrong original shutter trace.");
        Require(Hash(capture.Patches.SelectMany(patch => patch).Concat(capture.Block).ToArray()) ==
            "ba315e536b09021dfad81d42dacbb776eae7225f07b7c6ef1da2d1f08c5b207d", "Wrong original shutter pixels.");
        var rule = entries.BlockShutterFor(entry.Layout.Index)
            ?? throw new InvalidDataException("The generated catalog did not supply the room rule.");
        Require(rule.Room == 0x0c && rule.Push.Source == 0x47 && rule.Destination == 0x37 &&
            rule.Direction == ScreenEdge.Up && rule.DoorTile == 7 &&
            entries.BlockShutterFor(0x0d) is null, "Wrong original room composition.");
        using var nativeObjects = Open("ages.orob");
        using var nativeDoorRules = Open("ages.ores");
        using var layouts = Open("ages.orly");
        using var eastPack = Open("ages.orst");
        using var warpPack = Open("ages.orwp");
        using var actorPack = Open("ages.orfl");
        const Game game = Game.Ages;
        var objects = RoomObjectCatalog.Read(nativeObjects, game);
        var doors = EnemyShutterRules.Read(nativeDoorRules);
        var layout = LayoutPack.Read(layouts, game).Get(entry.Layout);
        var address = new LayoutAddress(4, entry.Layout.Index);
        var records = objects.Select(address.Group, address.Index).ToArray();
        var binding = objects.InitialBlockShutterTrigger(address, layout);
        Require(binding is { Placement.Tile: 0x47, Placement.ReleaseThreshold: 1 } &&
            doors.In(address, records).Single().Tile == rule.DoorTile &&
            objects.InitialBlockShutterTrigger(new(4, 6), layout) is null,
            "The native block and shutter records did not resolve through the shared admission.");
        var walking = GroundWalking.Read(walkingPack, game);
        var collision = RoomCollision.Read(collisionPack, game, entry);
        var terrain = RoomTerrain.Read(terrainPack, game, entry);
        var ground = new LogicalRoomGround(address, entry.Tileset, collision, terrain)
        {
            DungeonIndex = (byte)(entry.Tileset.DungeonAndCollision & 15),
        };
        var walk = new LogicalRoomWalk(walking, OverworldEdges.Read(eastPack, game), WarpCatalog.Read(warpPack, game), _ => null,
            ground, new WalkingPosition(0x7800, 0xa600));
        walk.EnableGroundEffects(initialFacing: 0);
        walk.EnableDungeonDoors(_ => new([], entries.EntryShuttersIn(layout).ToArray(), doors.In(address, records).ToArray(),
            EnemyCountIsPartial: true));
        walk.EnableFloorBlocks(_ => new(entries.FloorBlocksIn(layout).ToArray(),
            objects.BlockGatesIn(address).Select(gate => (int)gate.Tile).ToHashSet(), binding));
        var motion = ActorMotion.Read(actorPack, game);
        walk.EnableEnemies((_, edge, defeated) => RoomEnemyActors.Admit(address, records, motion, collision,
            new OracleRandom(0x715a), edge, defeated), default, ScreenEdge.Up);

        var room = new BlockShutter(walking, collision, terrain,
            new WalkingPosition(0x7800, 0xa600), facing: 0, rule);
        for (var tick = 0; tick < ShutterCapture.FrameCount; tick++)
        {
            var frame = capture.Trace.AsSpan(tick * ShutterCapture.RecordSize, ShutterCapture.RecordSize);
            room.Tick((DPad)frame[0]);
            var (x, y) = room.Movement.Position;
            ReadOnlySpan<byte> actual = [(byte)y, (byte)(y >> 8), (byte)x, (byte)(x >> 8),
                room.SourceMetatile, room.DestinationMetatile, room.DoorMetatile,
                room.Collisions[rule.DoorTile], room.EnemyGate, (byte)(room.Movement.EdgeRequest == ScreenEdge.Up ? 1 : 0)];
            Require(frame[1..].SequenceEqual(actual), $"Native north shutter at tick {tick + 1} differs.");
            walk.Tick((DPad)frame[0]);
            var (logicalX, logicalY) = walk.Position;
            ReadOnlySpan<byte> admitted = [(byte)logicalY, (byte)(logicalY >> 8), (byte)logicalX, (byte)(logicalX >> 8),
                Metatile(rule.Push.Source), Metatile(rule.Destination), Metatile(rule.DoorTile),
                walk.Collisions[rule.DoorTile], (byte)(walk.RoomEnemyCount ?? 255)];
            Require(frame[1..^1].SequenceEqual(admitted),
                $"Shared room trigger at update {tick + 1}: expected {Convert.ToHexString(frame[1..^1])}, got {Convert.ToHexString(admitted)}.");
        }

        byte Metatile(int tile) => walk.ChangedTiles.GetValueOrDefault(tile, layout.TileAt(tile & 15, tile >> 4));
        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }

    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidOperationException(problem);
    }
}

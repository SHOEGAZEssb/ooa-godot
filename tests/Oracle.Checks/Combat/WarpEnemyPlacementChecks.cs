using Oracle.Core;

internal static class WarpEnemyPlacementChecks
{
    internal static void Verify(string directory)
    {
        VerifyKeese(Game.Ages, new(5, 0x25), 0x8c, 0x99b3, 0, 0x136b, [(1, 0xb8, 0x58), (2, 0x98, 0x28), (3, 0xc8, 0x38)]);
        VerifyKeese(Game.Ages, new(5, 0x25), 0xff, 0x99b3, 0, 0x136b, [(1, 0xb8, 0x58), (2, 0xc8, 0x68), (3, 0x98, 0x28)]);
        VerifyKeese(Game.Ages, new(5, 0x25), 0x8c, 0x9983, 4, 0xdf70, [(1, 0x78, 0x18), (3, 0x88, 0x48)]);
        VerifyKeese(Game.Seasons, new(4, 7), 0x79, 0x715a, 0, 0x745f, [(1, 0x88, 0x48), (2, 0x18, 0x28), (3, 0x48, 0x68)]);

        VerifySideFlight();

        const Game game = Game.Ages;
        var address = new LayoutAddress(0, 0x42);
        var (choice, layout, collision, records, motion) = Load(game, address);
        using var surfaceBytes = Open("ages.orsp");
        var surfaces = EnemySpawnSurfaces.Read(surfaceBytes, game);
        using var redBytes = Open("ages-sword-moblin-red.orsm");
        using var tektiteBytes = Open("ages-tektite.ortk");
        var random = new OracleRandom(0x99b3);
        var mixed = RoomEnemyActors.Admit(address, records, motion, collision, random,
            tileAllowed: tile => surfaces.CanSpawn(choice.CollisionIndex, layout, collision, tile),
            redMoblin: SwordMoblinResources.Read(redBytes, game), tektite: TektiteResources.Read(tektiteBytes, game),
            warpArrivalTile: 0x66);
        var tektites = mixed.Tektites.Select(actor => ((byte)(actor.Position.X >> 8), (byte)(actor.Position.Y >> 8)));
        Require(mixed.EnemyCount == 4 && tektites.SequenceEqual(new (byte, byte)[] { (0x08, 0x68), (0x88, 0x08) }) &&
            random.State == 0x136b, "Mixed placement did not preserve the original fixed reservations and random warp spawns.");
        return;

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));

        void VerifyKeese(Game rom, LayoutAddress room, byte landing, ushort seed, byte defeated, ushort after,
            (byte Slot, byte X, byte Y)[] expected)
        {
            var (_, _, roomCollision, rows, activity) = Load(rom, room);
            var rng = new OracleRandom(seed);
            var actors = RoomEnemyActors.Admit(room, rows, activity, roomCollision, rng,
                defeated: defeated, warpArrivalTile: landing);
            Require(actors.EnemyCount == expected.Length && actors.Keese is { } flock &&
                flock.Actors.Select(actor => Row(actor.RoomSlot, actor.Position)).SequenceEqual(expected) &&
                rng.State == after, $"Native entry placement differs for {rom} {room} at ${landing:x2}: " +
                $"count={actors.EnemyCount}, RNG={rng.State:x4}, positions={string.Join(", ", actors.Keese?.Actors.Select(actor => Row(actor.RoomSlot, actor.Position)) ?? [])}.");
        }

        void VerifySideFlight()
        {
            var room = new LayoutAddress(7, 0x10);
            var (_, _, roomCollision, rows, activity) = Load(Game.Ages, room);
            var rng = new OracleRandom(0x99b3);
            var actors = RoomEnemyActors.Admit(room, rows, activity, roomCollision, rng, warpArrivalTile: 0x02);
            Require(actors.EnemyCount == 3 && rng.State == 0x136b, "The side corridor did not admit its native flight group.");
            var flock = actors.Keese!;
            Require(flock.Actors.Select(actor => Row(actor.RoomSlot, actor.Position)).SequenceEqual(
                new (byte, byte, byte)[] { (1, 0xb8, 0x58), (2, 0xc8, 0x68), (3, 0x98, 0x28) }),
                "Native side-view Keese placement changed.");
            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            for (var tick = 0; tick < 650; tick++)
            {
                flock.Tick(tick);
                writer.Write(rng.State);
                foreach (var actor in flock.Actors)
                {
                    writer.Write(actor.Position.Y);
                    writer.Write(actor.Position.X);
                    writer.Write([(byte)actor.State, (byte)actor.Timer, (byte)actor.Angle,
                        actor.Pose == 0 ? (byte)0xdf : (byte)0x5e, (byte)actor.PoseTimer]);
                }
            }
            var digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(trace.ToArray())).ToLowerInvariant();
            Require(digest == "f2e849e8d842314cc0231d8f845efd3c50780597c8014c481dff42ca7bf7561f",
                $"Side-view flight differs from the original 650 updates: {digest}.");
        }

        (RoomTilesetSelection Choice, RoomLayout Layout, RoomCollision Collision, RoomObjectRecord[] Records, ActorMotion Motion)
            Load(Game rom, LayoutAddress room)
        {
            var name = rom.ToString().ToLowerInvariant();
            using var tileBytes = Open($"{name}.orat");
            var tilesets = RoomTilesetCatalog.Read(tileBytes, rom);
            var selected = rom == Game.Ages ? tilesets.AgesRoom(room.Group, room.Index)
                : tilesets.SeasonsRoom(room.Group, room.Index, Season.Spring);
            using var layouts = Open($"{name}.orly");
            var roomLayout = LayoutPack.Read(layouts, rom).Get(selected.Layout);
            using var properties = Open($"{name}-metatiles-{MetatileProperties.Key(selected)}.ormt");
            var roomCollision = MetatileProperties.Read(properties, rom, selected).Compose(roomLayout, room.Group >= 4).Collision;
            using var objectBytes = Open($"{name}.orob");
            using var motionBytes = Open($"{name}.orfl");
            return (selected, roomLayout, roomCollision, RoomObjectCatalog.Read(objectBytes, rom).Select(room.Group, room.Index).ToArray(),
                ActorMotion.Read(motionBytes, rom));
        }
    }

    private static (byte Slot, byte X, byte Y) Row(byte slot, WalkingPosition position)
        => (slot, (byte)(position.X >> 8), (byte)(position.Y >> 8));

    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidDataException(problem);
    }
}

using System.Security.Cryptography;
using Oracle.Core;

internal static class KeeseChecks
{
    internal static void Verify(string directory)
    {
        using var catalogBytes = Open("ages.orad");
        var catalog = RoomEntryCatalog.Read(catalogBytes, Game.Ages);
        var entry = catalog.PastMakuInterior(0x0a);
        using var nativeObjects = Open("ages.orob");
        var rule = RoomObjectCatalog.Read(nativeObjects, Game.Ages).RandomEnemyGroups(new(4, entry.Layout.Index)).Single();
        Require(rule is { Count: 3, Enemy: 0x32, Subtype: 0, CanSpawnOnSolids: true },
            "The original random object slot did not import three common Keese.");
        using var collisions = Open($"ages-collision-{entry.Variant}.orcl");
        using var flying = Open("ages.orfl");
        using var art = Open("ages-keese.orke");
        var proof = KeeseArtwork.Read(art);
        Require(Hash(proof.Trace) == "fc8a9ee276f5ffaf62b5de418e4299f1e36b7dbc6aa165abbc0dd91a549e46df",
            "Wrong original Keese trace.");
        Require(Hash(proof.Poses.SelectMany(pose => pose).ToArray()) ==
            "f281a69f439508fad10c131a6b7efac4e3a52615a4bf253c67f4f9820fdcb1f6", "Wrong original Keese PPU poses.");
        var motion = ActorMotion.Read(flying, Game.Ages);
        var room = RoomCollision.Read(collisions, Game.Ages, entry);
        var random = new OracleRandom(0x715a);
        using var objectBytes = Open("ages.orob");
        var objects = RoomObjectCatalog.Read(objectBytes, Game.Ages);
        var roster = RoomEnemyActors.Admit(new(4, entry.Layout.Index), objects.Select(4, entry.Layout.Index),
            motion, room, random, ScreenEdge.Up);
        var flock = roster.Keese ?? throw new InvalidDataException("Room object data did not admit its ordinary random Keese.");
        Require(roster.EnemyCount == 3, "The complete Keese room must expose its initial count.");
        WalkingPosition[] spawns = [new(0x8800, 0x4800), new(0x1800, 0x2800), new(0x4800, 0x6800)];
        Require(flock.Actors.Select(actor => actor.Position).SequenceEqual(spawns), "Native random Keese position differs.");
        Require(random.State == 0x745f, "Native room shuffle changed.");

        for (var tick = 0; tick < KeeseArtwork.Frames; tick++)
        {
            var expected = proof.Trace.AsSpan(tick * 29, 29);
            flock.Tick();
            for (var index = 0; index < flock.Actors.Count; index++)
            {
                var actor = flock.Actors[index];
                var (x, y) = actor.Position;
                ReadOnlySpan<byte> actual = [(byte)y, (byte)(y >> 8), (byte)x, (byte)(x >> 8),
                    (byte)actor.State, (byte)actor.Timer, (byte)actor.Angle, actor.Pose == 0 ? (byte)0xdf : (byte)0x5e,
                    (byte)actor.PoseTimer];
                var sample = expected.Slice(2 + index * 9, 9);
                Require(actual.SequenceEqual(sample), $"Keese {index} at tick {tick}: native {Convert.ToHexString(sample)}, rewrite {Convert.ToHexString(actual)}.");
            }
            Require(random.State == (expected[0] | expected[1] << 8), $"Keese RNG differs at tick {tick}.");
        }
        CheckContact(0x9080, "5f97941797306d4868ae201dd7b6ca40611a38e382fa38fa0d481f190b844f35");
        CheckContact(0x9480, "d502bfcbf1f27d95b5d2e889895ac3b80085e2ee60347ff8a464318c2234bad9");

        void CheckContact(ushort startX, string digest)
        {
            using var bytes = new MemoryStream();
            using var trace = new BinaryWriter(bytes);
            using var walkPack = Open("ages.orwk");
            var walking = GroundWalking.Read(walkPack, Game.Ages);
            var position = new WalkingPosition(startX, 0x4880);
            var vitality = new LinkVitality();
            var encounter = new KeeseFlock(motion, room, new OracleRandom(0x715a), ScreenEdge.Up, rule);
            encounter.Tick();
            for (var tick = 0; tick < 18; tick++)
            {
                vitality.BeginTick();
                if (vitality.Knockback != 0)
                    position = vitality.ApplyRoomKnockback(Game.Ages, 0x0a, large: true, outdoors: false,
                        walking, position, walking.ScanWalls(position, room.Tiles));
                encounter.Tick();
                encounter.TryContact(proof.Contact, vitality, position);
                trace.Write(position.Y);
                trace.Write(position.X);
                trace.Write((byte)vitality.Health);
                trace.Write(vitality.PendingDamage);
                trace.Write((byte)vitality.Invulnerability);
                trace.Write(vitality.KnockbackAngle);
                trace.Write((byte)vitality.Knockback);
            }
            Require(Hash(bytes.ToArray()) == digest, $"Keese contact trace differs for x={startX:x4}.");
        }
        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }

    internal static void VerifyFixed(string directory)
    {
        using var catalogBytes = Open("seasons.orad");
        var catalog = RoomEntryCatalog.Read(catalogBytes, Game.Seasons);
        var entry = catalog.FirstSwordEntranceRoom();
        using var objectBytes = Open("seasons.orob");
        var objects = RoomObjectCatalog.Read(objectBytes, Game.Seasons);
        var source = objects.Select(4, entry.Layout.Index).ToArray();
        var placements = objects.FixedEnemies(4, entry.Layout.Index, 0x32, 0).ToArray();
        WalkingPosition[] spawns = [new(0x4800, 0x0800), new(0x5800, 0x0800), new(0x4800, 0x1800), new(0x5800, 0x1800)];
        Require(placements.Select(actor => actor.Position).SequenceEqual(spawns), "Native fixed Keese positions differ.");
        using var collisions = Open($"seasons-collision-{entry.Variant}.orcl");
        using var flying = Open("seasons.orfl");
        using var capture = Open("seasons-first-sword.orfk");
        var proof = FixedKeeseCapture.Read(capture);
        Require(proof.Frames == 400 && Hash(proof.Trace) == "0ac1bbcdb207121001e3e737db14b64e4475d109d6fda0b7a87fc70abd7404db",
            "Wrong original fixed Keese trace.");
        Require(Hash(proof.Poses.SelectMany(pose => pose).ToArray()) ==
            "f281a69f439508fad10c131a6b7efac4e3a52615a4bf253c67f4f9820fdcb1f6", "Wrong original Seasons Keese poses.");
        var motion = ActorMotion.Read(flying, Game.Seasons);
        var room = RoomCollision.Read(collisions, Game.Seasons, entry);
        var random = new OracleRandom(proof.Seed);
        var roster = RoomEnemyActors.Admit(new(4, entry.Layout.Index), source, motion, room, random);
        var flock = roster.Keese ?? throw new InvalidDataException("Room object data did not admit its fixed Keese.");
        Require(roster.EnemyCount == 4, "The complete fixed Keese room must expose its initial count.");
        var unhandled = source.Append(new RoomObjectRecord(RoomObjectKind.FixedEnemy, 0x43, 0, 0x48, 0x48, 0, 0, 255, RoomObjectEvent.Any, false));
        var mixed = RoomEnemyActors.Admit(new(4, entry.Layout.Index), unhandled, motion, room, random);
        Require(mixed.HasUnsupportedEnemies && mixed.EnemyCount is null && mixed.Keese is null,
            "Incomplete supports must not create a partial encounter or a false clear.");
        Require(RoomEnemyActors.Admit(new(4, 0), [], motion, room, random).EnemyCount == 0,
            "An actually empty object list should expose a zero initial enemy count.");
        Require(random.State == proof.Seed, "Fixed enemies must not shuffle spawn positions.");
        for (var frame = 0; frame < proof.Frames; frame++)
        {
            roster.Tick(frame);
            proof.Verify(frame, flock, random);
        }

        var memory = new RoomEnemyMemory();
        memory.Enter(entry.Layout.Index);
        memory.Defeat(entry.Layout.Index, 3);
        using var nativeOrder = new MemoryStream();
        var remembered = memory.Enter(entry.Layout.Index);
        nativeOrder.WriteByte(remembered);
        WritePlacements(remembered);
        for (byte roomId = 0x10; roomId < 0x18; roomId++)
            memory.Enter(roomId);
        WritePlacements(memory.Enter(entry.Layout.Index));
        Require(nativeOrder.ToArray().SequenceEqual(proof.RoomMemoryTrace), "The fixed Keese roster differs from native re-entry and eviction.");

        void WritePlacements(byte defeated)
        {
            var state = RoomEnemyActors.Admit(new(4, entry.Layout.Index), source, motion, room, random, defeated: defeated);
            foreach (var actor in state.Keese!.Actors)
                nativeOrder.Write([actor.RoomSlot, (byte)(actor.Position.X >> 8), (byte)(actor.Position.Y >> 8)]);
        }

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }

    internal static void VerifySword(string directory)
    {
        using var entryPack = Open("ages.orad");
        var catalog = RoomEntryCatalog.Read(entryPack, Game.Ages);
        var room = catalog.PastMakuInterior(0x0a);
        using var nativeObjects = Open("ages.orob");
        var rule = RoomObjectCatalog.Read(nativeObjects, Game.Ages).RandomEnemyGroups(new(4, room.Layout.Index)).Single();
        using var collisionPack = Open($"ages-collision-{room.Variant}.orcl");
        using var motionPack = Open("ages.orfl");
        using var keesePack = Open("ages-keese.orke");
        using var swordPack = Open("ages-link-swing.orsw");
        using var smokePack = Open("ages-enemy-defeat.ordp");
        var proof = KeeseArtwork.Read(keesePack);
        var sword = LinkSwordArtwork.Read(swordPack, Game.Ages);
        var smoke = DeathPuffArtwork.Read(smokePack, Game.Ages);
        using var swordPixels = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (var direction = 0; direction < 4; direction++)
        for (var phase = 0; phase < 4; phase++)
            swordPixels.AppendData(sword.RenderRgba(direction, phase));
        Require(Convert.ToHexString(swordPixels.GetHashAndReset()).ToLowerInvariant() ==
            "2203dedcfaf72922b30c1880f6410c3144af3771920738bd77f7210012fe0237", "Wrong original Ages sword pixels.");
        using var puffPixels = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (var frame = 0; frame < DeathPuffArtwork.FrameCount; frame++)
        for (var palette = 0; palette < 2; palette++)
            puffPixels.AppendData(smoke.RenderRgba(frame, palette));
        Require(Convert.ToHexString(puffPixels.GetHashAndReset()).ToLowerInvariant() ==
            "b3e28e3e1d88e157057d030ab18f7000cf01f090b58a8e0cc6c1a01688315eb9", "Wrong original Ages smoke pixels.");
        Require(Hash(proof.DefeatTrace) == "e04cacc629b4d053c91fc0a4a12f701fca2592a61b1b9f959ddcb8799f489c01",
            "Wrong original sword defeat proof.");
        var flock = new KeeseFlock(ActorMotion.Read(motionPack, Game.Ages),
            RoomCollision.Read(collisionPack, Game.Ages, room), new OracleRandom(0x715a), ScreenEdge.Up,
            rule with { Flags = 0x24 }); // isolate the first naturally placed actor
        var actor = flock.Actors.Single();
        flock.Tick();
        var link = new WalkingPosition(0x8880, 0x5880);
        var timer = new LinkSwordSwing();
        for (var tick = 0; tick < 60; tick++)
        {
            timer.Tick(held: tick == 0, available: true);
            flock.Tick();
            if (timer.Active)
                flock.TrySword(sword.BladeAt(link, 0, timer.Phase), link, proof.Contact);

            var (x, y) = actor.Visible ? actor.Position : default;
            ReadOnlySpan<byte> actual = [(byte)(actor.Visible ? 1 : 0), (byte)y, (byte)(y >> 8), (byte)x, (byte)(x >> 8),
                (byte)actor.Health, (byte)(actor.Visible ? actor.Protection : 0), (byte)(actor.Visible ? actor.KnockbackAngle : 0),
                (byte)actor.KnockbackTicks, (byte)flock.EnemyCount, (byte)(actor.Defeat.Frame ?? 0xff)];
            var expected = proof.DefeatTrace.AsSpan(tick * 11, 11);
            Require(actual.SequenceEqual(expected),
                $"Keese sword defeat at tick {tick}: native {Convert.ToHexString(expected)}, rewrite {Convert.ToHexString(actual)}.");
        }

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }

    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidOperationException(problem);
    }
}

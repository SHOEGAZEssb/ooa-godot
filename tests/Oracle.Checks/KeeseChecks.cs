using System.Security.Cryptography;
using Oracle.Core;

internal static class KeeseChecks
{
    internal static void Verify(string directory)
    {
        using var catalogBytes = Open("ages.orad");
        var catalog = RoomEntryCatalog.Read(catalogBytes, Game.Ages);
        var entry = catalog.PastMakuInterior(0x0a);
        var rule = catalog.RandomEnemiesIn(entry.Layout.Index).Single();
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
        var motion = FlyingMotion.Read(flying, Game.Ages);
        var room = RoomCollision.Read(collisions, Game.Ages, entry);
        var random = new OracleRandom(0x715a);
        var flock = new KeeseFlock(motion, room, random, ScreenEdge.Up, rule);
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

    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidOperationException(problem);
    }
}

using Oracle.Core;
using System.Buffers.Binary;
using System.Security.Cryptography;

internal static class StalfosChecks
{
    internal static void Verify(string directory)
    {
        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
        using var pack = Open("ages.orad");
        var entries = RoomEntryCatalog.Read(pack, Game.Ages);
        using var collisionPack = Open("ages-collision-18.orcl");
        using var motionPack = Open("ages.orfl");
        using var artPack = Open("ages-stalfos.orst");
        using var walkPack = Open("ages.orwk");
        var room = RoomCollision.Read(collisionPack, Game.Ages, entries.PastMakuInterior(6));
        var motion = ActorMotion.Read(motionPack, Game.Ages);
        var walking = GroundWalking.Read(walkPack, Game.Ages);
        var proof = StalfosCapture.Read(artPack);
        Require(Hash(proof.Poses.SelectMany(pose => pose).ToArray()) ==
            "fc90dc388c5179c2b7c10bc6ef501d3a088e3977df3af7f307abf7bcb1ca78e3", "The original Stalfos art changed.");
        foreach (var (seed, hash) in new (ushort, string)[]
        {
            (0xc27e, "b9bb22ed0346ca7ad77dd7e5a0a3925450201a5a35ed643b56ea1524dab2edfe"),
            (0x99b3, "1028e5be7485d3b90abe0d0d8a2a5451e489339c288fc1948f3fb7b5670bd4ef"),
        })
        {
            Require(Hash(proof.Trace(seed)) == hash, $"The original Stalfos proof for {seed:x4} changed.");
            var random = new OracleRandom(seed);
            var actors = CreateActors();
            for (var frame = 0; frame < StalfosCapture.Frames; frame++)
            {
                foreach (var actor in actors)
                    actor.Tick(random, new(0x7800, 0xa600), room.Tiles);
                proof.VerifyFrame(seed, frame, random.State, actors);
            }
        }

        Span<byte> actual = stackalloc byte[9];
        for (var test = 0; test < 2; test++)
        {
            var position = new WalkingPosition(test == 0 ? (ushort)0x7200 : (ushort)0x7400, 0x6800);
            var random = new OracleRandom(0xc27e);
            var actors = CreateActors();
            foreach (var actor in actors)
                actor.Tick(random, position, room.Tiles);
            var vitality = new LinkVitality();
            for (var frame = 0; frame < StalfosCapture.ContactFrames; frame++)
            {
                vitality.BeginTick();
                if (vitality.Knockback != 0)
                    position = vitality.ApplyRoomKnockback(Game.Ages, 6, large: true, outdoors: false,
                        walking, position, walking.ScanWalls(position, room.Tiles));
                foreach (var actor in actors)
                    actor.Tick(random, position, room.Tiles);
                foreach (var actor in actors)
                    if (actor.TryContact(proof.Contact, vitality, position))
                        break;
                BinaryPrimitives.WriteUInt16LittleEndian(actual, position.Y);
                BinaryPrimitives.WriteUInt16LittleEndian(actual[2..], position.X);
                actual[4] = (byte)vitality.Health;
                actual[5] = vitality.PendingDamage;
                actual[6] = (byte)vitality.Invulnerability;
                actual[7] = vitality.KnockbackAngle;
                actual[8] = (byte)vitality.Knockback;
                var native = proof.ContactTrace.AsSpan((test * StalfosCapture.ContactFrames + frame) * actual.Length, actual.Length);
                Require(actual.SequenceEqual(native), $"Native body contact case {test}, update {frame}: {Convert.ToHexString(actual)} expected {Convert.ToHexString(native)}.");
            }
        }

        Stalfos[] CreateActors() => entries.PositionedEnemiesIn(6).Select(spawn => new Stalfos(spawn, motion)).ToArray();
    }

    internal static void VerifyGroundTreasure(string directory)
    {
        using var pack = File.OpenRead(Path.Combine(directory, "ages.orad"));
        var entries = RoomEntryCatalog.Read(pack, Game.Ages);
        Require(entries.GroundTreasureIn(4, 6) == new GroundTreasurePlacement(4, 6, 0x38, 0x48, 0x2b, 0),
            "The original ground heart placement changed.");
        var awarded = 0;
        var pickup = new GroundTreasure(new(0x4800, 0x3800), 0, () => awarded++);
        var boundaryMiss = new WalkingPosition(0x5400, 0x3200);
        var hit = new WalkingPosition(0x5300, 0x3200);
        pickup.Tick(boundaryMiss);
        pickup.Tick(boundaryMiss);
        Require(awarded == 0 && pickup.Visible, "The native right-edge boundary must miss.");
        pickup.Tick(hit);
        Require(awarded == 1 && pickup.TextRequested && pickup.RoomFlags == GroundTreasure.ItemObtained,
            "The contact must award the original item and set the one-time flag.");
        pickup.Reload();
        pickup.Tick(hit);
        pickup.Tick(hit);
        Require(awarded == 1 && !pickup.Visible && !pickup.TextRequested, "Collected treasure respawned on reload.");
    }

    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidOperationException(problem);
    }
}

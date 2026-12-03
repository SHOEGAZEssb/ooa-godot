using Oracle.Core;
using System.Buffers.Binary;
using System.Security.Cryptography;

internal static class CardinalArcherChecks
{
    internal static void Verify(string directory)
    {
        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
        using var entryPack = Open("ages.orad");
        using var collisionPack = Open("ages-collision-20.orcl");
        using var actorPack = Open("ages.orfl");
        using var walkingPack = Open("ages.orwk");
        using var proofPack = Open("ages-masked-moblin.ormb");
        var catalog = RoomEntryCatalog.Read(entryPack, Game.Ages);
        var room = RoomCollision.Read(collisionPack, Game.Ages, catalog.PastMakuTree());
        var motion = ActorMotion.Read(actorPack, Game.Ages);
        var walking = GroundWalking.Read(walkingPack, Game.Ages);
        var encounter = catalog.EncounterIn(1, 0x38) ?? throw new InvalidDataException("Missing native actor conversion.");
        var proof = CardinalArcherCapture.Read(proofPack);
        Require(encounter.Actors.SequenceEqual([new(0x38, 0, 0x20, 0, 0x30, 0x68), new(0x38, 0, 0x20, 0, 0x30, 0x38)]),
            "The original scene actor conversion changed.");
        Require(Hash(proof.Poses.SelectMany(pose => pose).ToArray()) ==
            "870df42506aecfb5ba9bd0b0df370b73a16e39db62b016c6b394eaad966fee47", "The original Masked Moblin artwork changed.");
        foreach (var (seed, hash) in new (ushort, string)[]
        {
            (0x49b4, "36f682edcac7d05ee5890e1cdeed0041e8849197b5aa92e064f8a686c5eb7416"),
            (0x4f3a, "f99c4d99ce58705011118ef52a6624ab8b4b50d6be66f5a49fe59a6517121fa3"),
        })
        {
            Require(Hash(proof.Trace(seed)) == hash, $"The original archer proof for ${seed:x4} changed.");
            var random = new OracleRandom(seed);
            var actors = encounter.Actors.Select(placement => new CardinalArcher(placement, motion)).ToArray();
            for (var tick = 0; tick < CardinalArcherCapture.Frames; tick++)
            {
                foreach (var actor in actors)
                    actor.Tick(random, new(0x283e, 0x58be), room.Tiles);
                proof.Verify(seed, tick, random.State, actors);
            }
        }

        Span<byte> actual = stackalloc byte[9];
        for (var test = 0; test < 2; test++)
        {
            var position = new WalkingPosition(test == 0 ? (ushort)0x7300 : (ushort)0x7400, 0x3000);
            var random = new OracleRandom(0x49b4);
            var actors = encounter.Actors.Select(placement => new CardinalArcher(placement, motion)).ToArray();
            var vitality = new LinkVitality();
            for (var tick = 0; tick < CardinalArcherCapture.ContactFrames; tick++)
            {
                vitality.BeginTick();
                if (vitality.Knockback != 0)
                    position = vitality.ApplyRoomKnockback(Game.Ages, 0x38, large: false, outdoors: true,
                        walking, position, walking.ScanWalls(position, room.Tiles));
                foreach (var actor in actors)
                    actor.Tick(random, position, room.Tiles);
                foreach (var actor in actors)
                    if (actor.TryContact(proof.Body, vitality, position))
                        break;
                BinaryPrimitives.WriteUInt16LittleEndian(actual, position.Y);
                BinaryPrimitives.WriteUInt16LittleEndian(actual[2..], position.X);
                actual[4] = (byte)vitality.Health;
                actual[5] = vitality.PendingDamage;
                actual[6] = (byte)vitality.Invulnerability;
                actual[7] = vitality.KnockbackAngle;
                actual[8] = (byte)vitality.Knockback;
                var native = proof.ContactTrace.Slice((test * CardinalArcherCapture.ContactFrames + tick) * actual.Length, actual.Length);
                Require(actual.SequenceEqual(native),
                    $"Native archer body contact case {test}, update {tick}: {Convert.ToHexString(actual)} expected {Convert.ToHexString(native)}.");
            }
        }
    }

    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidOperationException(problem);
    }
}

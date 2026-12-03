using Oracle.Core;
using System.Buffers.Binary;
using System.Security.Cryptography;

internal static class GelChecks
{
    internal static void Verify(string directory)
    {
        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
        using var entries = Open("ages.orad");
        var catalog = RoomEntryCatalog.Read(entries, Game.Ages);
        var entry = catalog.PastMakuInterior(0x0b);
        var rule = catalog.RandomEnemiesIn(entry.Layout.Index).Single();
        using var layouts = Open("ages.orly");
        var layout = LayoutPack.Read(layouts, Game.Ages).Get(entry.Layout);
        using var collisions = Open($"ages-collision-{entry.Variant}.orcl");
        var room = RoomCollision.Read(collisions, Game.Ages, entry);
        using var capture = Open("ages-gels.orge");
        var art = GelArtwork.Read(capture);
        Require(Hash(art.Trace) == "bb2c0d5db6bd5416b5ce3faaa4efcc7246f2f79f666ae2799de026b3268381a4" &&
            Hash(art.Poses.SelectMany(pose => pose).ToArray()) == "47fdb6234096a5d4af9940f072ef0b6863e7562349a86db6dc919d119954d5fb",
            "The original motion or CGB pose capture differs.");
        using var motionPack = Open("ages.orfl");
        var motion = ActorMotion.Read(motionPack, Game.Ages);
        var random = new OracleRandom(0xa2e3);
        var positions = new RandomEnemyPlacement(random).PlaceGroup(rule, ScreenEdge.Right, true,
            tile => catalog.CanSpawnOnDungeonTile(tile, layout, room));
        Require(rule is { Enemy: 0x43, Subtype: 0, Flags: 0x60 }, "The imported Gel rule differs.");
        Require(random.State == 0x7318 && positions.SequenceEqual(new WalkingPosition[]
        {
            new(0x8800, 0x4800), new(0x4800, 0x5800), new(0x7800, 0x5800),
        }), "Original solid-aware Gel admission differs.");

        var g = positions.Select(position => new Gel(position, motion)).ToArray();
        Span<byte> actual = stackalloc byte[GelArtwork.SampleSize];
        for (var tick = 0; tick < GelArtwork.FrameCount; tick++)
        {
            foreach (var actor in g)
                actor.Tick(random, new WalkingPosition(0x0900, 0x5200), room.Tiles);
            var expected = art.Trace.AsSpan(tick * GelArtwork.FrameSize, GelArtwork.FrameSize);
            Require(BinaryPrimitives.ReadUInt16LittleEndian(expected) == random.State, $"Gel room RNG differs at tick {tick + 1}.");
            for (var slot = 0; slot < g.Length; slot++)
            {
                var actor = g[slot];
                BinaryPrimitives.WriteUInt16LittleEndian(actual, actor.Position.Y);
                BinaryPrimitives.WriteUInt16LittleEndian(actual[2..], actor.Position.X);
                BinaryPrimitives.WriteInt16LittleEndian(actual[4..], actor.Z);
                BinaryPrimitives.WriteInt16LittleEndian(actual[6..], actor.VelocityZ);
                actual[8] = (byte)actor.Phase;
                actual[9] = (byte)actor.Timer;
                actual[10] = actor.Angle;
                actual[11] = (byte)actor.Pose;
                actual[12] = (byte)actor.PoseRemaining;
                var native = expected.Slice(2 + slot * GelArtwork.SampleSize, GelArtwork.SampleSize);
                Require(actual.SequenceEqual(native),
                    $"Gel {slot} tick {tick + 1}: {Convert.ToHexString(actual)} vs native {Convert.ToHexString(native)}.");
            }
        }
    }

    internal static void VerifyAttachment(string directory)
    {
        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
        using var entries = Open("ages.orad");
        var entry = RoomEntryCatalog.Read(entries, Game.Ages).PastMakuInterior(0x0b);
        using var collisions = Open($"ages-collision-{entry.Variant}.orcl");
        var room = RoomCollision.Read(collisions, Game.Ages, entry);
        using var capture = Open("ages-gels.orge");
        var art = GelArtwork.Read(capture);
        using var motionPack = Open("ages.orfl");
        var motion = ActorMotion.Read(motionPack, Game.Ages);
        using var walkingPack = Open("ages.orwk");
        var walking = GroundWalking.Read(walkingPack, Game.Ages);
        Require(Hash(art.AttachmentTrace) == "a4718b298b09d60ffcaa3b489a3b6ecd1c881debe76e3b31f6eac675c459595f",
            "The original attachment capture differs.");
        Span<byte> actual = stackalloc byte[GelArtwork.AttachmentSampleSize];
        for (var scenario = 0; scenario < 3; scenario++)
        {
            var random = new OracleRandom(0x7318);
            var gel = new Gel(new WalkingPosition(0x8800, 0x4800), motion);
            var link = new WalkingPosition(scenario == 1 ? (ushort)0x9080 : (ushort)0x8f80, 0x4880);
            gel.Tick(random, link, room.Tiles);
            random.Next();
            random.Next(); // The second and third native slots initialize before the isolated contact fixture.
            var restrictions = LinkRestrictions.None;
            byte last = 0;
            for (var tick = 1; tick <= GelArtwork.AttachmentFrames; tick++)
            {
                var native = art.AttachmentTrace.AsSpan((scenario * GelArtwork.AttachmentFrames + tick - 1) * actual.Length, actual.Length);
                var held = native[0];
                var angle = walking.AngleFor((DPad)(held & 0xf0));
                var mayMove = (restrictions & LinkRestrictions.Movement) == 0;
                link = walking.Step(link, mayMove ? angle : (byte)0xff, room.Tiles).Position;
                restrictions = gel.Tick(random, link, room.Tiles, tick, (held & ~last) != 0, angle);
                last = held;
                gel.TryAttach(link);

                actual[0] = held;
                BinaryPrimitives.WriteUInt16LittleEndian(actual[1..], link.Y);
                BinaryPrimitives.WriteUInt16LittleEndian(actual[3..], link.X);
                actual[5] = 12; // Body attachment does not enter the damage path.
                actual[6] = angle;
                actual[7] = (byte)restrictions;
                BinaryPrimitives.WriteUInt16LittleEndian(actual[8..], gel.Position.Y);
                BinaryPrimitives.WriteUInt16LittleEndian(actual[10..], gel.Position.X);
                BinaryPrimitives.WriteInt16LittleEndian(actual[12..], gel.Z);
                BinaryPrimitives.WriteInt16LittleEndian(actual[14..], gel.VelocityZ);
                actual[16] = (byte)gel.Phase;
                actual[17] = (byte)gel.Timer;
                actual[18] = (byte)gel.LatchTimer;
                actual[19] = gel.Angle;
                actual[20] = (byte)gel.Pose;
                actual[21] = (byte)gel.PoseRemaining;
                actual[22] = gel.CanAttach ? (byte)1 : (byte)0;
                actual[23] = gel.Phase == GelPhase.Hopping ? (byte)1 : gel.DrawAboveLink ? (byte)5 : (byte)2;
                BinaryPrimitives.WriteUInt16LittleEndian(actual[24..], random.State);
                Require(actual.SequenceEqual(native),
                    $"Gel attachment {scenario}, tick {tick}: {Convert.ToHexString(actual)} vs native {Convert.ToHexString(native)}.");
            }
        }
    }

    internal static void VerifySword(string directory)
    {
        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
        using var entryPack = Open("ages.orad");
        var room = RoomEntryCatalog.Read(entryPack, Game.Ages).PastMakuInterior(0x0b);
        using var collisionPack = Open($"ages-collision-{room.Variant}.orcl");
        var collision = RoomCollision.Read(collisionPack, Game.Ages, room);
        using var artwork = Open("ages-gels.orge");
        var proof = GelArtwork.Read(artwork);
        using var motionPack = Open("ages.orfl");
        using var swordPack = Open("ages-link-swing.orsw");
        var sword = LinkSwordArtwork.Read(swordPack, Game.Ages);
        var motion = ActorMotion.Read(motionPack, Game.Ages);
        Require(Hash(proof.DefeatTrace) == "b45a9110561f3b6c4939f8b2b8afc3cc6036149d6c23cb94c846db7d777647ec",
            "The original Gel sword capture differs.");

        var gel = new Gel(new WalkingPosition(0x8800, 0x4800), motion);
        var link = new WalkingPosition(0x8880, 0x5880);
        var random = new OracleRandom(0x7318);
        var swing = new LinkSwordSwing();
        gel.Tick(random, link, collision.Tiles);
        random.Next();
        random.Next();
        Span<byte> actual = stackalloc byte[GelArtwork.DefeatSampleSize];
        for (var tick = 0; tick < GelArtwork.DefeatFrames; tick++)
        {
            swing.Tick(held: tick == 0, available: true);
            gel.Tick(random, link, collision.Tiles);
            if (swing.Active)
                gel.TrySword(sword.BladeAt(link, 0, swing.Phase));
            actual.Clear();
            if (gel.Visible)
            {
                actual[0] = 1;
                BinaryPrimitives.WriteUInt16LittleEndian(actual[1..], gel.Position.Y);
                BinaryPrimitives.WriteUInt16LittleEndian(actual[3..], gel.Position.X);
                actual[5] = (byte)gel.Phase;
                actual[6] = (byte)gel.Timer;
                actual[7] = (byte)gel.Health;
                actual[8] = (byte)gel.Protection;
            }
            actual[10] = gel.Defeat.CountsAsEnemy ? (byte)1 : (byte)0;
            actual[11] = (byte)(gel.Defeat.Frame ?? 0xff);
            if (gel.Defeat.Frame is not null)
            {
                actual[12] = (byte)gel.Defeat.Palette(tick);
                BinaryPrimitives.WriteUInt16LittleEndian(actual[13..], gel.Position.Y);
                BinaryPrimitives.WriteUInt16LittleEndian(actual[15..], gel.Position.X);
            }
            var expected = proof.DefeatTrace.AsSpan(tick * actual.Length, actual.Length);
            Require(actual.SequenceEqual(expected),
                $"Gel sword defeat at tick {tick + 1}: {Convert.ToHexString(actual)} vs native {Convert.ToHexString(expected)}.");
        }
    }

    private static string Hash(ReadOnlySpan<byte> data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidOperationException(problem);
    }
}

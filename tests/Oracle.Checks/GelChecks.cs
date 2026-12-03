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
            Hash(art.Poses.SelectMany(pose => pose).ToArray()) == "42393958b7ad1ed61a428b01df1ad9813d828ec1377924e596226612f0ad605d",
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

    private static string Hash(ReadOnlySpan<byte> data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidOperationException(problem);
    }
}

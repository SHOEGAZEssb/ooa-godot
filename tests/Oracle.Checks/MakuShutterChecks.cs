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
            "2d305caaec3ae4db7a5e1242be92fb569bf2c912fa0e7483234d089c90755a43", "Wrong original shutter pixels.");
        var rule = entries.BlockShutterFor(entry.Layout.Index)
            ?? throw new InvalidDataException("The generated catalog did not supply the room rule.");
        Require(rule.Room == 0x0c && rule.Push.Source == 0x47 && rule.Push.Destination == 0x37 &&
            rule.Push.Direction == ScreenEdge.Up && rule.DoorTile == 7 &&
            entries.BlockShutterFor(0x0d) is null, "Wrong original room composition.");
        var room = new BlockShutter(GroundWalking.Read(walkingPack, Game.Ages),
            RoomCollision.Read(collisionPack, Game.Ages, entry), RoomTerrain.Read(terrainPack, Game.Ages, entry),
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

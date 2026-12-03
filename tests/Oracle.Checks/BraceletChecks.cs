using System.Security.Cryptography;
using Oracle.Core;

internal static class BraceletChecks
{
    internal static void Verify(string directory)
    {
        using var entryPack = Open("ages.orad");
        var entry = RoomEntryCatalog.Read(entryPack, Game.Ages).MakuPathNorth();
        using var collisionPack = Open($"ages-collision-{entry.Variant}.orcl");
        var room = RoomCollision.Read(collisionPack, Game.Ages, entry);
        using var walkPack = Open("ages.orwk");
        var walking = GroundWalking.Read(walkPack, Game.Ages);
        using var referencePack = Open("ages-maku-bracelet.orbr");
        var capture = MakuBraceletCapture.Read(referencePack);
        Require(capture.Traces.Count == 6, "Missing a native input scenario.");
        Require(Hash(capture.FloorRgb) == "c3a124b067c81f18f1446a91713c8666000977ae8e71460683b55081fa80229d",
            "Wrong original floor pixels.");
        using var art = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var pose in capture.PosesRgba)
            art.AppendData(pose);
        Require(Convert.ToHexString(art.GetHashAndReset()).ToLowerInvariant() ==
            "454425acd804dd120f07c0b25713132161705a4f7091c5a74384fdfe7c16aff3", "Wrong original item poses.");

        using var trace = new MemoryStream();
        using var writer = new BinaryWriter(trace);
        var scenario = 0;
        foreach (var samples in capture.Traces)
        {
            var lift = new MakuBraceletLift(walking, room);
            writer.Write((byte)samples.Length);
            for (var tick = 0; tick < samples.Length; tick++)
            {
                var sample = samples[tick];
                lift.Tick((DPad)(sample.Keys & 0xf0), (sample.Keys & 1) != 0);
                var actual = new BraceletSample(sample.Keys, lift.Stage, lift.CurrentTile, lift.StoneCollision,
                    (byte)(lift.Position.X >> 8), (byte)(lift.Position.Y >> 8), lift.StoneHeight);
                Require(sample == actual, $"Bracelet scenario {scenario}, tick {tick}: expected {sample}, got {actual}.");
                writer.Write(sample.Keys);
                writer.Write((byte)sample.Stage);
                writer.Write(sample.Tile);
                writer.Write(sample.Collision);
                writer.Write(sample.X);
                writer.Write(sample.Y);
                writer.Write(sample.StoneHeight);
            }
            Require(room.Tiles[MakuBraceletLift.StoneIndex] == 15, "A lifted stone mutated its imported collision snapshot.");
            scenario++;
        }
        Require(Hash(trace.ToArray()) == "4e1368e05ae02325e339d2b5203b3aa9d66156de7a74493d034f68738c39672b",
            "Wrong native bracelet input traces.");

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static void Require(bool matches, string message)
    {
        if (!matches)
            throw new InvalidOperationException(message);
    }
}

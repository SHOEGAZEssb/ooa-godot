using System.Security.Cryptography;
using Oracle.Core;

internal static class MakuRupeeChecks
{
    internal static void Verify(string directory)
    {
        using var entryPack = Open("ages.orad");
        var entry = RoomEntryCatalog.Read(entryPack, Game.Ages).MakuRupeeRoom();
        using var collisionPack = Open("ages-collision-10.orcl");
        using var backgroundPack = Open("ages-bg-10.orbg");
        using var walkPack = Open("ages.orwk");
        using var rewardPack = Open("ages-maku-rupee.orrp");
        using var dialoguePack = Open("ages-maku-rupee.ordg");
        var room = RoomCollision.Read(collisionPack, Game.Ages, entry);
        var background = RoomBackground.Read(backgroundPack, Game.Ages, entry);
        var capture = RupeeRewardCapture.Read(rewardPack);
        var dialogue = NativeTextbox.Read(dialoguePack, expectedIndex: 5);
        var walk = new MakuRupeeWalk(GroundWalking.Read(walkPack, Game.Ages), room, capture);
        Require(Hash(background.RenderRgb()) == "bde51d68981161b549b2aaddab954692ec667b16721da86b9bcd3c486e537aa5",
            "The original reward room PPU pixels differ.");
        Require(Hash(room.Tiles) == "def8724cb5ff2accdd41ba67a87384d5a7163bfb675cd70f5010f3898293c43d",
            "The original reward room collisions differ.");
        Require(Hash(capture.Picture) == "59387ee6c1c22cd00ef5269acf675e89f35ad3054ceef381dcc8944c5bb5ef06",
            "The original reward pixels differ.");

        using var trace = new MemoryStream();
        using var writer = new BinaryWriter(trace);
        foreach (var sample in capture.Trace)
        {
            walk.Tick((DPad)sample.Keys);
            var reward = walk.Reward;
            var bcd = (byte)(((reward.Rupees / 10) << 4) | (reward.Rupees % 10));
            var actual = new RupeeRewardSample(sample.Keys, walk.Position, reward.ProducerActive,
                reward.TreasureState, bcd, reward.RoomFlags, reward.TextRequested);
            Require(actual == sample, $"Rupee trace at tick {trace.Length / 10}: got {actual}, expected {sample}.");
            writer.Write(actual.Keys);
            writer.Write(actual.Position.Y);
            writer.Write(actual.Position.X);
            writer.Write(actual.ProducerActive);
            writer.Write(actual.TreasureState);
            writer.Write(actual.RupeesBcd);
            writer.Write(actual.RoomFlags);
            writer.Write(actual.TextActive);
        }
        Require(Hash(trace.ToArray()) == "f90678e62cae0326e50938ab593f346c622f040070d63b2e8d6061ae61f2d67c",
            "Wrong original Rupee trace.");
        walk.Reload();
        for (var tick = 0; tick < 25; tick++)
        {
            walk.Tick(DPad.Right);
            Require(!walk.Reward.TreasureVisible && !walk.Reward.TextRequested && walk.Reward.Rupees == 30 &&
                walk.Reward.RoomFlags == 0x30, "Reload spawned a duplicate prize or lost the original flag.");
        }

        using var pixels = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (var image = 0; image < dialogue.ImageCount; image++)
            pixels.AppendData(dialogue.RenderRgb(image));
        Require(dialogue.Top == 79 && dialogue.ImageCount == 30 &&
            Convert.ToHexString(pixels.GetHashAndReset()).ToLowerInvariant() ==
            "cb25f3c2652757da9da0fada279ff149567dd8f60fe7e5bcf3ae195e04eeb23d", "The original Rupee textbox differs.");
        dialogue.Open();
        for (var tick = 0; tick < 224; tick++)
        {
            var gate = tick is 127 or 222;
            Require(dialogue.IsOpen && dialogue.AwaitsInput == gate, "The original Rupee textbox input gate differs.");
            dialogue.Tick(aOrBPressed: gate);
        }
        Require(!dialogue.IsOpen, "The last Rupee page did not close.");

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }

    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static void Require(bool matches, string message)
    {
        if (!matches)
            throw new InvalidOperationException(message);
    }
}

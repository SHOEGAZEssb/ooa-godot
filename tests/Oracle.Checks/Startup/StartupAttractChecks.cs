using System.Security.Cryptography;
using Oracle.Core;

internal static class StartupAttractChecks
{
    internal static void Verify(string directory)
    {
        const string Logo = "be8181ed484f49cb915b17286f3ef74b1e787be9915f3231e6bde715a20e3ad3";
        Verify(Game.Ages, [254, 4512, 2443], [Logo,
            "3980cf3cfd645355d7ee678b8c2789a8703d14fc34d44767aa91ccf725875c2a",
            "302ad7b0fcb1fc35f1ccaba0546c8fd46b2561747956d4a217d7cbcad6fb51f2"]);
        Verify(Game.Seasons, [254, 4521, 2444], [Logo,
            "a5ba708faa568b885f8cbf51adb3e517e837e34b2e862e16001615b4c3701129",
            "ce4fd9678a6d69ad81f6b84bbe8f56c476e54dc971ace4c034225bb92c53369f"]);

        void Verify(Game game, int[] lengths, string[] hashes)
        {
            var name = game.ToString().ToLowerInvariant();
            foreach (var stage in Enum.GetValues<StartupStage>())
            {
                var index = (byte)stage;
                using var clip = new StartupClip(File.OpenRead(Path.Combine(directory, $"{name}-startup-{index}.orsv")), game, stage);
                using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                Check(clip.Length == lengths[index], $"{stage} length");
                while (clip.Position < clip.Length)
                {
                    clip.Advance();
                    digest.AppendData(clip.Pixels);
                }
                Check(Convert.ToHexStringLower(digest.GetHashAndReset()) == hashes[index], $"{stage} frame trace");
            }
            var flow = new StartupAttract(stage => lengths[(byte)stage], titleInputUpdate: 9);
            for (var tick = 1; tick <= lengths.Sum(); tick++)
            {
                flow.Tick(tick == 99);
                var stage = tick < lengths[0] ? StartupStage.Logo
                    : tick < lengths[0] + lengths[1] ? StartupStage.Movie
                    : tick < lengths.Sum() ? StartupStage.Title : StartupStage.Logo;
                Check(flow.Stage == stage && !flow.FileSelectRequested, $"natural sequence at {tick + 1}");
            }

            for (var tick = 0; tick < 599; tick++)
                flow.Tick(false);
            flow.Tick(true);
            Check(flow.Stage == StartupStage.Title && flow.Frame == 0, "Start skips the original cinematic");
            for (var tick = 0; tick < 24; tick++)
                flow.Tick(true);
            Check(!flow.FileSelectRequested, "held Start must not skip the following screen");
            flow.Tick(false);
            flow.Tick(true);
            Check(flow.FileSelectRequested, "new title Start requests file selection");

            for (var update = 0; update < StartupAttract.FileMenuHandoffUpdates; update++)
            {
                var levels = update switch { < 6 => 7, < 14 => 6, < 22 => 5, < 30 => 4, _ => 3 };
                Check(StartupAttract.FileMenuFadeAt(update) == (Math.Min(31, update + 1), levels),
                    $"native title transition at update {update}");
            }

            void Check(bool success, string field)
            {
                if (!success)
                    throw new InvalidDataException($"Native {game} startup differs: {field}.");
            }
        }
    }
}

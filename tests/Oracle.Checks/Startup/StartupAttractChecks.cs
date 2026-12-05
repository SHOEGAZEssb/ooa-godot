using System.Buffers.Binary;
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
            using var repeat = new StartupClip(File.OpenRead(Path.Combine(directory, $"{name}-startup-repeat-logo.orsv")), game, StartupStage.Logo);
            using var repeatDigest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            Check(repeat.Length == 250, "the native attract reset has a shorter logo");
            while (repeat.Position < repeat.Length)
            {
                repeat.Advance();
                repeatDigest.AppendData(repeat.Pixels);
            }
            Check(Convert.ToHexStringLower(repeatDigest.GetHashAndReset()) ==
                "ade2c91729501c9edc83114b8a19435374f5ea02162020eb5ce17232bd954bcc",
                "all native repeat logo frames match");
            var repeatAudio = File.ReadAllBytes(Path.Combine(directory, $"{name}-startup-repeat-logo.wav"));
            Check(repeatAudio.AsSpan(36, 4).SequenceEqual("data"u8) &&
                Convert.ToHexStringLower(SHA256.HashData(repeatAudio.AsSpan(44))) == (game == Game.Ages
                    ? "0a6b61357058236e85b5178827e4423d57f047a8a4d8d89ddf1033a1cda9e82b"
                    : "7470963d0e402ff0d9768aa1e664984af97278200941d27449254ce0aff234e0"),
                "the warm logo plays its own native mix");

            var looping = new StartupAttract(stage => lengths[(byte)stage], titleInputUpdate: 9, repeatLogoLength: repeat.Length);
            for (var tick = 0; tick < lengths.Sum(); tick++)
                looping.Tick(false);
            Check(looping is { Stage: StartupStage.Logo, Frame: 0, IsRepeating: true }, "title timeout enters the warm logo");
            for (var tick = 1; tick < repeat.Length; tick++)
            {
                looping.Tick(false);
                Check(looping.Stage == StartupStage.Logo && looping.Frame == tick, $"warm logo update {tick}");
            }
            looping.Tick(false);
            Check(looping is { Stage: StartupStage.Movie, Frame: 0, IsRepeating: true }, "warm logo ends on the original update");

            using var separated = File.OpenRead(Path.Combine(directory, $"{name}-title.orav"));
            var score = NativeMusicVoices.Read(separated, game, 1);
            var original = File.ReadAllBytes(Path.Combine(directory, $"{name}-startup-2.wav"));
            Check(score.LoopStart == -1 && score.Tracks.All(track => !track.Clip.Loops) &&
                !score.HasNoteSince(0, score.Samples - 1, 0), "title score does not loop into itself");
            var originalSamples = (original.Length - 44) / 4;
            Check(original.AsSpan(36, 4).SequenceEqual("data"u8) &&
                score.Samples - originalSamples is > 4300 and < 4500,
                "title score includes a tail for a late Start press");
            // Compare well past the setup and up to the final, separately faded
            // portion; the original WAV already has its automatic fade baked in.
            var unaffectedSamples = originalSamples - 550 * StartupAttract.TitleAutoFadeUpdates;
            var voices = score.Tracks.Select(track => track.Clip.Pcm).ToArray();
            var peak = 0;
            for (var index = 0; index < unaffectedSamples * 4; index += 2)
            {
                var sum = 0;
                foreach (var voice in voices)
                    sum += BinaryPrimitives.ReadInt16LittleEndian(voice.AsSpan(index, 2));
                peak = Math.Max(peak, Math.Abs(sum - BinaryPrimitives.ReadInt16LittleEndian(original.AsSpan(44 + index, 2))));
            }
            Check(peak <= 2, "the four title voices reproduce the original unpressed soundtrack");

            var flow = new StartupAttract(stage => lengths[(byte)stage], titleInputUpdate: 9);
            for (var tick = 1; tick <= lengths.Sum(); tick++)
            {
                flow.Tick(tick == 99);
                var stage = tick < lengths[0] ? StartupStage.Logo
                    : tick < lengths[0] + lengths[1] ? StartupStage.Movie
                    : tick < lengths.Sum() ? StartupStage.Title : StartupStage.Logo;
                Check(flow.Stage == stage && !flow.FileSelectRequested, $"natural sequence at {tick + 1}");
            }

            // ROM joypad observations: movie state begins at native update
            // 255; the movie's first poll is 256 and its next poll is 273.
            foreach (var (firstPress, hold, titleAt) in new (int, int, int?)[]
                { (252, 30, null), (256, 1, 256), (260, 1, null), (272, 1, null), (260, 30, 273), (273, 1, 273) })
            {
                var intro = new StartupAttract(stage => lengths[(byte)stage], titleInputUpdate: 9);
                for (var nativeUpdate = 2; nativeUpdate <= 281; nativeUpdate++)
                {
                    intro.Tick(nativeUpdate >= firstPress && nativeUpdate < firstPress + hold);
                    Check((intro.Stage == StartupStage.Title) == (nativeUpdate >= titleAt),
                        $"Start at {firstPress}, held {hold}, observed at {nativeUpdate}");
                }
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
                Check(StartupAttract.FileMenuFadeAt(update) == (Math.Min(31, update), levels),
                    $"native title transition at update {update}");
            }

            using var titleClip = new StartupClip(File.OpenRead(Path.Combine(directory, $"{name}-startup-2.orsv")), game, StartupStage.Title);
            // The original reference pressed Start at update 5200 on a cold boot.
            while (titleClip.Position < 5199 - lengths[0] - lengths[1])
                titleClip.Advance();
            using var fadeDigest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var faded = new byte[StartupClip.Width * StartupClip.Height * 3];
            for (var update = 0; update < StartupAttract.FileMenuHandoffUpdates; update++)
            {
                titleClip.CopyWhiteFadeRgb(faded, StartupAttract.FileMenuFadeAt(update).White);
                fadeDigest.AppendData(faded);
            }
            Check(Convert.ToHexStringLower(fadeDigest.GetHashAndReset()) == (game == Game.Ages
                ? "b6e246676529c1d5bb8d910c2ab33ce3b029cc85ff39eefe1a3b01e08893f359"
                : "10a26b8a3043e108a18078397908355aab3bc925920674ca6ccd7a59bfcf4de0"),
                "all 37 manual title fade frames match the original");

            foreach (var accepted in new[] { true, false })
            {
                var late = new StartupAttract(stage => lengths[(byte)stage], titleInputUpdate: 9);
                var target = lengths.Sum() - StartupAttract.TitleAutoFadeUpdates - (accepted ? 1 : 0);
                for (var tick = 0; tick < target; tick++)
                    late.Tick(false);
                late.Tick(true);
                Check(late.FileSelectRequested == accepted, "last admissible Start versus automatic title fade");
            }

            void Check(bool success, string field)
            {
                if (!success)
                    throw new InvalidDataException($"Native {game} startup differs: {field}.");
            }
        }
    }
}

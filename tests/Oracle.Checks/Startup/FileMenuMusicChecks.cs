using System.Buffers.Binary;
using System.Security.Cryptography;
using Oracle.Core;

internal static class FileMenuMusicChecks
{
    internal static void Verify(string directory)
    {
        VerifyTrack(Game.Ages, 259352, 505136, "0a4ca5dfbb61f73ef67b3d9c0872eae7893f562f087222c827e512ab948a1114");
        VerifyTrack(Game.Seasons, 258806, 504590, "4a78d73c849b23c78e3746e68ecffa11e7197d5d496c7e4b45ead2d68cc526c8");

        void VerifyTrack(Game game, int start, int end, string hash)
        {
            var name = game.ToString().ToLowerInvariant();
            var path = Path.Combine(directory, $"{name}-file-menu.orms");
            var song = FileMenuMusic.Read(File.OpenRead(path), game);
            if (song.LoopStart != start || song.Samples != end ||
                Convert.ToHexStringLower(SHA256.HashData(song.Pcm)) != hash)
                throw new InvalidDataException($"Native {game} file menu soundtrack or loop differs.");

            using var separated = File.OpenRead(Path.Combine(directory, $"{name}-file-menu.orav"));
            var voices = NativeMusicVoices.Read(separated, game, 0x11);
            if (voices.Samples != end || voices.LoopStart != start)
                throw new InvalidDataException($"Native {game} file menu voices lost their loop alignment.");
            var peak = 0;
            double squares = 0;
            var tracks = voices.Tracks.Select(track => track.Clip.Pcm).ToArray();
            for (var index = 0; index < song.Pcm.Length; index += 2)
            {
                var sum = 0;
                foreach (var track in tracks)
                    sum += BinaryPrimitives.ReadInt16LittleEndian(track.AsSpan(index, 2));
                var error = sum - BinaryPrimitives.ReadInt16LittleEndian(song.Pcm.AsSpan(index, 2));
                peak = Math.Max(peak, Math.Abs(error));
                squares += error * error;
            }
            if (peak > 128 || Math.Sqrt(squares / (song.Pcm.Length / 2)) > 2)
                throw new InvalidDataException($"Native {game} file menu voices differ from the original mix.");

            VerifySelector("move", 0x84);
            VerifySelector("confirm", 0x56);

            void VerifySelector(string label, byte command)
            {
                using var sound = File.OpenRead(Path.Combine(directory, $"{name}-sound-{command:x2}.orau"));
                var expected = NativeSoundClip.Read(sound, game, command);
                var actual = File.ReadAllBytes(Path.Combine(directory, $"{name}-selector-{label}.wav"));
                if (actual.Length < 44 || !actual.AsSpan(36, 4).SequenceEqual("data"u8) ||
                    !actual.AsSpan(44).SequenceEqual(expected.Pcm))
                    throw new InvalidDataException($"Native {game} selector {label} differs from its clean menu cue.");
            }

            // Make sure this decoder cannot quietly load artwork from the opposite release.
            try
            {
                FileMenuMusic.Read(File.OpenRead(path), game == Game.Ages ? Game.Seasons : Game.Ages);
                throw new InvalidOperationException("Accepted the other game's file menu audio.");
            }
            catch (InvalidDataException) { }
        }
    }
}

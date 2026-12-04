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

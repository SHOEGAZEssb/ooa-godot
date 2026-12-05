using Oracle.Core;
using System.Security.Cryptography;

internal static class GrassCoverChecks
{
    internal static void Verify(string root)
    {
        foreach (var game in new[] { Game.Ages, Game.Seasons })
        {
            using var source = File.OpenRead(Path.Combine(root, $"{game.ToString().ToLowerInvariant()}.orgc"));
            var grass = GrassCoverArtwork.Read(source, game);
            Check(grass.Contains(0xf8) && grass.Contains(0xf9) == (game == Game.Seasons) &&
                !grass.Contains(0xf7) && !grass.Contains(0xfa), "native tile admission");
            Check(GrassCoverArtwork.Phase(88, 72) == 0 && GrassCoverArtwork.Phase(92, 72) == 1 &&
                GrassCoverArtwork.Phase(88, 76) == 1 && GrassCoverArtwork.Phase(92, 76) == 0,
                "both position bits control the native flip");

            var hashes = new[]
            {
                "c5759ce49e2f5cb3946ce07e8e47e9ddd9687dbb2fe1d0583920db3a528a6da1",
                "c10691c276f230bedb27d62df678c7ea71afc6fa3df5bb9321c44b3032c065a9",
                "6e1bb3da3a98c97d9b9c4de59493ce8b476ed468c9788ff203e74ce0195c9a3d",
                "1e5da71511e781a97a8ba3ed2bb4f38053c034bd1f32d81025d675acd9ba7e7f",
                "750249f8a2e90dfc886339c3de34c237d6f1fb2b5367ba158a1e7706b5bc8899",
                "29bd94e4eb23fdae2301d5a95807e299489258ba6d4c5459aa5df3ad6dc8dc2a",
            };
            foreach (var season in Enum.GetValues<Season>())
            for (var phase = 0; phase < 2; phase++)
            {
                var index = game == Game.Ages ? 0 : season switch { Season.Autumn => 2, Season.Winter => 4, _ => 0 };
                var actual = Convert.ToHexStringLower(SHA256.HashData(grass.Pixels(season, phase)));
                Check(actual == hashes[index + phase], $"{game} {season} phase {phase} native grass artwork");
            }
        }

        static void Check(bool success, string detail)
        {
            if (!success)
                throw new InvalidDataException($"Original grass cover differs: {detail}.");
        }
    }
}

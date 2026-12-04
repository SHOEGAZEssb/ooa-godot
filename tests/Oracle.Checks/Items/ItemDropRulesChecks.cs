using System.Security.Cryptography;
using Oracle.Core;

internal static class ItemDropRulesChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, "5F75D4CDE96E43451B2C155898153F0981644D62E1601F2AE2148235B6600A58");
        Verify(Game.Seasons, "0A5C919CCD1A03D4BA92994A2B95635536A3F8C909AA84422C524026BE18866E");

        void Verify(Game game, string expected)
        {
            using var pack = File.OpenRead(Path.Combine(directory, game.ToString().ToLowerInvariant() + ".orir"));
            var rules = ItemDropRules.Read(pack, game);
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            for (var gear = 0; gear < 2; gear++)
            for (var minimap = 0; minimap < 2; minimap++)
            for (var ordinal = 0; ordinal < 0x90; ordinal++)
            for (var trial = 0; trial < 64; trial++)
            {
                if (ordinal == 0x80)
                    continue;
                var random = new OracleRandom(unchecked((ushort)(trial * 0x3c6d + ordinal * 0xa13 + 0x100)));
                var item = ordinal < 0x80
                    ? rules.RollEnemy((byte)ordinal, random, Available, minimap == 1)
                    : rules.RollTerrain((byte)(ordinal & 0x7f), random, Available, minimap == 1);
                writer.Write(item ?? 0xff);
                writer.Write(random.State);

                bool Available(byte item) => item switch
                {
                    <= 3 or 0x0f => true,
                    >= 4 and <= 9 => gear != 0,
                    >= 0x0c and <= 0x0e => game == Game.Seasons && minimap == 1,
                    _ => false,
                };
            }

            var actual = Convert.ToHexString(SHA256.HashData(stream.ToArray()));
            if (actual != expected)
                throw new InvalidDataException($"{game} native drop rolls or RNG states differ: {actual}.");
        }
    }
}

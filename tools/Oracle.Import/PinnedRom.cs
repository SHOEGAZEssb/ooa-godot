using Oracle.Core;
using System.Security.Cryptography;

namespace Oracle.Import;

internal static class PinnedRom
{
    internal static byte[] Read(string path, Game game)
    {
        var hash = game switch
        {
            Game.Ages => "c4639cc61c049e5a085526bb6cac03bb",
            Game.Seasons => "d109f98637a19c57af16c5e5396a8d51",
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };

        var rom = File.ReadAllBytes(path);
        if (rom.Length != 0x100000 || !Convert.ToHexString(MD5.HashData(rom)).Equals(hash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"{game}: {path} does not match the pinned ROM build.");

        return rom;
    }
}

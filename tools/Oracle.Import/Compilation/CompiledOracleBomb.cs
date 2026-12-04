using Oracle.Core;

namespace Oracle.Import;

/// <summary>Extract item movement and tile sweep data for the Oracle games' inventory bomb.</summary>
internal static class CompiledOracleBomb
{
    internal static byte[] Import(byte[] rom, Game game)
    {
        var (weight, release, sweep) = game switch
        {
            Game.Ages => (0x64ba, 0x6402, 0x5682),
            Game.Seasons => (0x6258, 0x61a0, 0x551f),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        const int Bank = 6 * 0x4000;
        var pack = new byte[42];
        "ORBU\x01"u8.CopyTo(pack);
        pack[5] = (byte)game;
        pack[6] = rom[Bank + weight];
        rom.AsSpan(Bank + release, 8).CopyTo(pack.AsSpan(7));
        rom.AsSpan(Bank + sweep, 27).CopyTo(pack.AsSpan(15));
        return pack;
    }
}

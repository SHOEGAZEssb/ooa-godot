using Oracle.Core;

namespace Oracle.Import;

internal static class CompiledGashaGrowth
{
    internal static byte[] Import(byte[] rom, Game game)
    {
        var (routine, tree, ripening) = game switch
        {
            Game.Ages => (0xbcec, 0xbd21, 0x2c43e),
            Game.Seasons => (0x12a1a, 0x12a4a, 0x286e6),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        // roomTileChangesAfterLoad08: the source comparison and its 2x2 tile/collision rectangle.
        if (rom[routine + 7] != 0x3e || rom[routine + 22] != 0xfe ||
            !rom.AsSpan(tree - 4, 6).SequenceEqual(new byte[] { 1, 1, 0xf5, 0, 2, 2 }))
            throw new InvalidDataException("Unexpected source layout for Gasha growth.");
        // interactionCodeb6@seedPlanted and the native signed nut Y/X offsets.
        if (rom[ripening + 6] != 0xfe || rom[ripening + 32] != 0xc6 || rom[ripening + 39] != 0xc6)
            throw new InvalidDataException("Unexpected source layout for Gasha ripening.");
        return [.. "ORGG\x02"u8, (byte)game, rom[routine + 23], rom[routine + 8], .. rom.AsSpan(tree + 2, 8),
            rom[ripening + 7], rom[ripening + 40], rom[ripening + 33]];
    }
}

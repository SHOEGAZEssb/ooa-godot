using Oracle.Core;

namespace Oracle.Import;

internal static class CompiledBreakableTiles
{
    internal static BreakableTiles Import(byte[] rom, Game game)
    {
        // Original breakableTileCollisionTable pointers and breakableTileModes rows in bank $06.
        const int bank = 6;
        var (table, modes, count) = game switch
        {
            Game.Ages => (0x7818, 0x78dd, 0x33),
            Game.Seasons => (0x75c0, 0x76e4, 0x30),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        var map = CompiledCollisionTiles.Import(rom, bank, table, modes, maximumValue: (byte)(count - 1));
        var (maturityTable, maturityEnd) = game == Game.Ages ? (0x11c1, 0x11fc) : (0x1187, 0x11ba);
        var maturity = CompiledCollisionTiles.Import(rom, 0, maturityTable, maturityEnd, maximumValue: 100);
        for (var index = 0; index < maturity.Length; index++)
            if (maturity[index] != 0)
                maturity[index]--;
        return new(game, map, rom.AsSpan((bank - 1) * 0x4000 + modes, count * 5), maturity);
    }
}

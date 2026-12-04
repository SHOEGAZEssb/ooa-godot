using Oracle.Core;

namespace Oracle.Import;

internal static class CompiledSeedTrees
{
    internal static byte[] Import(byte[] rom, Game game)
    {
        // enemyCode5a@positionOffsets and @treeDataTable; giveTreasure_body@seedSatchelCapacities.
        var (offsets, capacity) = game switch
        {
            Game.Ages => (0x3a8f6, 0xfc611),
            Game.Seasons => (0x368f5, 0xfc617),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        using var pack = new MemoryStream();
        pack.Write("ORUT\x01"u8);
        pack.WriteByte((byte)game);
        pack.Write(rom.AsSpan(offsets, 6));
        pack.Write(rom.AsSpan(capacity, 3));
        if (game == Game.Seasons)
            pack.Write(rom.AsSpan(offsets + 6, 18));
        return pack.ToArray();
    }
}

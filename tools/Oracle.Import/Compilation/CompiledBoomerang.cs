using Oracle.Core;

namespace Oracle.Import;

internal static class CompiledBoomerang
{
    internal static byte[] Import(byte[] rom, Game game)
    {
        // Original itemCode06 states 0, 2 and 3. Seasons selects its first parameter pair for L1.
        var (speed, outbound, homing, catchRadius, cooldown) = game switch
        {
            Game.Ages => (0x1d6b9, 0x1d6bd, 0x1d737, 0x1d748, 0x1d755),
            Game.Seasons => (0x1d558, 0x1d557, 0x1d5ee, 0x1d5ff, 0x1d60c),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };

        using var pack = new MemoryStream();
        pack.Write("ORBM\x01"u8);
        pack.WriteByte((byte)game);
        pack.WriteByte(rom[outbound]);
        pack.WriteByte(rom[homing]);
        pack.WriteByte(rom[catchRadius]);
        pack.WriteByte(rom[cooldown]);
        CompiledWalkingData.WriteOffsets(pack, rom, rom[speed]);
        return pack.ToArray();
    }
}

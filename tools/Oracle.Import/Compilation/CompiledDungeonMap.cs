using Oracle.Core;

namespace Oracle.Import;

internal static class CompiledDungeonMap
{
    internal static byte[] Import(byte[] rom, Game game)
    {
        // dungeonRoomPropertiesGroup4Data and Group5Data are adjacent in ROM bank 1.
        var start = game switch
        {
            Game.Ages => 0x4dce,
            Game.Seasons => 0x4d41,
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        using var pack = new MemoryStream();
        pack.Write("ORDM\x01"u8);
        pack.WriteByte((byte)game);
        pack.Write(rom.AsSpan(start, 512));
        return pack.ToArray();
    }
}

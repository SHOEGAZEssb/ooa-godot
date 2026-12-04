using Oracle.Core;

namespace Oracle.Import;

internal static class CompiledCrystalSwitch
{
    internal static byte[] Import(byte[] rom, Game game)
    {
        // partCode05@updateTile, partData, itemAttributes, and interactionCode78@tileReplacement.
        var (off, part, item, linked) = game switch
        {
            Game.Ages => (0x44538, 0xfe0cd, 0x1e5b3, 0x28035),
            Game.Seasons => (0x40590, 0xfe103, 0x1e351, 0x24448),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        using var pack = new MemoryStream();
        pack.Write("ORCS\x01"u8);
        pack.WriteByte((byte)game);
        pack.WriteByte(rom[off]);
        pack.WriteByte(rom[part + 5 * 8 + 2]);
        pack.WriteByte(rom[item + 6 * 4 + 1]);
        pack.Write(rom.AsSpan(linked, 24 * 2));
        return pack.ToArray();
    }
}

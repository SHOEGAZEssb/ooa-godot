using Oracle.Core;

namespace Oracle.Import;

internal static class CompiledEquipmentMenu
{
    internal static byte[] Import(byte[] rom, Game game)
    {
        // inventorySubscreen0_drawStoredItems and inventorySubscreen0CheckDirectionButtons@offsets.
        var (capacity, offsets) = game switch
        {
            Game.Ages => (0x9b5b, 0x98a6),
            Game.Seasons => (0x9ae4, 0x9852),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        using var pack = new MemoryStream();
        pack.Write("OREM\x01"u8);
        pack.WriteByte((byte)game);
        pack.WriteByte(rom[capacity]);
        pack.Write(rom.AsSpan(offsets, 4));
        return pack.ToArray();
    }
}

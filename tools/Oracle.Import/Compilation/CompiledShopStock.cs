using System.Buffers.Binary;
using Oracle.Core;

namespace Oracle.Import;

internal static class CompiledShopStock
{
    internal static byte[] Import(byte[] rom, Game game)
    {
        // shopItemPrices, shopItemTreasureToGive, shopItemTextTable, getRupeeValue@rupeeValues.
        var (prices, awards, texts, rupees, count) = game switch
        {
            Game.Ages => (0x244ba, 0x244f7, 0x2457b, 0x1791, 22),
            Game.Seasons => (0x20c93, 0x20cce, 0x20d46, 0x176a, 20),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        using var pack = new MemoryStream();
        using var writer = new BinaryWriter(pack, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write("ORHS\x01"u8);
        writer.Write((byte)game);
        writer.Write((byte)count);
        for (var slot = 0; slot < count; slot++)
        {
            var priceIndex = rom[prices + slot];
            if (priceIndex > 0x14)
                throw new InvalidDataException("Invalid shop rupee value index.");
            var bcd = BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(rupees + 2 * priceIndex, 2));
            if ((bcd & 0x000f) > 9 || ((bcd >> 4) & 15) > 9 || ((bcd >> 8) & 15) > 9 || bcd > 0x999)
                throw new InvalidDataException("Invalid native shop price.");
            writer.Write((ushort)((bcd & 15) + ((bcd >> 4) & 15) * 10 + (bcd >> 8) * 100));
            writer.Write(rom[awards + 2 * slot]);
            writer.Write(rom[awards + 2 * slot + 1]);
            writer.Write(rom[texts + slot]);
        }
        return pack.ToArray();
    }
}

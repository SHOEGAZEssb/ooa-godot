using System.Buffers.Binary;
using Oracle.Core;

namespace Oracle.Import;

internal static class CompiledItemDropRules
{
    internal static ItemDropRules Import(byte[] rom, Game game)
    {
        const int offset = (0x3f - 1) * 0x4000;
        var (setTable, maskTable, descriptors) = game switch
        {
            Game.Ages => (0x47be, 0x47fe, 0x4a46),
            Game.Seasons => (0x47dd, 0x481d, 0x4a75),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };

        var masks = new ulong[8];
        var items = new byte[16 * 32];
        for (var index = 0; index < masks.Length; index++)
            masks[index] = BinaryPrimitives.ReadUInt64LittleEndian(PointedRow(maskTable, index, 8, 0x10, descriptors));
        for (var index = 0; index < 16; index++)
            PointedRow(setTable, index, 32, 0x20, descriptors).CopyTo(items.AsSpan(index * 32));

        var subrosia = game == Game.Seasons ? rom.AsSpan(offset + 0x4865, 16) : [];
        return new(game, rom.AsSpan(offset + descriptors, 0x90), masks, items, subrosia);

        ReadOnlySpan<byte> PointedRow(int table, int index, int size, int pointerWidth, int limit)
        {
            var address = BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(offset + table + index * 2, 2));
            if (address < table + pointerWidth || address + size > limit)
                throw new InvalidDataException("Native item drop pointer is outside its table.");
            return rom.AsSpan(offset + address, size);
        }
    }
}

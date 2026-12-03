using Oracle.Core;
using System.Buffers.Binary;

namespace Oracle.Import;

internal static class CompiledDungeonLayouts
{
    internal static DungeonLayoutCatalog Import(byte[] rom, Game game)
    {
        var (directory, floorData, dungeons) = game switch
        {
            Game.Ages => (0x4d2a, 0x4fce, 16),
            Game.Seasons => (0x4cc5, 0x4f41, 12),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        // Both native directories live in ROM bank 1, so their addresses
        // are also the byte offsets after the fixed initial bank.
        var layouts = new DungeonLayout[dungeons];
        for (var index = 0; index < dungeons; index++)
        {
            var data = BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(directory + index * 2, 2));
            if (data < directory + 2 * dungeons || data + 8 > floorData)
                throw new InvalidDataException("Dungeon descriptor pointer is outside its table.");
            var group = rom[data] switch
            {
                0xc9 => (byte)4,
                0xca => (byte)5,
                _ => throw new InvalidDataException("Dungeon has no ordinary top-down logical group."),
            };
            var count = rom[data + 3];
            var start = floorData + rom[data + 2] * DungeonFloor.CellCount;
            if (count is 0 or > 8 || start + count * DungeonFloor.CellCount > 0x8000)
                throw new InvalidDataException("Dungeon floor list exceeds its ROM bank.");
            var floors = new DungeonFloor[count];
            for (var floor = 0; floor < count; floor++)
                floors[floor] = new DungeonFloor(rom.AsSpan(start + floor * DungeonFloor.CellCount, DungeonFloor.CellCount));
            layouts[index] = new(group, floors);
        }
        return new(game, layouts);
    }
}

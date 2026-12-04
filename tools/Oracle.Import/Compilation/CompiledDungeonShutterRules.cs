using System.Buffers.Binary;
using Oracle.Core;

namespace Oracle.Import;

internal static class CompiledDungeonShutterRules
{
    internal static DungeonShutterRules Import(ReadOnlySpan<byte> rom, Game game)
    {
        var (tileTable, scriptPointers, scriptBank) = game switch
        {
            Game.Ages => (0x20828, 0x20838, 0x0c),
            Game.Seasons => (0x2075e, 0x2076e, 0x0b),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        var enemies = new ShutterDirectionRule[4];
        var triggers = new ShutterDirectionRule[4];
        for (var direction = 0; direction < enemies.Length; direction++)
        {
            var tiles = rom.Slice(tileTable + direction * 2, 2);
            if (tiles[0] != 0xa0 || tiles[1] != 0x78 + direction)
                throw new InvalidDataException($"{game}: unexpected directional shutter tiles.");
            enemies[direction] = ReadRule(rom, scriptBank, scriptPointers, 8 + direction, direction, tiles);
            triggers[direction] = ReadRule(rom, scriptBank, scriptPointers, 4 + direction, direction, tiles);
        }
        return new(enemies, triggers);
    }

    private static ShutterDirectionRule ReadRule(ReadOnlySpan<byte> rom, int bank, int pointers, int subtype, int direction,
        ReadOnlySpan<byte> tiles)
    {
        var address = BinaryPrimitives.ReadUInt16LittleEndian(rom.Slice(pointers + subtype * 2, 2));
        if (address is < 0x4000 or > 0x7ffb)
            throw new InvalidDataException("A dungeon shutter script points outside its bank.");
        var prelude = rom.Slice((bank - 1) * 0x4000 + address, 5);
        if (prelude[0] != 0x8d || prelude[3] != 0x89 || prelude[4] != 0x10 + direction * 2)
            throw new InvalidDataException("Unexpected directional shutter script prelude.");
        return new(tiles[1], tiles[0], prelude[1], prelude[2]);
    }
}

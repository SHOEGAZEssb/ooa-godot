using Oracle.Core;
using System.Buffers.Binary;

namespace Oracle.Import;

internal static class CompiledEnemySpawnSurfaces
{
    internal static EnemySpawnSurfaces Import(byte[] rom, Game game)
    {
        var (bank, table, limit) = game switch
        {
            Game.Ages => (2, 0x791f, 0x7959),
            Game.Seasons => (0x10, 0x6127, 0x6159),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        const int profileCount = 6, tilesPerProfile = 256;
        var excluded = new byte[profileCount * tilesPerProfile];
        var fileOffset = (bank - 1) * 0x4000;
        for (var profile = 0; profile < profileCount; profile++)
        {
            var address = (int)BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(fileOffset + table + profile * 2, 2));
            if (address < table + profileCount * 2 || address >= limit)
                throw new InvalidDataException("Enemy spawn exclusion pointer is outside its table.");
            while (true)
            {
                if (address >= limit)
                    throw new InvalidDataException("Enemy spawn exclusion list is unterminated.");
                var tile = rom[fileOffset + address++];
                if (tile == 0)
                    break;
                if (address >= limit)
                    throw new InvalidDataException("Enemy spawn exclusion entry is truncated.");
                excluded[profile * tilesPerProfile + tile] = 1;
                address++; // Unused value in the native key/value list.
            }
        }
        return new(game, excluded);
    }
}

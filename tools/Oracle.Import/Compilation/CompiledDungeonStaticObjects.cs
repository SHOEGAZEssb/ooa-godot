using System.Buffers.Binary;
using Oracle.Core;

namespace Oracle.Import;

internal static class CompiledDungeonStaticObjects
{
    internal static byte[] Import(byte[] rom, Game game)
    {
        // Original staticDungeonObjects pointer table; room records are six bytes.
        var (pointerTable, dungeons) = game switch
        {
            Game.Ages => (0x590a7, 16),
            Game.Seasons => (0x54ec6, 12),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        var bank = pointerTable & ~0x3fff;
        using var pack = new MemoryStream();
        pack.Write("ORSD\x01"u8);
        pack.WriteByte((byte)game);
        for (var dungeon = 0; dungeon < dungeons; dungeon++)
        {
            var pointer = BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(pointerTable + dungeon * 2, 2));
            if (pointer is < 0x4000 or >= 0x8000)
                throw new InvalidDataException("Invalid dungeon static object pointer.");
            var start = bank + pointer - 0x4000;
            var count = 0;
            for (var offset = start; rom[offset] != 0xff; offset += 6)
            {
                if (rom[offset] is < 3 or > 5 || ++count > 32)
                    throw new InvalidDataException("Invalid dungeon static object record.");
            }
            pack.WriteByte((byte)count);
            pack.Write(rom.AsSpan(start, count * 6));
        }
        return pack.ToArray();
    }
}

using System.Buffers.Binary;
using Oracle.Core;

namespace Oracle.Import;

internal static class CompiledSignText
{
    internal static byte[] Import(byte[] rom, Game game)
    {
        const int Bank = 6 * 0x4000;
        var table = game switch
        {
            Game.Ages => 0x1b784,
            Game.Seasons => 0x1b552,
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        using var pack = new MemoryStream();
        pack.Write("ORSG\x01"u8);
        pack.WriteByte((byte)game);
        for (var group = 0; group < 8; group++)
        {
            var pointer = BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(table + group * 2, 2));
            if (pointer is < 0x4000 or >= 0x7fff)
                throw new InvalidDataException("Invalid sign text pointer.");
            var offset = Bank + pointer - 0x4000;
            var count = 0;
            while (rom[offset + count * 3] != 0)
                if (++count > byte.MaxValue || offset + count * 3 >= Bank + 0x4000)
                    throw new InvalidDataException("Unterminated sign text table.");
            pack.WriteByte((byte)count);
            pack.Write(rom.AsSpan(offset, count * 3));
        }
        return pack.ToArray();
    }
}

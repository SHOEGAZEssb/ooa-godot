using System.Buffers.Binary;
using Oracle.Core;

namespace Oracle.Import;

/// <summary>Extract flags for original tile breaks that open both sides of a dungeon edge.</summary>
internal static class CompiledDungeonBreakEdges
{
    internal static byte[] Import(byte[] rom, Game game)
    {
        var table = game switch
        {
            Game.Ages => 0x1184,
            Game.Seasons => 0x1152,
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        var pack = new byte[6 + 6 * 256];
        "ORBE\x01"u8.CopyTo(pack);
        pack[5] = (byte)game;
        for (var profile = 0; profile < 6; profile++)
        {
            var address = BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(table + profile * 2, 2));
            if (address < table || address >= 0x4000)
                throw new InvalidDataException("Invalid native room flag table pointer.");
            while (rom[address] != 0)
            {
                var tile = rom[address++];
                var flag = rom[address++];
                if ((flag & 0x80) != 0)
                    pack[6 + profile * 256 + tile] = flag;
            }
        }
        return pack;
    }
}

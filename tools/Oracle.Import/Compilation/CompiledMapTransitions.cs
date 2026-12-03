using Oracle.Core;
using System.Buffers.Binary;

namespace Oracle.Import;

internal static class CompiledMapTransitions
{
    internal static OverworldEdges Import(byte[] rom, Game game)
    {
        var directory = game switch
        {
            Game.Ages => 0x5f6f,
            Game.Seasons => 0x5db5,
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        var bank = rom.AsSpan(0x4000, 0x4000);
        var special = new List<LayoutAddress>();
        for (byte group = 0; group < 8; group++)
        {
            var offset = BinaryPrimitives.ReadUInt16LittleEndian(bank[(directory - 0x4000 + group * 2)..]) - 0x4000;
            if (offset is < 0 or >= 0x4000)
                throw new InvalidDataException("Invalid native map transition group pointer.");
            while (offset < bank.Length && bank[offset] != 0)
            {
                if (offset + 1 >= bank.Length || bank[offset + 1] > 3)
                    throw new InvalidDataException("Invalid native map transition handler.");
                special.Add(new(group, bank[offset]));
                offset += 2;
            }
            if (offset >= bank.Length)
                throw new InvalidDataException("Missing native map transition terminator.");
        }
        return new(game, special);
    }
}

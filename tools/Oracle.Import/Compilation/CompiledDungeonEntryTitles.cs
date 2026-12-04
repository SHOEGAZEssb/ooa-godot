using Oracle.Core;

namespace Oracle.Import;

internal static class CompiledDungeonEntryTitles
{
    internal static DungeonEntryTitles? Import(byte[] rom, Game game)
    {
        if (game != Game.Ages)
            return null;
        var text = rom.AsSpan(0x20320, 16);
        if (!text.SequenceEqual(new byte[] {0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15 }))
            throw new InvalidDataException("Unexpected Ages dungeon entrance title indices.");
        return new(text.ToArray().Select(line => (ushort)(0x0200 | line)));
    }
}

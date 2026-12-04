using Oracle.Core;

namespace Oracle.Import;

internal static class CompiledRoomLoadRules
{
    internal static RoomLoadRules Import(byte[] rom, Game game, RoomEntryCatalog entries)
    {
        if (game != Game.Ages)
            return new([]);

        // Bank $04 tileset override and tile-replacement routines for a saved tree.
        var choice = rom.AsSpan(0x12e0d, 27);
        var tree = rom.AsSpan(0x1265d, 8);
        var treePatch = rom.AsSpan(0x12665, 14);
        var town = rom.AsSpan(0x12673, 14);
        var meadow = rom.AsSpan(0x1233e, 4);
        var unlinkedTown = rom.AsSpan(0x12352, 4);
        if (!choice.SequenceEqual(Convert.FromHexString("fa2dccb7c0fa30ccfe38200dfa48c8e601c8218dff343437c9afc9")) ||
            !tree.SequenceEqual(Convert.FromHexString("3e12cdf331c81806")) ||
            !treePatch.SequenceEqual(Convert.FromHexString("cd7d19cb7ec82173cf3ef9c3ac6a")) ||
            !town.SequenceEqual(Convert.FromHexString("3e12cdf331c82103cf3e3ac3ac6a")) ||
            !meadow.SequenceEqual(Convert.FromHexString("394022d7")) ||
            !unlinkedTown.SequenceEqual(Convert.FromHexString("48f02864")))
            throw new InvalidDataException("Unexpected conditional Ages room-load routines.");

        return new([
            new(new(0, choice[9]), new(RoomLoadConditionKind.RoomFlag, new(1, choice[13]), choice[16]),
                entries.MakuTree(rescued: true).Tileset, entries.MakuTree(rescued: true, swapLayoutGroup: true).Tileset),
            new(new(0, choice[9]), new(RoomLoadConditionKind.StoryFlag, default, tree[1]), Tile: treePatch[7], Count: 4, Replacement: treePatch[10]),
            new(new(0, 0x48), new(RoomLoadConditionKind.StoryFlag, default, town[1]), Tile: town[7], Count: 4, Replacement: town[10]),
            new(new(0, meadow[0]), new(RoomLoadConditionKind.RoomFlag, new(0, meadow[0]), meadow[1]),
                Tile: meadow[2], Count: 1, Replacement: meadow[3]),
            new(new(0, unlinkedTown[0]), new(RoomLoadConditionKind.UnlinkedGame, default, 0),
                Tile: unlinkedTown[2], Count: 1, Replacement: unlinkedTown[3]),
        ]);
    }
}

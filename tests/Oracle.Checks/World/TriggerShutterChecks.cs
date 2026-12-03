using Oracle.Core;

internal static class TriggerShutterChecks
{
    internal static void Verify(string directory)
    {
        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
        using var entryPack = Open("ages.orad");
        var entries = RoomEntryCatalog.Read(entryPack, Game.Ages);
        var puzzle = entries.StairPuzzleIn(9) ?? throw new InvalidDataException("Missing native puzzle setup.");
        if (puzzle.Stairs is not { Block: 0x2a, Stair: 0x1a, RevealedTile: 0x45 } ||
            puzzle.Switch is not { Tile: 0x14, Bit: 0 } || puzzle.Shutters.Length != 2)
            throw new InvalidDataException("Imported block, stair, and trigger records do not agree.");
        using var collisionPack = Open("ages-collision-11.orcl");
        var tiles = new RoomTileState(RoomCollision.Read(collisionPack, Game.Ages, entries.MakuPushRoom()));
        tiles.Replace(0x5e, 0xa0, 0); // native entry substitution
        var shutters = new TriggerShutters(tiles, puzzle.Shutters);
        WalkingPosition? checkpoint = new(0xe700, 0x5200);
        for (var tick = 1; tick <= 26; tick++)
        {
            checkpoint = shutters.Tick(new WalkingPosition((ushort)((0xe7 - tick) << 8), 0x5200), checkpoint, 0);
            if (checkpoint != (tick < 17 ? new WalkingPosition(0xe700, 0x5200) : new WalkingPosition(0xd800, 0x5800)) ||
                tiles.Collisions[0x5e] != (tick < 26 ? 0 : 15) ||
                shutters.MetatileAt(0x5e) != (tick < 26 ? 0xa0 : 0x79))
                throw new InvalidDataException($"Native east shutter differs at tick {tick}.");
        }
        for (var tick = 1; tick <= 10; tick++)
            checkpoint = shutters.Tick(new WalkingPosition(0x7800, 0x5200), checkpoint, 1);
        if (tiles.Collisions[0x5e] != 0 || tiles.Collisions[7] != 0)
            throw new InvalidDataException("The switch trigger did not open both shared controllers.");
    }
}

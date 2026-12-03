using Oracle.Core;

internal static class RoomEnemyMemoryChecks
{
    internal static void Verify()
    {
        var memory = new RoomEnemyMemory();
        Require(memory.Enter(0x0b) == 0, "New memory must be empty.");
        memory.Defeat(0x0b, 1);
        memory.Defeat(0x0b, 3);
        memory.Defeat(0x0b, 0);
        memory.Defeat(0x0b, 8);
        memory.Defeat(0x09, 2);
        for (byte room = 0x10; room < 0x17; room++)
            Require(memory.Enter(room) == 0, "A new room inherited defeated slots.");
        Require(memory.Enter(0x0b) == 0x0a && memory.DefeatedSlots(0x09) == 0,
            "The native slot mask contains a missing or extra enemy.");
        memory.Enter(0x17);
        Require(memory.Enter(0x0b) == 0, "A hit refreshed the original insertion order or missed eviction.");
        memory.Defeat(0x0b, 2);
        memory.Clear();
        Require(memory.Enter(0x0b) == 0, "Reset kept old room defeats.");

        var rule = new RandomEnemyRule(0x0b, 0x64, 0x32, 0);
        var full = new RandomEnemyPlacement(new OracleRandom(0xa2e3))
            .PlaceGroupWithSlots(rule, ScreenEdge.Right, large: true);
        var partial = new RandomEnemyPlacement(new OracleRandom(0xa2e3))
            .PlaceGroupWithSlots(rule, ScreenEdge.Right, large: true, defeated: 0x04);
        var untracked = new RandomEnemyPlacement(new OracleRandom(0xa2e3))
            .PlaceGroupWithSlots(rule with { Flags = 0x65 }, ScreenEdge.Right, large: true, defeated: 0x0e);
        var capped = new RandomEnemyPlacement(new OracleRandom(0xa2e3))
            .PlaceGroupWithSlots(rule, ScreenEdge.Right, large: true, precedingRemembered: 6);
        Require(full.Select(spawn => spawn.Slot).SequenceEqual(new byte[] { 1, 2, 3 }) &&
            partial.Select(spawn => spawn.Slot).SequenceEqual(new byte[] { 1, 3 }) &&
            partial.Select(spawn => spawn.Position).SequenceEqual(full.Take(2).Select(spawn => spawn.Position)) &&
            untracked.Length == 3 && untracked.All(spawn => spawn.Slot == 0) &&
            capped.Select(spawn => spawn.Slot).SequenceEqual(new byte[] { 7, 0, 0 }),
            "The original encounter slots or skip-before-placement behavior changed.");
    }

    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidOperationException(problem);
    }
}

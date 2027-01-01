using static Oracles.EnemyBehaviorTables;

namespace Oracles;

internal static class BallChainData
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<BallChainBehaviorProfile>> Packs = new();
    internal static BallChainBehaviorProfile For(string root) => Packs.GetOrAdd(root, static path => new(() => Load(path))).Value;

    private static BallChainBehaviorProfile Load(string root)
    {
        var groups = ReadGroups(root + "metadata/ball_chain_behavior.tsv", out var table);
        var result = new BallChainBehaviorProfile(
            TakeValues(groups, "ball-chain", "state-profile", 14),
            TakeValues(groups, "spiked-ball", "part-data", 8),
            TakeValues(groups, "ball-chain", "collision-effects", 32),
            TakeValues(groups, "ball-chain", "active-collisions", 32),
            TakeValues(groups, "spiked-ball", "collision-effects", 32),
            TakeValues(groups, "spiked-ball", "active-collisions", 32));
        if (groups.Count != 0) throw new InvalidOperationException($"{table.Path}: unclaimed Ball and Chain behavior.");
        return result;
    }
}

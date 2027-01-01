using static Oracles.EnemyBehaviorTables;

namespace Oracles;

internal sealed class VireData
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<VireData>> Packs = new();
    internal static VireData For(string root) => Packs.GetOrAdd(root, static path => new(() => new(path))).Value;
    internal VireBehaviorProfile Vire { get; }
    internal VireProjectileProfile VireProjectile { get; }
    internal EnemyProjectileVisualRecord Visual { get; }
    internal VireDialogueDatabase Dialogue { get; }

    private VireData(string root)
    {
        var groups = ReadGroups(root + "metadata/vire_behavior_tables.tsv", out var table);
        VireProjectile = new(TakeValues(groups, "vire-projectile", "part-data", 8),
            TakeValues(groups, "vire-projectile", "state-profile", 8), TakeValues(groups, "vire-projectile", "speeds", 9),
            TakeValues(groups, "vire-projectile", "split-angles", 5), TakeValues(groups, "vire-projectile", "collision-effects", 32),
            TakeValues(groups, "vire-projectile", "active-collisions", 32), TakePairs(groups, "vire-projectile", "boundary-offsets", 8));
        Vire = new(TakeValues(groups, "vire", "state-profile", 40),
            TakeValues(groups, "vire", "behaviors", 16), TakeValues(groups, "vire", "spawn-positions", 24),
            TakeValues(groups, "vire", "bat-z", 8), TakeValues(groups, "vire", "bat-offsets", 2),
            TakeValues(groups, "vire", "collision-effects", 32), TakeValues(groups, "vire", "active-collisions", 32));
        if (groups.Count != 0) throw new InvalidOperationException($"{table.Path}: unclaimed Vire behavior groups.");
        var shots = GeneratedTable.Load(root + "effects/vire_projectile.tsv",
            new("PART_VIRE_PROJECTILE $3a", GeneratedTableKeySemantics.Unique,
                ["animation-index", "sprite", "tile-base", "palette", "source-grayscale-inverted", "animation", "source"],
                ["animation-index"], headerRequired: true));
        if (shots.Rows.Count != 2) throw new InvalidOperationException("PART$3a requires two animations, including part1c fallthrough.");
        var first = shots.Rows[0];
        string[] poses = new string[2];
        for (int i = 0; i < poses.Length; i++)
        {
            var row = shots.Rows[i];
            if (row.UnsignedDecimal(0) != i || row.RequiredString(1) != first.RequiredString(1) ||
                row.UnsignedDecimal(2) != first.UnsignedDecimal(2) || row.UnsignedDecimal(3) != first.UnsignedDecimal(3) ||
                row.Boolean01(4) != first.Boolean01(4)) throw row.Invalid(0, "ordered PART$3a animations with matching graphics");
            poses[i] = row.RequiredString(5);
        }
        Visual = new(root, [first.RequiredString(1)], first.UnsignedDecimal(2), first.UnsignedDecimal(3), first.Boolean01(4), poses);
        Dialogue = new(root);
    }
}

namespace Oracles;

internal sealed class DodongoData
{
    internal int[] WalkWaits { get; }
    internal int[] Radii { get; }
    internal Vector2[] WalkProbes { get; }
    internal Vector2[] Mouth { get; }
    internal int[] Attacks { get; }
    internal int[] Slimming { get; }
    internal int[] ProjectileOffsets { get; }
    internal Vector2I HeartPosition { get; }
    internal IReadOnlyDictionary<int, Color[]> Palette { get; }
    internal AnimatedPartDatabase Fireball { get; }
    internal BraceletGrabGeometry Grab { get; }
    internal BraceletWeightDatabase Weights { get; }
    internal BraceletDatabaseRecord Bracelet { get; }
    internal BombRecord Bomb { get; }

    internal DodongoData(string root)
    {
        var table = GeneratedTable.Load(root + "metadata/dodongo.tsv", new("dodongo.s: ENEMY $79",
            GeneratedTableKeySemantics.Unique, ["profile", "index", "value"], ["profile", "index"], headerRequired: true));
        var profiles = table.Rows.GroupBy(row => row.RequiredString(0)).ToDictionary(g => g.Key, g => g.ToArray());
        int[] Values(string key, int count)
        {
            if (!profiles.Remove(key, out var rows) || rows.Length != count)
                throw new InvalidOperationException($"{table.Path}: {key} requires {count} entries.");
            return rows.Select((row, i) => row.UnsignedDecimal(1) == i ? row.UnsignedDecimal(2) :
                throw row.Invalid(1, $"{key} index {i}")).ToArray();
        }
        Vector2[] Offsets(string key)
        {
            int[] values = Values(key, 8);
            return Enumerable.Range(0, 4).Select(i => new Vector2((sbyte)values[2*i+1], (sbyte)values[2*i])).ToArray();
        }
        WalkWaits = Values("walk-waits", 8);
        Radii = Values("radii", 4);
        WalkProbes = Offsets("walk-probes");
        Mouth = Offsets("mouth");
        Attacks = Values("attacks", 2);
        Slimming = Values("slimming", 7);
        ProjectileOffsets = Values("projectile-offsets", 4).Select(value => (int)(sbyte)value).ToArray();
        int[] heart = Values("heart-position", 2);
        HeartPosition = new(heart[1], heart[0]);
        Palette = new Dictionary<int, Color[]> { [6] = Values("palette", 4).Select(value =>
            new Color((value & 31)/31f, ((value >> 5) & 31)/31f, ((value >> 10) & 31)/31f)).ToArray() };
        if (profiles.Count != 0) throw new InvalidOperationException($"{table.Path}: unknown Dodongo profile.");
        Fireball = AnimatedPartDatabase.DodongoFireball(root);
        Grab = new(root);
        Weights = new(root);
        Bracelet = new BraceletDatabase(root).Data;
        Bomb = new BombDatabase(root).Data;
    }
}

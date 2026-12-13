namespace Oracles;

internal sealed class PoisonMothData
{
    internal int[] Turns { get; }
    internal int[] Durations { get; }
    internal int[] Heights { get; }
    internal int[] Flags { get; }
    internal int[] Children { get; }
    internal int[] Flames { get; }
    internal int[] Edges { get; }
    internal int[] Hops { get; }
    internal IReadOnlyDictionary<int, Color[]> Palette { get; }
    internal AnimatedPartDatabase Flame { get; }
    internal PoisonMothData(string root)
    {
        var table = GeneratedTable.Load(root + "metadata/poison_moth.tsv", new("mothula.s / omuai.s: ENEMY $7a / $72",
            GeneratedTableKeySemantics.Unique, ["profile", "index", "value"], ["profile", "index"], headerRequired: true));
        var profiles = table.Rows.GroupBy(row => row.RequiredString(0)).ToDictionary(g => g.Key, g => g.ToArray());
        int[] Values(string key, int count)
        {
            if (!profiles.Remove(key, out var rows) || rows.Length != count)
                throw new InvalidOperationException($"{table.Path}: {key} requires {count} entries.");
            return rows.Select((row, i) => row.UnsignedDecimal(1) == i ? row.UnsignedDecimal(2) :
                throw row.Invalid(1, $"{key} index {i}")).ToArray();
        }

        Turns = Values("turns", 16);
        Durations = Values("durations", 4);
        Heights = Values("heights", 8);
        Flags = Values("flags", 4);
        Children = Values("children", 10);
        Flames = Values("flames", 8);
        Edges = Values("edges", 4);
        Hops = Values("hops", 8);
        int[] bytes = Values("palette", 8);
        Palette = new Dictionary<int, Color[]> { [6] = Enumerable.Range(0,4)
            .Select(i => bytes[2*i] | (bytes[2*i+1] << 8))
            .Select(value => new Color((value & 31)/31f, ((value >> 5) & 31)/31f, ((value >> 10) & 31)/31f)).ToArray() };
        if (profiles.Count != 0) throw new InvalidOperationException($"{table.Path}: unknown D3 enemy profile.");
        Flame = AnimatedPartDatabase.MothulaFlame(root);
    }
}

namespace Oracles;

internal sealed class DancingDragonData
{
    internal byte[] FloorTiles { get; }
    internal string Introduction { get; }
    internal AnimatedPartDatabase Projectile { get; }
    internal sealed record Segment(int Y, int Animation, int RadiusY);
    internal sealed record Roller(int ProbeY, Segment[] Segments);
    internal IReadOnlyDictionary<int, Roller> Rollers { get; }
    internal int[] Copies { get; }
    internal int[] Shadow { get; }
    internal int[] Heights { get; }
    internal int[] Offsets { get; }
    internal int[] Durations { get; }
    internal int[] Pauses { get; }
    internal int[] Claw { get; }
    internal int[] Slam { get; }
    internal DungeonInteractionVisual Platform { get; }
    private readonly byte[] _initial;
    internal (int State, int Timer) Phase(int subId) => subId is >= 0 and < 3
        ? (_initial[subId * 2], _initial[subId * 2 + 1])
        : throw new NotSupportedException($"INTERAC $a3:${subId:x2} has no initial phase.");

    internal DancingDragonData(string root)
    {
        Platform = DungeonInteractionVisual.LoadStandalone(root, "disappearing_platform");
        var row = GeneratedTable.Load(root + "objects/dancing_dragon.tsv",
            new("Dancing Dragon puzzles", GeneratedTableKeySemantics.Unique,
                ["holes", "platform-phases", "intro-base64", "source"], ["source"], headerRequired: true)).SingleRow();
        FloorTiles = row.SplitRequired(0, ',').Select(byte.Parse).ToArray();
        _initial = row.SplitRequired(1, ',').Select(byte.Parse).ToArray();
        if (FloorTiles.Length != 36 || _initial.Length != 6)
            throw row.Invalid(0, "36 floor positions and three platform phase pairs");
        Introduction = row.Base64Utf8(2);
        Projectile = AnimatedPartDatabase.AgunimaProjectile(root);
        Rollers = GeneratedTable.Load(root + "objects/rolling_spikes.tsv",
            new("ENEMY $0f", GeneratedTableKeySemantics.Unique,
                ["subid", "probe-y", "segments", "source"], ["subid"], headerRequired: true)).Rows
            .ToDictionary(r => Convert.ToInt32(r.RequiredString(0), 16),
                r => new Roller(int.Parse(r.RequiredString(1)), r.SplitRequired(2, ';').Select(segment =>
                {
                    var fields = segment.Split(',').Select(int.Parse).ToArray();
                    return new Segment(fields[0], fields[1], fields[2]);
                }).ToArray()));
        var tables = GeneratedTable.Load(root + "objects/dancing_dragon_bosses.tsv",
            new("ENEMY $73 / $7b", GeneratedTableKeySemantics.Unique, ["label", "values"], ["label"], headerRequired: true))
            .Rows.ToDictionary(r => r.RequiredString(0), r => r.SplitRequired(1, ',').Select(int.Parse).ToArray());
        int[] Values(string key, int count) => tables.TryGetValue(key, out var values) && values.Length == count
            ? values : throw new InvalidOperationException($"{key} requires {count} entries.");
        Copies = Values("table_5053", 24);
        Shadow = Values("table_50cb", 4);
        Heights = Values("table_511a", 8);
        Offsets = Values("gohma_positionOffsets", 8);
        Durations = Values("gohma_decideMovementDuration@counter1Vals", 4);
        Pauses = Values("gohma_counter1Vals", 8);
        Claw = Values("gohma_claw_setPositionInLunge@positions", 10);
        Slam = Values("gohma_clawSlamPositionOffsets", 8);
    }
}

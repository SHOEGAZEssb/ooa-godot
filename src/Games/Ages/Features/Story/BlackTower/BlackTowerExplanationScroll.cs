namespace Oracles;

/// <summary>Shared native func_6f26 countdown and SCY progression for the tower stages.</summary>
internal sealed class BlackTowerExplanationScroll(OracleRuntimeState memory)
{
    private static readonly (int[] Counts, int Delay, int Hold) Timing = LoadTiming();
    internal static int HoldUpdates => Timing.Hold;
    internal static int DelayUpdates => Timing.Delay;
    internal static int CountForStage(int stage) => Timing.Counts[stage];

    internal void Begin(int stage)
    {
        if ((uint)stage >= Timing.Counts.Length) throw new ArgumentOutOfRangeException(nameof(stage));
        memory.SetWramByte(0xcbbb, (byte)Timing.Delay);
        memory.SetWramByte(0xcbb6, (byte)Timing.Delay);
        memory.SetWramByte(0xcbb3, (byte)Timing.Counts[stage]);
    }

    // Return true on the native terminal decrement, before another SCY step.
    internal bool Advance(ref int scrollY)
    {
        if (!Decrement(0xcbb6)) return false;
        if (Decrement(0xcbb3)) return true;
        memory.SetWramByte(0xcbb6, memory.ReadWramByte(0xcbbb));
        scrollY = (scrollY - 1) & 0xff;
        return false;
    }

    private bool Decrement(int address)
    {
        byte value = unchecked((byte)(memory.ReadWramByte(address) - 1));
        memory.SetWramByte(address, value);
        return value == 0;
    }

    private static (int[], int, int) LoadTiming()
    {
        var rows = GeneratedTable.Load(AgesGameContent.AssetRoot + "cutscenes/black_tower_explanation_tables.tsv",
            new("shared Black Tower explanation timings", GeneratedTableKeySemantics.Unique,
                ["key", "values", "source"], ["key"], headerRequired: true)).Rows;
        var values = rows.ToDictionary(row => row.RequiredString(0),
            row => Array.ConvertAll(row.SplitRequired(1, ','), value => Convert.ToInt32(value, 16)));
        var counts = values["scroll-counts"];
        var timing = values["scroll-timing"];
        if (counts.Length != 3 || timing.Length != 2 || counts.Any(x => x == 0) || timing.Any(x => x == 0))
            throw new InvalidOperationException("Invalid native Black Tower scroll timing table.");
        return (counts, timing[0], timing[1]);
    }
}

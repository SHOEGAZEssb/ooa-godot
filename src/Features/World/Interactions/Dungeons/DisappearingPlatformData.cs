namespace Oracles;

internal sealed class DisappearingPlatformData
{
    private readonly byte[] _initial;
    internal DungeonInteractionVisual Visual { get; }
    internal int FlickerUpdates { get; }
    internal int HiddenUpdates { get; }
    internal int SolidUpdates { get; }

    internal DisappearingPlatformData(string root)
    {
        var row = GeneratedTable.Load(root + "objects/disappearing_platform.tsv",
            new("INTERAC $a3", GeneratedTableKeySemantics.Unique,
                ["initial-pairs", "flicker", "hidden", "solid", "source"], ["source"], headerRequired: true)).SingleRow();
        _initial = row.SplitRequired(0, ',').Select(byte.Parse).ToArray();
        FlickerUpdates = row.UnsignedDecimal(1);
        HiddenUpdates = row.UnsignedDecimal(2);
        SolidUpdates = row.UnsignedDecimal(3);
        if (_initial.Length != 6 || FlickerUpdates == 0 || HiddenUpdates == 0 || SolidUpdates == 0)
            throw row.Invalid(0, "three INTERAC $a3 phase pairs and nonzero durations");
        Visual = DungeonInteractionVisual.LoadStandalone(root, "disappearing_platform");
    }

    internal (int State, int Timer) Phase(int subId) => subId is >= 0 and < 3
        ? (_initial[subId * 2], _initial[subId * 2 + 1])
        : throw new NotSupportedException($"INTERAC $a3:${subId:x2} has no initial phase.");
}

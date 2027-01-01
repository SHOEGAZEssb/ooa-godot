namespace Oracles;

internal sealed class UnicornsCaveData
{
    internal static readonly UnicornsCaveData Shared = new();
    private const int DigdoggerPaletteSlot = 6;
    internal IReadOnlyDictionary<int, Color[]> DigdoggerPalettes { get; } = new Dictionary<int, Color[]>
    {
        [DigdoggerPaletteSlot] = OracleGraphicsData.LoadPaletteColors(
            SeasonsGameContent.AssetRoot + "objects/digdogger_palette.bin", transparentZero: true)
    };

    private readonly Dictionary<string, byte[]> _tables = GeneratedTable.Load(
        SeasonsGameContent.AssetRoot + "objects/unicorns_cave.tsv",
        new("Unicorn's Cave", GeneratedTableKeySemantics.Unique, ["label", "values"], ["label"], headerRequired: true))
        .Rows.ToDictionary(r => r.RequiredString(0), r => r.SplitRequired(1, ',').Select(byte.Parse).ToArray());

    internal byte[] Values(string key, int count) => _tables.TryGetValue(key, out var values) && values.Length == count
        ? values : throw new InvalidOperationException($"{key} requires {count} entries.");
}

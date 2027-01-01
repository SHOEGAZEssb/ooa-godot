namespace Oracles;

internal sealed class ManhandlaData
{
    internal static readonly ManhandlaData Shared = new();
    private const string Root = SeasonsGameContent.AssetRoot;
    private readonly Dictionary<string, byte[]> _values = GeneratedTable.Load(Root + "objects/manhandla.tsv",
        new("Manhandla", GeneratedTableKeySemantics.Unique, ["label", "values"], ["label"], headerRequired: true))
        .Rows.ToDictionary(row => row.RequiredString(0), row => row.SplitRequired(1, ',').Select(byte.Parse).ToArray());
    private byte[] Read(string key, int count) => _values.TryGetValue(key, out var values) && values.Length == count
        ? values : throw new InvalidOperationException($"Manhandla: {key} must have {count} bytes.");
    internal int InitialAnimation(int subid) => Read("enemyCode7d@table_7828", 6)[subid - 1];
    internal int RoamDuration(int index) => Read("enemyCode7d@subid1@table_78f6", 8)[index];
    internal int CoreWiggleX(int index) => (sbyte)Read("enemyCode7d@subid2@table_79d9", 4)[index];
    internal Vector2 ChildOffset(int subid, int animationFrame)
    {
        var offsets = Read("table_7afe", 30);
        int offset = (subid - 2) * 6 + animationFrame;
        return new((sbyte)offsets[offset + 1], (sbyte)offsets[offset]);
    }
    internal IReadOnlyDictionary<int, Color[]> Palettes { get; } = new Dictionary<int, Color[]>
    {
        [6] = OracleGraphicsData.LoadPaletteColors(Root + "objects/manhandla_palette.bin", transparentZero: true)
    };
}

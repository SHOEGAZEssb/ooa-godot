namespace Oracles;

internal sealed class FrypolarData
{
    internal static readonly FrypolarData Shared = new();
    private readonly Dictionary<string, byte[]> _values = GeneratedTable.Load(SeasonsGameContent.AssetRoot + "objects/frypolar.tsv",
        new("Frypolar", GeneratedTableKeySemantics.Unique, ["label", "values"], ["label"], headerRequired: true))
        .Rows.ToDictionary(row => row.RequiredString(0), row => row.SplitRequired(1, ',').Select(byte.Parse).ToArray());

    internal Vector2 RingPoint(int index) => Position("enemyCode77@state8@table_6169", index);
    internal Vector2 Destination(int index) => Position("table_633e", index);
    internal int Hover(int index) => unchecked((sbyte)_values["table_62c8"][index]);
    internal int Tremble(int index) => unchecked((sbyte)_values["table_6300"][index]);
    internal int IceRadius(int animation) => _values["table_6e10"][animation];

    private Vector2 Position(string key, int index) => new(_values[key][index * 2 + 1], _values[key][index * 2]);
}

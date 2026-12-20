namespace Oracles;

internal sealed class VolcanoDatabase
{
    private readonly Lookup<(int Group, int Room), VolcanoPlacement> _placements = new();
    private readonly Dictionary<string, int> _constants = new();
    internal IReadOnlyList<VolcanoStep> Steps { get; } = VolcanoStep.Load(AgesGameContent.AssetRoot + "effects/volcano_script.tsv", 7);

    internal VolcanoDatabase()
    {
        foreach (var row in Load("objects/volcano_placements.tsv", "group room order subid y x source", "group room order").Rows)
        {
            var record = new VolcanoPlacement(row.Decimal(0, 0, 7), row.HexByte(1),
                row.UnsignedDecimal(2), row.HexByte(3), row.HexByte(4), row.HexByte(5));
            if (record.SubId is not (0x05 or 0x06 or 0x13))
                throw row.Invalid(3, "miscellaneous2.s: supported volcano subid $05/$06/$13");
            _ = row.RequiredString(6);
            _placements.GetOrAdd((record.Group, record.Room)).Add(record);
        }
        foreach (var row in Load("effects/volcano_constants.tsv", "key value", "key").Rows)
            _constants.Add(row.RequiredString(0), row.Decimal(1, 0, 255));
        if (_constants.Count != 5) throw new InvalidOperationException("volcanoHandler.s: missing native constants.");
    }

    internal IReadOnlyList<VolcanoPlacement> Placements(int group, int room) => _placements.ValuesOrEmpty((group, room));
    internal int Constant(string key) => _constants.TryGetValue(key, out int value) ? value :
        throw new InvalidOperationException($"volcanoHandler.s: missing '{key}'.");

    private static GeneratedTable Load(string path, string columns, string keys) => GeneratedTable.Load(
        AgesGameContent.AssetRoot + "" + path, new GeneratedTableSchema("volcano $dc/$b2/$11", GeneratedTableKeySemantics.Unique,
            columns.Split(' '), keys.Split(' '), headerRequired: true));
}

internal readonly record struct VolcanoPlacement(int Group, int Room, int Order, int SubId, int Y, int X);

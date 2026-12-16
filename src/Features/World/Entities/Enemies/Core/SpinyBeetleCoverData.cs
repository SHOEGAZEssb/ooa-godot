using System.Collections.Concurrent;

namespace Oracles;

internal readonly record struct SpinyBeetleCoverData(int Mode, byte Tile)
{
    private static readonly ConcurrentDictionary<string, SpinyBeetleCoverData[]> Packs = new(StringComparer.Ordinal);

    internal static SpinyBeetleCoverData For(string assetRoot, int subId) =>
        Packs.GetOrAdd(assetRoot, Load)[subId];

    private static SpinyBeetleCoverData[] Load(string root)
    {
        string path = root + "metadata/spiny_beetle_covers.tsv";
        var table = GeneratedTable.Load(path, new GeneratedTableSchema(
            "Spiny Beetle covers", GeneratedTableKeySemantics.Unique,
            ["subid", "mode", "tile", "source"], ["subid"], headerRequired: true));
        var covers = new SpinyBeetleCoverData[4];
        int index = 0;
        foreach (var row in table.Rows)
        {
            if (index >= covers.Length || row.HexByte(0) != index)
                throw new InvalidOperationException($"{path} expected ENEMY $58:${index:x2}.");
            _ = row.RequiredString(3);
            covers[index++] = new(row.HexByte(1), (byte)row.HexByte(2));
        }
        if (index != covers.Length)
            throw new InvalidOperationException($"{path} requires all four ENEMY $58 variants.");
        return covers;
    }
}

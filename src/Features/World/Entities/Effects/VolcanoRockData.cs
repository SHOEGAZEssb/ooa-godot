using System.Text;

namespace Oracles;

internal sealed class VolcanoRockData
{
    internal Dictionary<int, (int Y, int X)> ImpactRadii { get; } = new();
    internal string Sprite { get; }
    internal int TileBase { get; }
    internal int Palette { get; }
    internal int Radius { get; }
    internal int Damage { get; }
    internal string[] Animations { get; }

    internal VolcanoRockData(string root)
    {
        GeneratedTable Load(string path, string columns, string key) => GeneratedTable.Load(root + path,
            new GeneratedTableSchema("volcanoRock.s PART $11", GeneratedTableKeySemantics.Unique,
                columns.Split(' '), [key], headerRequired: true));
        foreach (var row in Load("effects/volcano_radii.tsv", "parameter y x", "parameter").Rows)
            ImpactRadii.Add(row.UnsignedDecimal(0), (row.UnsignedDecimal(1), row.UnsignedDecimal(2)));
        var visuals = Load("effects/volcano_rock.tsv", "sprite tile-base palette radius damage-quarters animations-base64 source", "sprite");
        GeneratedTableRow visual = visuals.SingleRow();
        Sprite = visual.RequiredString(0);
        TileBase = visual.UnsignedDecimal(1);
        Palette = visual.Decimal(2, 0, 7);
        Radius = visual.UnsignedDecimal(3);
        Damage = visual.UnsignedDecimal(4);
        Animations = Encoding.UTF8.GetString(Convert.FromBase64String(visual.RequiredString(5))).Split('\n');
        _ = visual.RequiredString(6);
        if (Animations.Length != 4 || ImpactRadii.Count != 5)
            throw new InvalidOperationException("volcanoRock.s: incomplete animations or collision radii.");
    }
}

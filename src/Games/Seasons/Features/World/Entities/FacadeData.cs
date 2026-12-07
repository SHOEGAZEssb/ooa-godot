namespace Oracles;

internal sealed class FacadeData
{
    internal int[] Attacks { get; }
    internal string Sprite { get; }
    internal int TileBase { get; }
    internal int Palette { get; }
    internal string HoleAnimation { get; }

    internal FacadeData(string root)
    {
        var row = GeneratedTable.Load(root + "metadata/facade.tsv",
            new GeneratedTableSchema("ENEMY_FACADE $71", GeneratedTableKeySemantics.Unique,
                ["attacks", "sprite", "tile-base", "palette", "hole-animation", "source"], ["attacks"],
                headerRequired: true)).SingleRow();
        Attacks = row.SplitRequired(0, ',').Select(int.Parse).ToArray();
        if (Attacks.Length != 4 || Attacks.Any(attack => attack is < 0 or > 2))
            throw row.Invalid(0, "four native attack dispatch entries");
        Sprite = row.RequiredString(1);
        TileBase = row.UnsignedDecimal(2);
        Palette = row.Decimal(3, 0, 7);
        HoleAnimation = row.RequiredString(4);
        _ = row.RequiredString(5);
    }
}

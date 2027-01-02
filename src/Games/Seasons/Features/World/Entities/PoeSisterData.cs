namespace Oracles;

// Source tables shared by both sisters. Positional pairs retain their
// signed Y/X order, rather than duplicating the individual AI tables.
internal sealed class PoeSisterData
{
    internal static readonly PoeSisterData Shared = new();
    private readonly Dictionary<string, byte[]> _values =
        GeneratedTable.Load(SeasonsGameContent.AssetRoot + "objects/poe_sisters.tsv",
            new("Poe Sisters", GeneratedTableKeySemantics.Unique,
                ["label","values"], ["label"], headerRequired:true))
        .Rows.ToDictionary(row => row.RequiredString(0),
            row => row.SplitRequired(1, ',').Select(byte.Parse).ToArray());

    private byte[] Read(string label, int size) =>
        _values.TryGetValue(label,out var values) && values.Length == size ? values :
            throw new InvalidOperationException($"Poe Sisters: {label} requires {size} bytes.");

    internal Vector2 Offset(bool first, int index)
    {
        var table = Read(first ? "table_5e9b" : "table_5e6b", 8);
        return new((sbyte)table[index+1],(sbyte)table[index]);
    }
    internal int CurveAngle(int index) => Read("table_5e73",8)[index];
    internal bool TriesTorch(int cycle)
    {
        var table=Read("flags_5f35",2);
        return (table[cycle>>3] & (1 << (cycle&7))) != 0;
    }
    internal byte Torch(int index) => Read("table_5f37",4)[index];
    internal int HoverHeight(int phase) => (sbyte)Read("table_6047",4)[(phase&0x18)>>3];

    internal bool SwordFacesTarget(int direction, int targetAngle)
    {
        // func_5fec selects the four-byte bitset by display direction.
        var table=Read("table_601e",16);
        int row=direction<4?direction:(direction-4)*2+1;
        return (table[row*4+(targetAngle>>3)]&(1<<(targetAngle&7)))!=0;
    }

    internal (Vector2 Offset,Vector2 Radii) Weapon(int direction)
    {
        var table=Read("seasonsTable_10_6c5b",16);
        int row=direction<4?direction:(direction-4)*2+1;
        int offset=row*4;
        return (new((sbyte)table[offset+1],(sbyte)table[offset]),
            new(table[offset+3],table[offset+2]));
    }
}

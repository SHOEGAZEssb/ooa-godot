namespace Oracles;

internal sealed class GleeokData
{
    internal static readonly GleeokData Shared=new();
    private readonly Dictionary<string,byte[]> _values=GeneratedTable.Load(SeasonsGameContent.AssetRoot+"objects/gleeok.tsv",
        new("Gleeok",GeneratedTableKeySemantics.Unique,["label","values"],["label"],headerRequired:true))
        .Rows.ToDictionary(row=>row.RequiredString(0),row=>row.SplitRequired(1,',').Select(byte.Parse).ToArray());
    internal int WanderAngle(int index)=>_values["gleeokWanderAngles"][index];
    internal Vector2 FireOffset(int index)
    {
        var table=_values["enemyCode06@subid2@stateB@var03_01@table_6a54"];
        return new((sbyte)table[index*2+1],(sbyte)table[index*2]);
    }
    internal int BurstAngle(int index)=>_values["partCode43@table_7245"][index];
}

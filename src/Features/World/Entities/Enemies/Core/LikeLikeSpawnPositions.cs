namespace Oracles;

internal static class LikeLikeSpawnPositions
{
    internal static IReadOnlyList<Vector2> For(string root)=>GeneratedTable.Load(root+"objects/like_like_spawn_positions.tsv",
        new("Like-like spawn positions",GeneratedTableKeySemantics.Unique,["index","y","x"],["index"],headerRequired:true))
        .Rows.OrderBy(row=>row.Decimal(0,0,3)).Select(row=>new Vector2(row.Decimal(2,0,255),row.Decimal(1,0,255))).ToArray();
}

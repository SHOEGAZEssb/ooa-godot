using System.Collections.Concurrent;

namespace Oracles;

internal sealed class DungeonRewardDatabase
{
    private static readonly ConcurrentDictionary<string,Lazy<DungeonRewardDatabase>> Packs=new(StringComparer.Ordinal);
    internal static DungeonRewardDatabase For(string root)=>Packs.GetOrAdd(root,
        static key=>new Lazy<DungeonRewardDatabase>(()=>new(key))).Value;
    internal IReadOnlyList<CutsceneCommand> SmallKeyCommands {get;}
    internal int TreasurePuffWait {get;}

    private DungeonRewardDatabase(string root)
    {
        SmallKeyCommands=CutsceneCommandCatalog.Load(root+"cutscenes/enemy_small_key_commands.tsv");
        var table=GeneratedTable.Load(root+"objects/dungeon_reward_constants.tsv",
            new("common dungeon reward parameters",GeneratedTableKeySemantics.Unique,["key","value"],["key"],headerRequired:true));
        var row = table.SingleRow();
        if (row.RequiredString(0) != "treasure-puff-wait")
            throw row.Invalid(0, "the treasure puff wait operand");
        TreasurePuffWait = row.UnsignedDecimal(1);
    }
}

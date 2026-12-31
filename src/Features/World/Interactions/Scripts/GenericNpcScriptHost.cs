namespace Oracles;

// native initialization supplies the text. A direct entry can still have
// native state-1 writers (palace Zoras). $97 latches its operand on transfer.
internal sealed class GenericNpcScriptHost : NpcInteractionCommandHost
{
    private readonly int _entry;
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, int[]> NativeCursors = new(StringComparer.Ordinal);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Dictionary<(int Subid, int Text),int>> TransferCursors = new(StringComparer.Ordinal);
    internal int? NativeScriptCursor => CurrentCommand is { Source.Script: "genericNpcScript", Source.CommandIndex: >= 0 and < 4 } command
        ? NativeCursors.GetOrAdd(ScriptActor.AssetRoot, LoadNativeCursors)[command.Source.CommandIndex] :
          CurrentCommand is CutsceneEnterGenericNpcCommand &&
          OracleAssetPack.GameFor(ScriptActor.AssetRoot) == OracleGame.Ages &&
          ScriptActor.Record is { Id: AgesInteractionId.FemaleVillager, SubId: >= 1 and <= 5 }
          && TransferCursors.GetOrAdd(ScriptActor.AssetRoot, LoadTransferCursors)
                .TryGetValue((ScriptActor.Record.SubId, ScriptActor.TextId),out int entry) ? entry : null;

    private static Dictionary<(int Subid,int Text),int> LoadTransferCursors(string root)
    {
        var table = GeneratedTable.Load(root + "metadata/female_villager_transfer_cursors.tsv",
            new GeneratedTableSchema("Female villager native transfer cursors",GeneratedTableKeySemantics.Unique,
                ["subid","text_id","cursor"],["subid","text_id"],headerRequired:true));
        return table.Rows.ToDictionary(row => (row.HexByte(0),row.HexWord(1)),row => row.HexWord(2));
    }

    private static int[] LoadNativeCursors(string root)
    {
        var table = GeneratedTable.Load(root + "metadata/generic_npc_script_cursors.tsv",
            new GeneratedTableSchema("Generic NPC source script cursors", GeneratedTableKeySemantics.Unique,
                ["index", "cursor"], ["index"], headerRequired: true));
        var rows = table.Rows.OrderBy(r => r.UnsignedDecimal(0)).ToArray();
        if (rows.Length != 4) throw new InvalidOperationException("Generic NPC source requires exactly four native command cursors.");
        return rows.Select((row, i) => row.UnsignedDecimal(0) == i && row.HexWord(1) is >= 0x4000 and <= 0x7fff
            ? row.HexWord(1) : throw row.Invalid(1, "ordered generic NPC source cursor")).ToArray();
    }
    internal GenericNpcScriptHost(NpcCharacter npc, RoomEntityManager entities, bool transfer)
        : base("Self", entities, CutsceneCommandCatalog.Load(CutsceneCommandCatalog.GenericNpcPath))
    {
        _entry = transfer ? Commands.Single(command => command is CutsceneEnterGenericNpcCommand).Source.CommandIndex : 0;
        BindObject(npc, _entry);
    }

    internal bool RetainsText => _entry != 0 && CurrentCommand is not CutsceneEnterGenericNpcCommand;
    internal void Restart(NpcCharacter npc) => BindObject(npc, _entry);
    public override bool ScriptExecutionBlocked => base.ScriptExecutionBlocked || Entities.IsScriptTextActive();

    public override void ShowText(int textId, string message) =>
        ShowNpcText(textId, message, 0, ScriptActor.TextPosition);

    internal override bool TryInteract(NpcInteractionTarget target, Player player, DialogueBox dialogue)
    {
        Dialogue = dialogue;
        return QueueObjectInteraction(target, player);
    }
}

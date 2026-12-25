
namespace Oracles;

/// <summary>The imported household talk programs and their text chains.</summary>
internal sealed class FamilyNpcScriptDatabase
{
    public string AssetRoot { get; }

    private readonly Dictionary<string, IReadOnlyList<CutsceneCommand>> _scripts =
        new(StringComparer.Ordinal);
    private readonly Dictionary<int, string> _texts = new();
    private readonly Dictionary<int, string> _animations = new();
    private readonly Dictionary<(int Id, int Index), string> _actorScripts = new();

    internal FamilyNpcScriptDatabase(string assetRoot)
    {
        AssetRoot = assetRoot;

        GeneratedTable texts = GeneratedTable.Load(
            AssetRoot + "cutscenes/family_npc_texts.tsv",
            new GeneratedTableSchema("family script texts",
                GeneratedTableKeySemantics.Unique,
                ["text-id", "utf8-base64"], ["text-id"], headerRequired: true));
        foreach (GeneratedTableRow row in texts.Rows)
            _texts.Add(row.HexWord(0), row.Base64Utf8(1));

        GeneratedTable animations = GeneratedTable.Load(
            AssetRoot + "cutscenes/family_npc_animations.tsv",
            new GeneratedTableSchema("family Bipin animations",
                GeneratedTableKeySemantics.Unique,
                ["animation", "encoded-data"], ["animation"], headerRequired: true));
        foreach (GeneratedTableRow row in animations.Rows)
            _animations.Add(row.HexByte(0), row.Base64Utf8(1));

        _scripts = CutsceneCommandCatalog.LoadPrograms(
            AssetRoot + "cutscenes/family_npc_scripts.tsv");
        if (_scripts.Count != 34)
            throw new InvalidOperationException($"Expected 34 household scripts, got {_scripts.Count}.");
        // Ages' past-era Bipin has a distinct source script, but the same
        // family actor dispatcher and interpreter as the present-era actors.
        if (OracleAssetPack.GameFor(assetRoot) == OracleGame.Ages)
        {
            var program = CutsceneCommandCatalog.Load(AssetRoot + "cutscenes/past_bipin_commands.tsv");
            ValidatePastBipin(program);
            _scripts.Add("bipinScript3", program);
        }

        GeneratedTable actorScripts = GeneratedTable.Load(
            AssetRoot + "cutscenes/family_actor_scripts.tsv",
            new GeneratedTableSchema("native family actor script tables",
                GeneratedTableKeySemantics.Unique,
                ["id", "index", "script"], ["id", "index"], headerRequired: true));
        foreach (GeneratedTableRow row in actorScripts.Rows)
            _actorScripts.Add((row.HexByte(0), row.HexByte(1)), row.RequiredString(2));
        // The last Bipin entry is the past-era actor, exclusive to Ages.
        const int commonSlots = 49;
        int expected = OracleAssetPack.GameFor(assetRoot) == OracleGame.Seasons ? commonSlots : commonSlots + 1;
        if (_actorScripts.Count != expected)
            throw new InvalidOperationException(
                $"Expected {expected} native family script slots, got {_actorScripts.Count}.");
    }

    private static void ValidatePastBipin(IReadOnlyList<CutsceneCommand> commands)
    {
        if (commands.Count != 13 ||
            commands[0] is not CutsceneInitCollisionsCommand
                { Actor: "Family" } ||
            commands[2] is not CutsceneCheckAButtonCommand
                { Actor: "Family" } ||
            commands[4] is not CutsceneRoomFlagBranchCommand
                {
                    Flag: OracleSaveData.RoomFlagItem,
                    TargetCommand: 11
                } ||
            commands[6] is not CutsceneGiveItemCommand
                {
                    TreasureId: TreasureId.GashaSeed,
                    Parameter: 0x08
                } ||
            commands[7] is not CutsceneWaitCommand { Frames: 1 } ||
            commands[8] is not CutsceneCheckTextCommand ||
            // mainScripts.bipinScript3 copies its body to wBigBuffer;
            // scriptCmd_jump clears carry for both in-buffer loop targets.
            commands[10] is not CutsceneBranchYieldCommand { TargetCommand: 1 } ||
            commands[12] is not CutsceneBranchYieldCommand { TargetCommand: 1 })
        {
            throw new InvalidOperationException(
                "bipinScript3 command stream diverges from its source loop.");
        }
    }

    internal IReadOnlyList<CutsceneCommand> Script(NpcRecord record)
    {
        string name = ScriptName(record);
        return _scripts.TryGetValue(name, out IReadOnlyList<CutsceneCommand>? commands)
            ? commands
            : throw new InvalidOperationException($"Missing imported family script {name}.");
    }

    internal bool HasScript(NpcRecord record) => ScriptName(record) switch
    {
        "childScript00" => false,
        _ => true
    };

    internal string Text(int textId) => _texts.TryGetValue(textId, out string? text)
        ? text
        : throw new InvalidOperationException($"Family script requested missing TX_{textId:x4}.");

    internal string Animation(int animation) => _animations.TryGetValue(animation,
        out string? encoded) ? encoded : throw new InvalidOperationException(
            $"Family script requested missing Bipin animation ${animation:x2}.");

    private string ScriptName(NpcRecord record)
    {
        int index = record.Id == InteractionId.Child ? record.Var03 : record.SubId;
        return _actorScripts.TryGetValue((record.Id, index), out string? script)
            ? script : throw new InvalidOperationException(
                $"No native family script slot for {record.Group}:{record.Room:x2} " +
                $"${record.Id:x2} index ${index:x2}.");
    }
}

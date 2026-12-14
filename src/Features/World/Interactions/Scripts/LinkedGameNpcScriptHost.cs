
namespace Oracles;

/// <summary>linkedGameNpcScript for Ages linked-secret givers.</summary>
internal sealed class LinkedGameNpcScriptHost : NpcInteractionCommandHost
{
    private const string HasExtraTextBinding = "LinkedNpcHasExtraText";
    private readonly LinkedGameNpcDatabase _database;
    private LinkedGameNpcDatabaseRecord _record;
    private LinkedSecretText _loaded;
    private string _secret = string.Empty;
    private int _nextInitialChoice;

    public LinkedGameNpcScriptHost(
        RoomSession rooms,
        RoomEntityManager entities,
        DialogueBox dialogue,
        IReadOnlyList<CutsceneCommand> commands,
        LinkedGameNpcDatabase database)
        : base("LinkedNpc", rooms, entities, dialogue, commands)
    {
        _database = database;
    }

    protected override bool MatchesAndPrepare(NpcCharacter npc)
    {
        if (!_database.TryGet(
                npc.Record, out LinkedGameNpcDatabaseRecord record))
        {
            return false;
        }
        if (HasState && _record != record)
            Cancel();
        _record = record;
        return true;
    }

    public override bool MemoryEquals(string binding, int value)
    {
        if (binding != HasExtraTextBinding)
        {
            throw new InvalidOperationException(
                $"linkedGameNpcScript cannot read '{binding}'.");
        }
        return (_record.HasExtraText ? 1 : 0) == value;
    }

    public override void ShowLoadedText()
    {
        ShowNpcText(_loaded.Id, LinkedSecretDialogue.InsertSecret(_loaded.Message, _secret),
            0, ScriptActor.TextPosition, _nextInitialChoice);
        _nextInitialChoice = 0;
    }

    public override void RunNativeHandler(string handler)
    {
        switch (handler)
        {
            case "linkedNpc_initHighTextIndex":
            case "linkedNpc_checkHasExtraTextBox":
                return;
            case "linkedNpc_generateSecret":
                _secret = _database.BeginSecret(_record.Dialogue, Rooms.SaveData);
                return;
            default:
                _loaded = _record.Dialogue.Select(handler);
                return;
        }
    }

    protected override void OnTextOptionConsumed(int choice)
    {
        if (choice == 1)
            _nextInitialChoice = 1;
    }

    protected override void ResetHostState()
    {
        base.ResetHostState();
        _record = default;
        _loaded = default;
        _secret = string.Empty;
        _nextInitialChoice = 0;
    }
}

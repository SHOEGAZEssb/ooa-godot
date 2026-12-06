namespace Oracles;

// Native initialization supplies the text. A direct entry can still have
// native state-1 writers (palace Zoras). $97 latches its operand on transfer.
internal sealed class GenericNpcScriptHost : NpcInteractionCommandHost
{
    private readonly int _entry;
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

namespace Oracles;

/// <summary>Native imported dialogue loops for the two ordinary pickaxe-worker variants.</summary>
internal sealed class PickaxeWorkerScriptHost : NpcInteractionCommandHost
{
    private readonly PickaxeWorkerRoomEntity _owner;
    private readonly BlackTowerWorkerDatabase? _tower;

    internal PickaxeWorkerScriptHost(PickaxeWorkerRoomEntity owner, RoomEntityManager entities,
        BlackTowerWorkerDatabase? tower)
        : base(owner, entities, CutsceneCommandCatalog.Load(AgesGameContent.AssetRoot +
            $"cutscenes/pickaxe_worker_{owner.Npc.Record.SubId:x2}_commands.tsv"))
    {
        _owner = owner;
        _tower = tower;
    }

    public override bool ScriptExecutionBlocked => base.ScriptExecutionBlocked || Entities.IsScriptTextActive();

    internal override bool TryInteract(NpcInteractionTarget target, Player player, DialogueBox dialogue)
    {
        Dialogue = dialogue;
        return QueueObjectInteraction(target, player);
    }

    public override void RunNativeHandler(string handler)
    {
        if (_tower is null) throw UnsupportedCommand(handler);
        switch (handler)
        {
            case "pickaxeWorker_setAnimationFromVar03":
                _owner.SetAnimation(_tower.PickaxeAnimation(_owner.ReadByte(0x43) & 7));
                return;
            case "pickaxeWorker_chooseRandomBlackTowerText":
                int text = _tower.PickaxeText(ScriptRandom.Next().Value & 7);
                ScriptActor.SetDialogue(text, _tower.Text(text), false);
                return;
            default:
                throw UnsupportedCommand(handler);
        }
    }
}

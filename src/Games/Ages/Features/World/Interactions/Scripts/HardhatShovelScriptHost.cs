namespace Oracles;

/// <summary>INTERAC_HARDHAT_WORKER $58:$00 imported Shovel conversation.</summary>
internal sealed class HardhatShovelScriptHost : NpcInteractionCommandHost
{
    private readonly BlackTowerShovelWorkerRoomEntity _owner;
    private readonly BlackTowerWorkerDatabase _database;

    internal HardhatShovelScriptHost(BlackTowerShovelWorkerRoomEntity owner, RoomEntityManager entities,
        BlackTowerWorkerDatabase database)
        : base(owner, entities, CutsceneCommandCatalog.Load(AgesGameContent.AssetRoot +
            "cutscenes/hardhat_shovel_commands.tsv"), actorName: "Hardhat")
    {
        _owner = owner;
        _database = database;
    }

    public override bool ScriptExecutionBlocked => base.ScriptExecutionBlocked || Entities.IsScriptTextActive();

    internal override bool TryInteract(NpcInteractionTarget target, Player player, DialogueBox dialogue)
    {
        Dialogue = dialogue;
        return QueueObjectInteraction(target, player);
    }

    public override int ReadMemory(string binding) => binding == "HardhatVar03" ? _owner.ReadByte(0x43)
        : throw UnsupportedCommand($"read '{binding}'");

    public override bool RoomFlagSet(int flag) => flag == OracleSaveData.RoomFlagItem
        ? Entities.ActiveRoomHasFlag(Entities.SaveData, (byte)flag)
        : throw UnsupportedCommand($"read room flag ${flag:x2}");

    public override void ShowText(int textId, string message)
    {
        if (textId is not (0x1000 or 0x1001 or 0x1002) || message != _database.Text(textId))
            throw UnsupportedCommand($"show TX_{textId:x4}");
        ShowNpcText(textId, message, 0, null);
    }

    public override void RunNativeHandler(string handler)
    {
        if (handler != "turnToFaceLink") throw UnsupportedCommand(handler);
        int angle = OracleObjectMovement.Shared.RelativeAngle(ScriptActor.Position, ScriptPlayer.PrecisePosition);
        _owner.SetAnimation(((angle + 4) & 0x18) >> 3);
    }
}


namespace Oracles;

/// <summary>INTERAC_HARDHAT_WORKER $58:$00 Shovel script.</summary>
internal sealed class HardhatShovelScriptHost : NpcInteractionCommandHost
{
    private const string Var03Binding = "HardhatVar03";
    private readonly BlackTowerWorkerDatabase _database;

    public HardhatShovelScriptHost(
        RoomSession rooms,
        RoomEntityManager entities,
        DialogueBox dialogue,
        IReadOnlyList<CutsceneCommand> commands,
        BlackTowerWorkerDatabase database)
        : base("Hardhat", rooms, entities, dialogue, commands)
    {
        _database = database;
    }

    protected override bool MatchesAndPrepare(NpcCharacter npc) =>
        npc.Record is { Id: AgesInteractionId.HardhatWorker, SubId: 0x00 };

    public override int ReadMemory(string binding)
    {
        if (binding != Var03Binding)
        {
            throw new InvalidOperationException(
                $"hardhatWorkerSubid00Script cannot read '{binding}'.");
        }
        return ScriptActor.Record.Var03;
    }

    public override bool RoomFlagSet(int flag)
    {
        if (flag != OracleSaveData.RoomFlagItem)
        {
            throw new InvalidOperationException(
                $"hardhatWorkerSubid00Script cannot read room flag ${flag:x2}.");
        }
        return Rooms.SaveData.HasRoomFlag(
            Rooms.ActiveGroup,
            Rooms.CurrentRoom.Id,
            OracleSaveData.RoomFlagItem);
    }

    public override void ShowText(int textId, string message)
    {
        if (textId is not (0x1000 or 0x1001 or 0x1002) ||
            message != _database.Text(textId))
        {
            throw new InvalidOperationException(
                $"hardhatWorkerSubid00Script requested invalid TX_{textId:x4}.");
        }
        ScriptActor.SetDialogue(textId, message, canFace: true);
        ShowDialogue(message, choice: false);
    }

    public override void SetActorAnimation(
        string actor,
        int animation,
        string encodedAnimation)
    {
        string expected = _database.Visual("hardhat-work").Animation;
        if (animation != 4 || encodedAnimation != expected)
        {
            throw new InvalidOperationException(
                $"Hardhat animation ${animation:x2} diverges from imported " +
                "animation $04.");
        }
        RequireActor(actor).SetScriptAnimation(encodedAnimation);
    }

    public override void RunNativeHandler(string handler)
    {
        if (handler != "turnToFaceLink")
        {
            throw new InvalidOperationException(
                $"Unknown hardhat native handler '{handler}'.");
        }
        ScriptActor.FaceToward(ScriptPlayer.Position);
    }

    protected override void ResetHostState()
    {
        if (HasState)
        {
            ScriptActor.SetScriptAnimation(
                _database.Visual("hardhat-work").Animation);
        }
    }

}

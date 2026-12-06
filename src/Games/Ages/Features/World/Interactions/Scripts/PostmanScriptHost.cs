
namespace Oracles;

/// <summary>Room 2:2f INTERAC_POSTMAN $55:$00 and postmanScript.</summary>
internal sealed class PostmanScriptHost : NpcInteractionCommandHost
{
    private const int PoeClock = 0x00;
    private const int Stationery = 0x01;
    private const int Var3f = 0x3f;

    private readonly InventoryState _inventory;

    internal PostmanScriptHost(
        RoomSession rooms,
        RoomEntityManager entities,
        DialogueBox dialogue,
        IReadOnlyList<CutsceneCommand> commands,
        InventoryState inventory)
        : base("Postman", rooms, entities, dialogue, commands)
    {
        _inventory = inventory;
    }

    internal int MovementCounter => ActorMovementCounter("Postman");
    internal void Bind(PostmanCharacter postman) => BindObject(postman);
    internal void Advance(Player player) => AdvanceObject(player);

    public override bool TryInteract(NpcInteractionTarget target, Player player) =>
        MatchesAndPrepare(target.Npc) && QueueObjectInteraction(target, player);

    protected override bool MatchesAndPrepare(NpcCharacter npc) =>
        npc is PostmanCharacter &&
        npc.Record is
        {
            Group: 2,
            Room: 0x2f,
            Id: AgesInteractionId.Postman,
            SubId: 0x00,
            Var03: 0x00
        };

    public override bool RoomFlagSet(int flag)
    {
        if (flag != OracleSaveData.RoomFlagItem)
        {
            throw new InvalidOperationException(
                $"postmanScript cannot read room flag ${flag:x2}.");
        }
        return Rooms.SaveData.HasRoomFlag(
            Rooms.ActiveGroup,
            Rooms.CurrentRoom.Id,
            OracleSaveData.RoomFlagItem);
    }

    public override bool TradeItemEquals(int value)
    {
        if (value != PoeClock)
        {
            throw new InvalidOperationException(
                $"postmanScript cannot compare trade item ${value:x2}.");
        }
        return _inventory.HasTreasure(TreasureId.TradeItem) &&
            _inventory.TradeItem == PoeClock;
    }

    public override void ShowText(int textId, string message)
    {
        if (textId is < 0x0b03 or > 0x0b06 ||
            string.IsNullOrEmpty(message))
        {
            throw new InvalidOperationException(
                $"postmanScript requested invalid TX_{textId:x4}.");
        }
        ShowDialogue(message, choice: textId == 0x0b04);
    }

    public override void WriteObjectByte(
        string actor,
        int address,
        int value)
    {
        if (address != Var3f || value != 1)
        {
            throw new InvalidOperationException(
                $"postmanScript wrote unexpected object byte " +
                $"${address:x2}=${value:x2}.");
        }
        RequirePostman(actor).SetLeaving();
    }

    public override void SetActorMovementAnimation(
        string actor,
        int angle,
        string encodedAnimation) =>
        RequirePostman(actor).SetMovementAnimation(
            angle, encodedAnimation);

    public override void MoveActorAtSpeed(
        string actor,
        int speed,
        int angle) =>
        RequirePostman(actor).MoveAtSpeed(Entities.RuntimeState, speed, angle);

    public override void ScriptEnded()
    {
        ScriptActor.SetScriptButtonSensitive(false);
        ScriptActor.SetActive(false);
    }

    private PostmanCharacter RequirePostman(string actor)
    {
        NpcCharacter npc = RequireActor(actor);
        return npc as PostmanCharacter ??
            throw new InvalidOperationException(
                "postmanScript actor is not a PostmanCharacter.");
    }

}

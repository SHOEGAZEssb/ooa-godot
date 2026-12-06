
namespace Oracles;

/// <summary>Past INTERAC_BIPIN $28:$0a and bipinScript3.</summary>
internal sealed class PastBipinScriptHost : NpcInteractionCommandHost
{
    private readonly BipinBlossomFamilyStateResolver _family;

    public PastBipinScriptHost(
        RoomSession rooms,
        RoomEntityManager entities,
        DialogueBox dialogue,
        IReadOnlyList<CutsceneCommand> commands,
        BipinBlossomFamilyStateResolver family)
        : base("PastBipin", rooms, entities, dialogue, commands)
    {
        _family = family;
    }

    protected override bool MatchesAndPrepare(NpcCharacter npc) =>
        npc.Record is { Id: InteractionId.Bipin, SubId: 0x0a };

    public override bool RoomFlagSet(int flag)
    {
        if (flag != OracleSaveData.RoomFlagItem)
        {
            throw new InvalidOperationException(
                $"bipinScript3 cannot read room flag ${flag:x2}.");
        }
        return Rooms.SaveData.HasRoomFlag(
            Rooms.ActiveGroup,
            Rooms.CurrentRoom.Id,
            OracleSaveData.RoomFlagItem);
    }

    public override void ShowText(int textId, string message)
    {
        if (textId is < 0x4311 or > 0x4313)
        {
            throw new InvalidOperationException(
                $"bipinScript3 requested unknown TX_{textId:x4}.");
        }
        Dialogue resolved = _family.Text(textId, Rooms.SaveData);
        if (string.IsNullOrEmpty(message))
        {
            throw new InvalidOperationException(
                $"Imported TX_{textId:x4} is empty.");
        }
        ShowDialogue(resolved.Message, choice: false);
    }

}

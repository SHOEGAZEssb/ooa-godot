
namespace Oracles;

/// <summary>INTERAC_MAKU_TREE subid $00, the repeating story advice lanes.</summary>
internal sealed class MakuTreeAdviceEvent : MakuTreeConversationHost, IRoomEntryEvent, ICutsceneCommandHost
{
    private readonly MakuTreeAdviceDatabase _database = new();
    private MakuTreeAdviceRecord _record;

    internal MakuTreeAdviceEvent(RoomEventContext context) : base(context) { }

    public bool Matches(int group, OracleRoomData room) =>
        group == _database.Graphics.Group && room.Id == _database.Graphics.Room &&
        _database.TryGet(Context.Rooms.SaveData.MakuTreeState,
            Context.Rooms.SaveData.IsLinkedGame, out _);

    public void ReleaseOutgoingActors(int group, OracleRoomData room)
    {
        // room-entry cutscenes can claim the destination before CancelAll.
        // The old tree and its A-button script belong only to their room.
        if (HasState && !Matches(group, room))
            Cancel();
    }

    public void Start(OracleRoomData room)
    {
        OracleSaveData save = Context.Rooms.SaveData;
        if (!_database.TryGet(save.MakuTreeState, save.IsLinkedGame, out _record))
            throw new InvalidOperationException($"makuTree.s:@initSubid00 unsupported state ${save.MakuTreeState:x2}.");
        SavedEventRecord graphics = _database.Graphics;
        NpcCharacter tree = Context.RequireNpc(graphics.Group, room.Id,
            graphics.InteractionId, graphics.SubId, "INTERAC_MAKU_TREE");
        int text = (_record.TextId & 0xff) - (save.IsLinkedGame ? 0x20 : 0);
        // The native subid00 first visit selects the mode via the
        // script body's object-byte jump table. Its first animation/collision
        // command is admitted on the following interaction visit.
        StartTree(tree, 0, _database.Commands(_record.Mode), scriptVisitsOnInitialization: 0,
            mode: _record.Mode, text: text);
    }

    void ICutsceneCommandHost.RunNativeHandler(string handler)
    {
        string[] parts = handler.Split(':');
        if (parts.Length != 2 || parts[1] is not ("00" or "01") ||
            parts[0] is not ("makuTree_showTextWithOffset" or "makuTree_showTextWithOffsetAndUpdateMapText"))
            throw new InvalidOperationException($"Unsupported Maku Tree advice helper '{handler}'.");
        bool second = parts[1] == "01";
        if (parts[0] == "makuTree_showTextWithOffsetAndUpdateMapText")
            Context.Rooms.SaveData.SetMakuMapTextPresent((second ? _record.SecondTextId : _record.TextId) & 0xff);
        Context.ShowDialogue(second ? _record.SecondText : _record.Text,
            second ? _record.SecondPosition : _record.Position);
    }

}

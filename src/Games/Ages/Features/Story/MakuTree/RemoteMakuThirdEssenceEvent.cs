namespace Oracles;

/// <summary>
/// Owns dynamic INTERAC_REMOTE_MAKU_CUTSCENE $8a:$00/v$04 after the post-D3
/// controller returns Link to room 0:ba.
/// </summary>
internal sealed class RemoteMakuThirdEssenceEvent : RemoteMakuEvent
{
    private readonly RemoteMakuThirdEssenceDatabase _database;

    internal RemoteMakuThirdEssenceEvent(RoomEventContext context)
        : this(context, RoomEventSourceData.Shared.MakuThird)
    {
    }

    private RemoteMakuThirdEssenceEvent(
        RoomEventContext context,
        RemoteMakuThirdEssenceDatabase database)
        : base(context, database)
    {
        _database = database;
    }

    internal RemoteMakuThirdEssenceDatabase Database => _database;
    internal bool AllocateAfterPostD3(
        int pastFlagGroup,
        int pastFlagRoom,
        int pastRoomFlag,
        int standardGlobalFlag)
    {
        RemoteMakuEventRecord record = _database.Record;
        var room = Context.Rooms.CurrentRoom;
        var source = new NativeObjectInstruction(0, 0, 2, false, 0,
            record.InteractionId, record.SubId, 0, 0, 0, record.Var03, 0, 0,
            "miscCutscenes.s:blackTowerExplanationCutsceneHandler@cbb8_01@state6");

        return Context.Entities.TryAllocateInteraction(() =>
            new RemoteMakuPlacedInteraction(Context, room, source, record,
                () =>
                {
                    OracleSaveData save = Context.Rooms.SaveData;
                    if ((save.ReadWramByte(AgesWramAddress.wEssencesObtained) & record.EssenceMask) == 0)
                        return false;
                    // remoteMakuCutscene.s @val04 writes these flags before
                    // the common admission check for room flag $40.
                    save.SetRoomFlag(pastFlagGroup, pastFlagRoom, checked((byte)pastRoomFlag));
                    if (!save.IsLinkedGame)
                        save.SetGlobalFlag(standardGlobalFlag);
                    return MatchesEssenceRoom(Context.Rooms.ActiveGroup, room);
                },
                state => Begin(state), AdvancePlacedScript, () => NativeWaitCursor)) is not null;
    }
}

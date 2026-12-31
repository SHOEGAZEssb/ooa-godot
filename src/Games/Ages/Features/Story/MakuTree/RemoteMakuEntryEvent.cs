namespace Oracles;

/// <summary>Source binding of a placed remote Maku interaction.</summary>
internal interface IRemoteMakuPlacedEvent
{
    RemoteMakuEventRecord Placement { get; }
    IRoomEntity CreatePlacedActor(OracleRoomData room, NativeObjectInstruction source);
}

/// <summary>Room-entry lifecycle for placed INTERAC_REMOTE_MAKU_CUTSCENE $8a variants.</summary>
internal abstract class RemoteMakuEntryEvent<TDatabase>(
    RoomEventContext context, TDatabase database) : RemoteMakuEvent(context, database), IRemoteMakuPlacedEvent
    where TDatabase : RemoteMakuEventDatabase
{
    internal TDatabase Database { get; } = database;
    RemoteMakuEventRecord IRemoteMakuPlacedEvent.Placement => Record;

    public virtual bool Matches(int group, OracleRoomData room) => MatchesEssenceRoom(group, room);

    public IRoomEntity CreatePlacedActor(OracleRoomData room, NativeObjectInstruction source) =>
        new RemoteMakuPlacedInteraction(Context, room, source, Record,
            () => Matches(Context.Rooms.ActiveGroup, room), state => Begin(state), AdvancePlacedScript, () => NativeWaitCursor);
}

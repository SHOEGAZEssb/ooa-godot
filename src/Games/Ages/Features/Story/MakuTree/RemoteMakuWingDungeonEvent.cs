namespace Oracles;

/// <summary>Source binding for objectData7e69's dynamically allocated $8a:$00/v$01.</summary>
internal sealed class RemoteMakuWingDungeonEvent(RoomEventContext context) :
    RemoteMakuEntryEvent<RemoteMakuWingDungeonDatabase>(context, RoomEventSourceData.Shared.MakuWing)
{
    public override bool Matches(int group, OracleRoomData room) =>
        group == Record.Group && room.Id == Record.Room &&
        !Context.Rooms.SaveData.HasRoomFlag(group, room.Id, (byte)Record.RoomFlag);

    internal bool StartWarning()
    {
        if (!Matches(Context.Rooms.ActiveGroup, Context.Rooms.CurrentRoom)) return false;
        Context.Entities.ParseNativeObjectStream("objectData7e69");
        return true;
    }
}

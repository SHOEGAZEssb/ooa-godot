namespace Oracles;

// headSmelter.s $53:$00. State 1 faces Link and blocks his path. State 2 follows the escape script.
internal sealed class SeasonsTempleSmelterRoomEntity : NativeNpcRoomEntity
{
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;
    internal SeasonsTempleSmelterRoomEntity(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room)
        : base(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    { _session = session; _data = data; }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (_session.Save.HasRoomFlag(Npc.Record.Group, Npc.Record.Room, 0x80))
        { Delete(); return false; }
        Npc.SetScriptVisible(true);
        Npc.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(0x82));
        Script = new SeasonsSmelterScriptHost(this, _session, _data, "headSmelterAtTempleScript");
        return false;
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (ReadByte(0x44) != 2) return false;
        Npc.SetBlocksLink(false);
        Npc.AdvanceAnimationUpdates(1);
        Script!.AdvanceObjectUpdate(frame.Player);
        return true;
    }
}

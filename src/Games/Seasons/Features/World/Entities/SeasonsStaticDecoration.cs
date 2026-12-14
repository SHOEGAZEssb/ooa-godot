namespace Oracles;

internal sealed class SeasonsStaticDecoration : NativeNpcRoomEntity
{
    internal SeasonsStaticDecoration(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room)
        : base(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), _ => string.Empty) { Npc.SetBlocksLink(false); }
    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        const int visible = 0x5a, behindLink = 0x82, lowPriority = 0x83;
        int flags = Npc.Record.SubId == FamilyHouse ? behindLink : lowPriority;
        WriteByte(visible, flags);
        Npc.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(flags));
        Npc.SetScriptVisible(true);
        return false;
    }
    internal const int FamilyHouse = 1;
    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    { Npc.AdvanceAnimationUpdates(1); return true; }
    protected override void AdvanceNpc(RoomEntityFrame frame) { }
}

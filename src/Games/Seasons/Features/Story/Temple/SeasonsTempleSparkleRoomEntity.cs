namespace Oracles;

internal sealed class SeasonsTempleSparkleRoomEntity : NativeNpcRoomEntity
{
    private readonly SeasonsGameplaySession _session;
    public override bool UpdatesDuringDialogue => true;
    public override bool UpdatesDuringRoomEntityFreeze => true;
    internal SeasonsTempleSparkleRoomEntity(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room)
        : base(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(0x84, index), _ => string.Empty)
    {
        _session = session;
        Npc.SetScriptVisible(false); Npc.SetBlocksLink(false);
        // sparkle.s loads its header on every state-zero visit, including
        // births later in the same interaction pass as its source actor.
        InitializationGraphics = () => InteractionGraphicsHeaders.For(AssetRoot).Get(source.Id,source.SubId);
        InitializationGraphicsOnlyOnRoomArrival = false;
    }
    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        WriteByte(0x40, ReadByte(0x40) | 0x80);
        int subid = ReadByte(0x42);
        if (subid == 0) WriteByte(0x46, 120);
        if (subid == 8) WriteByte(0x46, 0xc2);
        int visible = subid is 4 or 8 ? 0x80 : subid is 0 or 7 ? 0x82 : 0x81;
        WriteByte(0x5a, visible); Npc.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(visible)); Npc.SetScriptVisible(true);
        return false;
    }
    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        int subid = ReadByte(0x42);
        if (subid == 3)
        {
            int y = ((ReadByte(0x4b) << 8) | ReadByte(0x4a)) - 0x40;
            WriteByte(0x4a, y & 255);
            WriteByte(0x4b, y >> 8);
        }
        if (subid == 8)
        {
            TakeNativePositionFrom((ReadByte(0x57) << 8) | ReadByte(0x56));
        }
        if (subid is 0 or 7 or 8)
        {
            WriteByte(0x46, ReadByte(0x46) - 1);
            if (ReadByte(0x46) == 0) { Delete(); return true; }
            Npc.AdvanceAnimationUpdates(1); Npc.SetScriptVisible((_session.FrameCounter & 1) == 0); return true;
        }
        if (subid == 4)
        {
            if ((_session.Memory.ReadField("wTmpcfc0") & 1) != 0) { Delete(); return true; }
            Npc.AdvanceAnimationUpdates(1); Npc.SetScriptVisible((_session.FrameCounter & 1) == 0); return true;
        }
        if (Npc.CurrentAnimationParameter == 0xff) Delete(); else Npc.AdvanceAnimationUpdates(1);
        return true;
    }
    protected override void AdvanceNpc(RoomEntityFrame frame) { }
}

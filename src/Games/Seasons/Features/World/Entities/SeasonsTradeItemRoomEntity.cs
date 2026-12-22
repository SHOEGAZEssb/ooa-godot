namespace Oracles;

// tradeItem.s: the displayed trade item occupies a solid interaction slot until
// the script sets its subid bit. The separate giveitem opcode owns the reward.
internal sealed class SeasonsTradeItemRoomEntity : NativeNpcRoomEntity
{
    private const int RemovalFlags = 0xcfde;
    internal const int Fish = 6, Megaphone = 7, Mushroom = 8;
    private readonly OracleRuntimeState _memory;

    internal SeasonsTradeItemRoomEntity(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room)
        : base(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    {
        _memory = session.Memory;
    }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        const int radius = 6, visible = 0x5a, visibleC0 = 0xc0;
        Npc.SetCollisionRadii(radius, radius);
        Npc.SetBlocksLink(true);
        WriteByte(visible, visibleC0);
        Npc.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(visibleC0));
        Npc.SetScriptVisible(true);
        return false;
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        // checkFlag indexes the bit array at $cfde. The Mushroom is bit 0 of $cfdf.
        int bit = Npc.Record.SubId;
        if ((_memory.ReadWramByte(RemovalFlags + bit / 8) & (1 << (bit % 8))) != 0) Delete();
        else Npc.PreventPlayerPassing(frame.Player);
        return true;
    }
}

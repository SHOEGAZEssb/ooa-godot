namespace Oracles;

internal sealed class SeasonsWoodenTunnelRoomEntity : NativeNpcRoomEntity
{
    private readonly RoomEntityManager _entities;
    private readonly OracleRoomData _room;
    private readonly byte _position;

    internal SeasonsWoodenTunnelRoomEntity(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room)
        : base(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), _ => string.Empty)
    {
        _entities = session.Entities;
        _room = room;
        _position = (byte)room.GetPackedPosition(Npc.Position);
        Npc.SetBlocksLink(false);
        InitializationGraphics = () => InteractionGraphicsHeaders.For(AssetRoot).Get(source.Id, source.SubId);
    }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        const int radius = 7, visible = 0x5a, priority = 0x81;
        Npc.SetCollisionRadii(radius, radius);
        SetAnimation(Npc.Record.SubId);
        WriteByte(visible, priority);
        Npc.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(priority));
        Npc.SetScriptVisible(true);
        return false; // woodenTunnel.s leaves the room collision untouched on entry.
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        _room.SetPackedTileCollision(_position, WoodenTunnelCollision.ForLink(Npc.Record.SubId, frame.Player, _entities));
        return true;
    }
}

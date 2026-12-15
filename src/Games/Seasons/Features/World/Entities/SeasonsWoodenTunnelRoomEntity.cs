namespace Oracles;

internal sealed class SeasonsWoodenTunnelRoomEntity : NativeNpcRoomEntity
{
    private readonly SeasonsGameplaySession _session;
    private readonly OracleRoomData _room;
    private readonly byte _position;

    internal SeasonsWoodenTunnelRoomEntity(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room)
        : base(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), _ => string.Empty)
    {
        _session = session;
        _room = room;
        _position = (byte)room.GetPackedPosition(Npc.Position);
        Npc.SetBlocksLink(false);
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
        const int companionBit = 1, horizontalStart = 2;
        const byte solid = 0x0f, verticalBridge = 0x11, horizontalBridge = 0x19;
        var memory = _session.Memory;
        var entities = _session.Entities;
        // Reserved ITEM C outlives the grab while the thrown tile or entity is in flight.
        bool blocked = frame.Player.GrabStateActive || memory.ReadField("wLinkGrabState") != 0 ||
            (memory.ReadField("wLinkObjectIndex") & companionBit) != 0 ||
            entities.Bracelet?.LiftedObject != null || entities.ReservedBraceletChildActive;
        _room.SetPackedTileCollision(_position, blocked ? solid :
            Npc.Record.SubId < horizontalStart ? verticalBridge : horizontalBridge);
        return true;
    }
}

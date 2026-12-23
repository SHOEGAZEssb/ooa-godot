namespace Oracles;

// datingRosaEvent.s $31:$02 reserves one invisible slot for the entire beach.
internal sealed class StarOreSearch(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
    NativeObjectInstruction source, OracleRoomData room) : NativeNpcRoomEntity(
        data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
        index => data.Animation(source.Id, index), data.Text), IScrollPersistentRoomEntity
{
    private const int TargetRoom = 0x70, TargetTile = 0x71, LastRoom = 0x72;
    private const int Enabled = 0x40, Reserved = 2, FirstBeachRow = 0x60;
    private const string SearchOwner = "wcc84";
    public bool PersistsAcrossScroll => !Finished && NativeObjectEnabledState.IsRetained(ReadByte(Enabled));
    public void EnterRoom(OracleRoomData destination) { }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        Npc.SetBlocksLink(false);
        if (session.Save.HasGlobalFlag(SeasonsGlobalFlag.StarOreFound) || session.Memory.ReadField(SearchOwner) != 0)
        {
            Delete();
            return false;
        }
        session.Memory.SetField(SearchOwner, Npc.NativeState!.Page);
        WriteByte(Enabled, ReadByte(Enabled) | Reserved);
        var locations = data.NativeTable("star-ore-locations");
        const int locationMask = 3, bytesPerLocation = 2;
        int offset = (session.Random.Next().Value & locationMask) * bytesPerLocation;
        WriteByte(TargetRoom, locations[offset]);
        WriteByte(TargetTile, locations[offset + 1]);
        WriteByte(LastRoom, byte.MaxValue);
        return false;
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        var current = session.Room;
        if (ReadByte(LastRoom) == current.Id) return true;
        WriteByte(LastRoom, current.Id);
        if (current.Id == ReadByte(TargetRoom))
        {
            // native code records the room before allocation. A full pool waits for re-entry.
            var center = OracleRoomData.MetatileCenter(ReadByte(TargetTile));
            var ore = session.Entities.Treasures.GetObject(SeasonsTreasureId.StarOre, 0);
            session.Entities.TryCreateGroundTreasure(GroundTreasureGrantRequest.FromPlacedObject(
                current, source with { X = (int)center.X, Y = (int)center.Y }, ore));
        }
        else if (session.Inventory.HasTreasure(SeasonsTreasureId.StarOre) || current.Id < FirstBeachRow)
        {
            if (session.Inventory.HasTreasure(SeasonsTreasureId.StarOre))
                session.Save.SetGlobalFlag(SeasonsGlobalFlag.StarOreFound);
            session.Memory.SetField(SearchOwner, 0);
            Delete();
        }
        return true;
    }

    public override void ReleaseNativeInteractionSlot()
    {
        if (Npc.NativeState is { } state && session.Memory.ReadField(SearchOwner) == state.Page)
            session.Memory.SetField(SearchOwner, 0);
        base.ReleaseNativeInteractionSlot();
    }
}

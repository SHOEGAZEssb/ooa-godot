namespace Oracles;

// portalSpawner.s: the visible portal waits for the covered tile to become $e6.
internal sealed class SeasonsPortalSpawnerRoomEntity : NativeNpcRoomEntity, IAlwaysUpdateDuringScreenTransitionRoomEntity
{
    private const int Enabled = 0x40, State = 0x44, Visible = 0x5a;
    private const int WaitingForTile = 1, Animating = 2;
    private const byte AlwaysUpdate = 0x81, VisibleLowPriority = 0x83, PortalTile = 0xe6;
    private const int Overworld = 0, Subrosia = 1, Indoors = 3;
    private readonly OracleRoomData _room;
    private readonly OracleSaveData _save;
    public override bool UpdatesDuringDialogue => true;
    public override bool UpdatesDuringRoomEntityFreeze => true;
    public void UpdateDuringScreenTransition(RoomEntityFrame frame) => UpdateFrame(frame, []);
    internal SeasonsPortalSpawnerRoomEntity(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room)
        : base(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    {
        InitializationGraphics = () => InteractionGraphicsHeaders.For(SeasonsGameContent.AssetRoot).Get(source.Id, source.SubId);
        _room = room;
        _save = session.Save;
        Npc.SetBlocksLink(false);
    }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        WriteByte(State, WaitingForTile);
        WriteByte(Enabled, AlwaysUpdate);
        return true;
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (ReadByte(State) == Animating)
        {
            Npc.AdvanceAnimationUpdates(1);
            return true;
        }
        if (_room.Group == Overworld && _room.GetMetatile(Npc.Position) != PortalTile) return true;

        MarkDiscovered();
        WriteByte(State, Animating);
        WriteByte(Visible, VisibleLowPriority);
        Npc.ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex;
        Npc.SetScriptVisible(true);
        return true;
    }

    private void MarkDiscovered()
    {
        if (_room.Group is Overworld or Subrosia)
            _save.SetRoomFlag(_room.Group, _room.Id, OracleSaveData.RoomFlagPortalSpotDiscovered);
        else if (_room.Group == Indoors)
        {
            // portalSpawner.s:func_6e06 marks the overworld entrance for indoor portals.
            const int northernInterior = 0xa8, northernEntrance = 0x04, southernEntrance = 0xf7;
            int entrance = _room.Id == northernInterior ? northernEntrance : southernEntrance;
            _save.SetRoomFlag(Overworld, entrance, OracleSaveData.RoomFlagPortalSpotDiscovered);
        }
    }
}

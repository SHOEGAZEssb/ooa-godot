namespace Oracles;

// INTERAC $6b:$23 keeps the high bits as a history of the presses;
// $24 translates the exact four-orb pattern into the common trigger byte.
internal sealed class SeasonsDungeonOrderedTrigger(SeasonsGameplaySession session,
    NativeObjectInstruction source, OracleRoomData room)
    : INativeInteractionRoomEntity, IFixedRoomEntity, IRoomEntityLifetime,
      IScreenTransitionPreloadRoomEntity, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    private NativeInteractionState _slot = null!;
    private const int Counter1=0x46, State=0x44;
    public Node2D? PresentationNode => null;
    public bool Finished { get; private set; }
    public bool NativeInitializationPending => !Finished && _slot[State]==0;
    public bool UpdatesDuringDialogue => NativeInitializationPending;
    public bool UpdatesDuringRoomEntityFreeze => NativeInitializationPending;
    public void SetTransitionDrawOffset(Vector2 offset) { }
    public void BindNativeInteractionSlot(int slot)
    {
        _slot=new(session.Memory,slot);
        _slot.Clear();
        _slot.InitializeHeader(source.Id,source.SubId);
        _slot.Position=new(source.X,source.Y);
    }
    public void ReleaseNativeInteractionSlot()
    {
        if(Finished)return;
        _slot.Clear();Finished=true;
    }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if(NativeInitializationPending)UpdateFrame(default,spawns);
        return ScreenTransitionPresentation.Hidden;
    }
    public void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)
    {
        if(Finished)return;
        if(source.SubId==0x24)
        {
            // interactionCode6bSubid24 is a stateless per-visit translator.
            session.Entities.WriteActiveTriggers((byte)((session.Memory.ReadField("wToggleBlocksState")&15)==14?1:0));
            return;
        }
        if(source.SubId!=0x23)throw new NotSupportedException($"Invalid dungeon trigger subtype {source.SubId:x2}.");
        if(_slot[State]==0)
        {
            if(session.Save.HasRoomFlag(room.Group,room.Id,OracleSaveData.RoomFlag80))
            {ReleaseNativeInteractionSlot();return;}
            int trigger=session.Entities.ActiveTriggers;
            if(trigger==4)session.Entities.WriteActiveTriggers((byte)(trigger|0x80));
            if(trigger==0x85)session.Entities.WriteActiveTriggers((byte)(trigger|0x40));
            if((trigger&7)!=7)return;
            _slot[State]=1;_slot[Counter1]=30;
            return;
        }
        if(--_slot[Counter1]!=0)return;
        int sound=0x5a;
        if((session.Entities.ActiveTriggers&0x40)!=0)
        {
            session.Entities.TryWriteQueuedRoomTile(session.Rooms,0x5c,0x05);
            session.Entities.TryCreatePuzzlePuff(_slot.Position);
            session.Save.SetRoomFlag(room.Group,room.Id,OracleSaveData.RoomFlag80);
            sound=SoundId.SndSolvePuzzle;
        }
        session.Sound.PlaySound(sound);
        ReleaseNativeInteractionSlot();
    }
}

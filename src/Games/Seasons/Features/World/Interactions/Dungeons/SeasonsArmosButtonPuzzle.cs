namespace Oracles;

// INTERAC $66. The parent records each accepted trigger in the upper
// nibble; each moving Armos is an actual subtype-one interaction slot.
internal sealed partial class SeasonsArmosButtonPuzzle(SeasonsGameplaySession session,
    NativeObjectInstruction source, OracleRoomData room, int initialAngle=0)
    : TransitionOffsetNode2D, INativeInteractionRoomEntity, IFixedRoomEntity,
      IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity,
      IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
      INativeObjectGraphicsInitialization
{
    private NativeInteractionState _slot=null!;
    private Texture2D? _texture;
    private const int State=0x44, Counter1=0x46, Counter2=0x47, Angle=0x49;
    private const byte StatueTile=0x27, ButtonFloor=0xa3, Floor=0xa0;
    private static readonly byte[] UnderlyingButtons=[0x35,0x37,0x39,0x55,0x59,0x75,0x77,0x79];
    private static readonly byte[] TriggerStarts=[0x32,0x52,0x95,0x97];
    public Node2D? PresentationNode=>this;
    public bool Finished{get;private set;}
    public bool NativeInitializationPending=>!Finished&&_slot[State]==0;
    public bool UpdatesDuringDialogue=>NativeInitializationPending;
    public bool UpdatesDuringRoomEntityFreeze=>NativeInitializationPending;
    public bool GraphicsOnlyOnRoomArrival=>false;
    public byte? PendingGraphicsHeader=>source.SubId==1&&NativeInitializationPending?
        InteractionGraphicsHeaders.For(room.AssetRoot).Get(0x66,1):null;
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset)=>SetTransitionDrawOffset(offset);
    public void BindNativeInteractionSlot(int slot)
    {
        _slot=new(session.Memory,slot);_slot.Clear();
        _slot.InitializeHeader(source.Id,source.SubId);
        _slot.Position=new(source.X,source.Y);_slot[Angle]=initialAngle;
        Position=_slot.Position;Visible=false;
    }
    public void ReleaseNativeInteractionSlot()
    {
        if(Finished)return;
        _slot.Clear();Finished=true;Visible=false;
    }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if(NativeInitializationPending)UpdateFrame(default,spawns);
        return Visible?ScreenTransitionPresentation.Visible:ScreenTransitionPresentation.Hidden;
    }
    public void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)
    {
        if(Finished)return;
        if(source.SubId==0)UpdateController();
        else if(source.SubId==1)UpdateMovingStatue(frame.Player);
        else throw new NotSupportedException($"INTERAC66 subtype {source.SubId:x2}.");
    }

    private void UpdateController()
    {
        switch(_slot[State])
        {
            case 0:
                _slot[State]=1;
                foreach(byte packed in UnderlyingButtons)room.SetUnderlyingStorageMetatile(packed,ButtonFloor);
                foreach(byte packed in new byte[]{0x17,0x3b,0x5b})room.SetUnderlyingStorageMetatile(packed,Floor);
                room.SetUnderlyingStorageMetatile(0x57,0xa2);
                return;
            case 1:
                for(int bit=0;bit<4;bit++)
                {
                    int triggers=session.Entities.ActiveTriggers;
                    if((triggers&(1<<(bit+4)))!=0||(triggers&(1<<bit))==0)continue;
                    session.Entities.WriteActiveTriggers((byte)(triggers|(1<<(bit+4))));
                    ScanStatues(TriggerStarts[bit],bit<2);
                }
                if(session.Entities.ActiveTriggers!=255)return;
                if(session.Save.HasRoomFlag(room.Group,room.Id,OracleSaveData.RoomFlagItem))
                {ReleaseNativeInteractionSlot();return;}
                _slot[Counter1]=60;_slot[State]=2;return;
            case 2:
                if(--_slot[Counter1]!=0)return;
                if(!room.Layout.Contains(ButtonFloor))session.Sound.PlaySound(0x5a);
                else
                {
                    var record=new DungeonObjectRecord(room.Group,room.Id,source.Address,DungeonObjectKind.SharedDungeonScript,
                        source.Id,source.SubId,(int)_slot.Position.Y,(int)_slot.Position.X,DungeonObjectCondition.Always,source.Source);
                    session.Entities.TryCreateGroundTreasure(CommonRoomEntityFactory.FallingSmallKey(record));
                }
                ReleaseNativeInteractionSlot();return;
            default:throw new InvalidOperationException("Unexpected Armos button controller state.");
        }
    }

    private void ScanStatues(byte start,bool acrossRow)
    {
        int position=start;
        do
        {
            if(room.GetPackedStorageMetatile((byte)position)==StatueTile && session.Entities.InteractionSlotAvailable)
            {
                var point=OracleRoomData.MetatileCenter(position);
                var child=source.FreshInteraction(0x66,1,(int)point.Y,(int)point.X);
                session.Entities.AddEntity(new SeasonsArmosButtonPuzzle(session,child,room,
                    acrossRow?ObjectAngle.Left:ObjectAngle.Down));
            }
            position=(position+(acrossRow?1:-16))&255;
        }while(acrossRow?(position&15)!=0:(position&0xf0)!=0);
    }

    private void UpdateMovingStatue(Player? link)
    {
        if(_slot[State]==0)
        {
            _slot[State]=1;
            _texture=room.BuildMimickedMetatileTexture(StatueTile);
            _slot[0x66]=_slot[0x67]=6;
            _slot[0x50]=0x28;
            _slot[Counter1]=16;_slot[Counter2]=2;
            _slot.Position-=Vector2.Down*2;
            Position=_slot.Position;
            int packed=room.GetPackedPosition(Position);
            session.Entities.TryWriteQueuedRoomTile(session.Rooms,(byte)packed,room.GetUnderlyingMetatile(Position));
            session.Sound.PlaySound(SoundId.SndMoveBlock);
            Visible=true;ZIndex=ObjectDrawPriority.FromVisible(0x82);
            return;
        }
        Position=NativeObjectMovement.ApplySpeed(session.Memory,OracleObjectPosition.FromPixels(_slot.Position),
            0x28,_slot[Angle]).PrecisePosition;
        _slot.Position=Position;
        if(link!=null)LinkObjectBlocking.PreventPassing(link,Position.Floor(),6,6);
        if(--_slot[Counter1]!=0)return;
        _slot[Counter1]=16;
        int next=room.GetPackedPosition(Position)+( _slot[Angle]==ObjectAngle.Left?-1:16);
        if(--_slot[Counter2]!=0&&room.ReadNativeCollisionByte(unchecked((byte)next),session.Memory)==0)return;
        session.Entities.TryWriteQueuedRoomTile(session.Rooms,(byte)room.GetPackedPosition(Position),StatueTile);
        ReleaseNativeInteractionSlot();
    }

    public override void _Draw()
    {
        if(_texture!=null&&Visible)DrawTexture(_texture,new Vector2(-8,-8)+TransitionDrawOffset);
    }
}

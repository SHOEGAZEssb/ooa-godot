
namespace Oracles;

// PART_JABU_JABUS_BUBBLES $16: native animation is selected once.
internal sealed partial class JabuBubbleRoomEntity : DungeonInteractionVisualEntity,
    IRoomEntity, IFixedRoomEntity, IRoomEntityLifetime, IUpdatesDuringDialogueRoomEntity,
    IUpdatesDuringRoomEntityFreeze, IAlwaysUpdateDuringScreenTransitionRoomEntity
{
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    private readonly OracleRandom _random;
    private readonly OracleRuntimeState _runtime;
    private Vector2 _position;
    private int _state, _counter, _counter2, _speed, _drift;
    internal byte NativeVisibleFlags { get; private set; }
    public Node2D Node => this;
    public bool Finished {get;private set;}
    public bool UpdatesDuringDialogue => true;
    public bool UpdatesDuringRoomEntityFreeze => true;
    // jabuJabusBubbles.s sets enabled bit7; setPartsEnabledTo2 preserves it.
    public void UpdateDuringScreenTransition(RoomEntityFrame frame) => UpdateFrame(frame, []);
    internal JabuBubbleRoomEntity(Vector2 position,int subid,JabuExteriorDatabase data,OracleRandom random,OracleRuntimeState runtime)
    {
        AssetRoot = AgesGameContent.AssetRoot;
        _random=random; _position=position; _runtime=runtime;
        InitializeVisual(data.Bubble,position,subid,positionedOam:true);
        ZIndex=ObjectDrawPriority.BehindLinkZIndex; Visible=false;
    }
    public void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)
    {
        if(Finished)return;
        if(_state==0)
        {
            _drift=Position.X<0x50?-0x80:0x80;
            int value=_random.Next().Value;
            _counter=value&7; _counter2=(value&0xe0)>>3;
            _speed=new[]{0x1e,0x28,0x32,0x3c}[(value&0x18)>>3];
            _state=1; NativeVisibleFlags=0x82; Visible=true; return;
        }
        if(_state==1)
        {
            if(_counter!=0)--_counter;
            if(_counter==0){_counter=_counter2;_state=2;}
            ToggleVisibility(); return;
        }
        if(_state==2)
        {
            if(_counter!=0)--_counter;
            if(_counter==0)_state=3;
            _position.X=(_position.X+_drift/256f+256)%256;
        }
        Position=NativeObjectMovement.ApplySpeed(_runtime,ref _position,_speed,ObjectAngle.Up);
        if(((int)Position.Y&255)>=0xf0){Finished=true;Visible=false;return;}
        ToggleVisibility();
        _counter2=(_counter2-1)&255;
        // partCode16 tests A from visible XOR $80, rather than counter2.
        // Draw rejection can clear the low bits and enable the slowdown.
        if ((NativeVisibleFlags & 0x0f) == 0 && _speed - 5 >= 0x13) _speed -= 5;
        QueueRedraw();
    }
    private void ToggleVisibility()
    {
        NativeVisibleFlags ^= 0x80;
        Visible = (NativeVisibleFlags & 0x80) != 0;
    }

    internal override void ClearNativeScrollVisibility()
    {
        NativeVisibleFlags = 0;
        base.ClearNativeScrollVisibility();
    }

    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset)=>SetTransitionDrawOffset(offset);
}

namespace Oracles;

// PART $43: central flame, stationary flame, triple shot and its two
// independent child variants, plus the six arcing burst fragments.
internal sealed partial class GleeokFlameRoomEntity:DungeonInteractionVisualEntity,IRoomEntity,IFixedRoomEntity,
    IRoomEntityLifetime,IPostObjectLinkContactRoomEntity,INativePartHealthRoomEntity,IObjectCollisionHeightRoomEntity,
    IUpdatesDuringDialogueRoomEntity,IUpdatesDuringRoomEntityFreeze
{
    private readonly GleeokFlameSpawn _birth;
    private readonly RoomEntityManager _world;
    private readonly OracleRoomData _room;
    private int _state,_counter,_angle,_speed,_z,_speedZ,_radiusX=5,_radiusY=5;
    private bool _collision=true,_pendingDelete;
    public Node2D Node=>this;
    public NativeObjectPool NativePool=>NativeObjectPool.Part;
    public bool Finished{get;private set;}
    public int CollisionZ=>_z>>8;
    public bool UpdatesDuringDialogue=>_state==0;
    public bool UpdatesDuringRoomEntityFreeze=>_state==0;
    internal GleeokFlameRoomEntity(GleeokFlameSpawn birth,RoomEntityManager world,OracleRoomData room)
    {
        _birth=birth;_world=world;_room=room;_angle=birth.Angle;
        InitializeVisual(DungeonInteractionVisual.LoadStandalone(world.AssetRoot,"gleeok_flame"),
            birth.Position,birth.Animation);
        Visible=false;
    }
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset)=>SetTransitionDrawOffset(offset);
    public void ClearHealthAndCollision()=>_pendingDelete=true;
    public void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)
    {
        if(_pendingDelete){Finished=true;return;}
        if(_state==0)
        {
            if(_birth.SubId==2&&!_world.PartSlots.CanAllocate(2))return;
            _state=1;
            switch(_birth.SubId)
            {
                case 0:
                    _radiusX=_radiusY=5;_counter=12;Position+=Vector2.Down*6;_angle=16;_speed=0x50;
                    Launch(0x81,true);break;
                case 1:
                    _counter=4;_collision=false;break;
                case 2:
                    Position+=Vector2.Down*6;_angle=16;_speed=0x3c;Launch(0x81,true);
                    _world.TryCreatePart(new GleeokFlameSpawn(Position,4,0x13,2));
                    _world.TryCreatePart(new GleeokFlameSpawn(Position,4,0x0d,3));
                    break;
                case 3:
                    _speed=0x3c;_speedZ=-0xe0;_radiusX=2;_radiusY=5;Launch(0x82,false);SetAnimation(1);break;
                case 4:
                    _speed=0x3c;Launch(0x82,false);SetAnimation(_birth.Animation);break;
            }
            return;
        }
        switch(_birth.SubId)
        {
            case 0:
                AdvanceAnimation();
                if(--_counter!=0){Move();return;}
                for(int index=5;index>=0;index--)
                    _world.TryCreatePart(new GleeokFlameSpawn(Position,3,GleeokData.Shared.BurstAngle(index)));
                _world.TryCreatePuzzlePuff(Position);Finished=true;return;
            case 1:
                if(--_counter==0)
                {
                    if(_state==2){Finished=true;return;}
                    _state=2;_counter=180;_collision=true;Launch(0x81,true);
                }
                else if(_state==2)AdvanceAnimation();
                return;
            case 2:
            case 4:
                if(NativePartBoundary.IsScreenBoundaryAtPoint(_room,Position)){Finished=true;return;}
                Move();AdvanceAnimation();return;
            case 3:
                Move();
                if(OracleObjectMath.UpdateSpeedZ(ref _z,ref _speedZ,0x12)){Finished=true;return;}
                AdvanceAnimation();return;
        }
    }
    private void Launch(int priority,bool sound)
    {
        Visible=true;ZIndex=ObjectDrawPriority.FromVisible(priority);
        if(sound)_world.OnSoundRequested(0x72);
    }
    private void Move()=>Position=NativeObjectMovement.ApplySpeed(_world.RuntimeState,
        OracleObjectPosition.FromPixels(Position),_speed,_angle).PrecisePosition;
    public void HandleLinkContact(Player player)
    {
        if(!Visible||Finished||_pendingDelete||!_collision||!player.EnemyContactHeightOverlaps(CollisionZ))return;
        var radius=new Vector2(_radiusX,_radiusY);
        var bounds=new Rect2(Position.Floor()-radius,radius*2);
        // part $43 accepts only its original collision row. It does not
        // disappear on ordinary Link contact.
        if(player.NativeObjectVulnerable&&player.OverlapsEnemyCollision(bounds,CollisionZ))
            player.ApplyNativeLinkContactEffect(Position,2,CollisionEffect.DamageLink,nativeContactMask:1);
    }
    public override void _Draw()
    {
        if(Visible&&!Finished)
            DrawTexture(CurrentTexture,CurrentDrawOffset+Vector2.Down*CollisionZ+TransitionDrawOffset);
    }
}
internal sealed record GleeokFlameSpawn(Vector2 Position,int SubId,int Angle=0,int Animation=0):PartSlotSpawn;

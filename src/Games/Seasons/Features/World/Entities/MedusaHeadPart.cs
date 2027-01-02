namespace Oracles;

// Native parts $44-$46. Emitters retain a physical slot; each projectile is
// allocated individually through the shared room pool and walks its own clock.
internal sealed partial class MedusaHeadPart : DungeonInteractionVisualEntity, IRoomEntity, IFixedRoomEntity,
    IRoomEntityLifetime, IObjectCollisionHeightRoomEntity, IPostObjectLinkContactRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    private readonly MedusaHeadPartSpawn _birth;
    private readonly RoomEntityManager _world;
    private readonly OracleRoomData _room;
    private int _state,_counter,_angle,_z,_hit;
    private OracleObjectVelocity _velocity;
    private bool _collision;
    public Node2D Node => this;
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    public bool Finished { get; private set; }
    public int CollisionZ => _z;
    public bool UpdatesDuringDialogue => _state==0;
    public bool UpdatesDuringRoomEntityFreeze => _state==0;
    private MedusaHeadCharacter Parent=>_birth.Parent;
    private int Id=>_birth.Id;
    private int Sub=>_birth.SubId;
    private bool Emitter=>Id is 0x45 or 0x46 && Sub==0;
    internal MedusaHeadPart(MedusaHeadPartSpawn birth,RoomEntityManager world,OracleRoomData room)
    {
        _birth=birth;_world=world;_room=room;_angle=birth.Angle;
        _z=birth.Parent.ZHigh;
        InitializeVisual(DungeonInteractionVisual.LoadStandalone(world.AssetRoot,Id switch
        {0x44=>"medusa_beam",0x45=>"medusa_stone",0x46=>"medusa_projectile",_=>throw new NotSupportedException()}),
            Parent.Position.Floor(),deferAnimationInitialization:true);
        Visible=false;
    }
    private void Show(int flags){Visible=true;ZIndex=ObjectDrawPriority.FromVisible(flags);}
    private void CopyOrigin(int offset){Position=Parent.Position.Floor()+Vector2.Down*offset;_z=0;}
    private void ScaleVelocity(int speed,int angle,int scale)=>_velocity=NativeObjectMovement.ScaledVelocity(_world.RuntimeState,speed,angle,scale);
    private void MoveComponent()=>Position=OracleObjectPosition.FromPixels(Position).Add(_velocity.YFixed,_velocity.XFixed).PrecisePosition;
    private void Move(int speed)=>Position=NativeObjectMovement.ApplySpeed(_world.RuntimeState,OracleObjectPosition.FromPixels(Position),speed,_angle).PrecisePosition;
    private bool SimpleCollision()
    {
        var p=Position.Floor();int quarter=((int)p.Y&8)==0?2:0;quarter+=((int)p.X&8)==0?1:0;
        return (_room.GetTerrainInfo(p).Collision&(1<<quarter))!=0;
    }
    private void Spawn(int angle=0)=>_world.TryCreatePart(new MedusaHeadPartSpawn(Parent,Id,1,angle));
    public void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)
    {
        if(Finished)return;
        Vector2 link=frame.LinkTarget??frame.Player?.EnemyContactPosition??Position;
        switch(Id)
        {
            case 0x44:UpdateBeam(frame.Player,link);break;
            case 0x45:UpdateRush();break;
            case 0x46:UpdateSpread(link);break;
        }
    }
    private void UpdateBeam(Player? player,Vector2 link)
    {
        if(_hit!=0)
        {
            int hit=_hit;_hit=0;
            if(hit==0x83)
            {
                _state=2;_angle^=16;ScaleVelocity(0x46,_angle,2);
                player?.ApplyMedusaBeamShieldRecoil(OracleObjectMovement.Shared.RelativeAngle(Position.Floor(),link));
                _world.OnSoundRequested(0x52);
            }
            else
            {
                if(!Parent.IsDead)Parent.ExtraShot();
                _world.RuntimeState.SetField("wLinkForceState",0x13);Finished=true;return;
            }
        }
        if(!NativePartBoundary.IsInside(_room,Position,_angle,CommonEnemyBehavior.Shared.ProjectileBoundaryOffsets)){Finished=true;return;}
        if(_state==0){_state=1;_angle=((Sub+1)*2)&31;ScaleVelocity(0x46,_angle,2);Show(0x82);SetAnimation(0);_collision=true;return;}
        if(_state==2&&RoomEntityManager.ObjectCollisionXYOverlaps(Parent.CollisionBounds,Bounds))
        {Parent.ReflectedBeamHit(link);Finished=true;return;}
        MoveComponent();AdvanceAnimation();
    }
    private void UpdateRush()
    {
        if(_hit!=0&&_hit!=0x80){Finished=true;return;}_hit=0;
        if(Sub==0)
        {
            _state=1;
            if(Parent.IsDead||!Parent.ChargeEmitterActive){Finished=true;return;}
            if(!Parent.Stunned)Spawn();return;
        }
        if(_state==0){_state=1;CopyOrigin(15);ScaleVelocity(0x50,0x10,8);Show(0x82);SetAnimation(0);_collision=true;return;}
        if(SimpleCollision()){Finished=true;return;}MoveComponent();
    }
    private void UpdateSpread(Vector2 link)
    {
        if(_hit!=0){Finished=true;return;}
        if(Sub==0)
        {
            if(Parent.IsDead||Parent.State!=10){Finished=true;return;}
            if(Parent.Stunned)return;
            if(_state==0){_state=1;_counter=30;}
            if(_state==1){if(--_counter!=0)return;_state=2;}
            if(_state==2)
            {
                if(!_world.PartSlots.CanAllocate(3))return;
                int angle=OracleObjectMovement.Shared.RelativeAngle(Parent.Position.Floor()+Vector2.Down*10,link);
                for(int offset=-4;offset<=4;offset+=4)Spawn((angle+offset)&31);
                _world.OnSoundRequested(0xba);_state=3;_counter=30;return;
            }
            if(_counter>0&&--_counter!=0)return;
            _state=4;
            if(!_world.PartSlots.CanAllocate(2))return;
            int second=OracleObjectMovement.Shared.RelativeAngle(Parent.Position.Floor()+Vector2.Down*10,link);
            Spawn((second-2)&31);Spawn((second+2)&31);_world.OnSoundRequested(0xba);Finished=true;return;
        }
        if(_state==0){_state=1;_counter=8;CopyOrigin(10);Show(0x82);SetAnimation(0);_collision=true;}
        if(_state==1&&--_counter==0)_state=2;
        if(_state==2&&SimpleCollision()){Finished=true;return;}
        Move(0x64);AdvanceAnimation();
    }
    private Rect2 Bounds
    {
        get {var r=ObjectCollisionDatabase.For(_room.AssetRoot).PartRadii(Id);return new(Position.Floor()-new Vector2(r.RadiusX,r.RadiusY),new Vector2(2*r.RadiusX,2*r.RadiusY));}
    }
    public void HandleLinkContact(Player player)
    {
        if(!_collision||Finished||_hit!=0||Emitter||Id==0x44&&_state==2||!player.EnemyContactHeightOverlaps(_z))return;
        var collisions=ObjectCollisionDatabase.For(_room.AssetRoot);
        if(player.IsUsingShield&&collisions.PartEnabled(Id,player.Inventory.ShieldLevel)&&player.CanAcceptShieldCollision&&
            RoomEntityManager.ObjectCollisionXYOverlaps(Bounds,player.ShieldCollisionBounds))
        {
            _hit=0x80+player.Inventory.ShieldLevel;
            if(Id!=0x44)player.ApplyShieldCollisionRecoil(Position,0x0f,0x13);
            return;
        }
        if(!collisions.PartEnabled(Id,0)||!player.NativeObjectVulnerable||!player.OverlapsEnemyCollision(Bounds,_z))return;
        if(Id==0x44){_hit=0x80;return;}
        if(player.ApplyNativeLinkContactEffect(Position,4,CollisionEffect.DamageLink))_hit=0x80;
    }
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset)=>SetTransitionDrawOffset(offset);
    public override void _Draw(){if(Visible&&!Finished)DrawTexture(CurrentTexture,CurrentDrawOffset+Vector2.Down*_z+TransitionDrawOffset);}
}

namespace Oracles;

// ENEMY $06. The counted body, two heads and six neck segments are distinct
// original physical enemies, ordered by the multipart allocation.
internal sealed partial class GleeokCharacter : EnemyCharacter
{
    internal const int Id=0x06;
    private readonly RoomEntityManager _world;
    private readonly OracleRoomData _room;
    private readonly EnemyTerrainMovement _terrain;
    private readonly GleeokCharacter? _body;
    private readonly GleeokCharacter[] _pieces=new GleeokCharacter[10];
    private readonly GleeokData _data=GleeokData.Shared;
    private int _counter,_counter2,_substate,_attack,_angle,_speed,_z,_speedZ,_wander,_wanderCounter;
    private int _flags;
    private Vector2 _target;
    private bool _collision,_dying;
    internal int SubId { get; }
    internal int State { get; private set; }
    internal int Mode { get; private set; }=0x0d;
    internal int Counter=>_counter;
    internal int Counter2=>_counter2;
    internal int Angle=>_angle;
    internal int ZHigh=>_z>>8;
    internal int HeadFlags=>_flags;
    internal bool IsBody=>SubId==1;
    private bool IsHead=>SubId is 2 or 3;
    private GleeokCharacter Body=>_body??this;
    private GleeokCharacter Head=>Body._pieces[(SubId&1)+2];
    private GleeokCharacter OtherHead=>Body._pieces[(SubId^1)];
    private int HeadBit=>1<<((SubId&1)+1);
    internal override bool InitializationPending=>State==0;
    internal override bool NativeCollisionEnabled=>_collision&&base.NativeCollisionEnabled;
    internal override bool CollisionEnabled=>NativeCollisionEnabled&&Visible&&!_dying;
    protected override Vector2 AnimationDrawOffset=>base.AnimationDrawOffset+Vector2.Down*ZHigh;
    protected override void CompleteKnockbackDeath(){}
    internal override bool TakeBurnHit(int damage)=>false;

    private GleeokCharacter(RoomEntityManager world,OracleRoomData room,Vector2 position,int subId,GleeokCharacter? body=null)
    {
        _world=world;_room=room;_terrain=new(this,room);_body=body;SubId=subId;
        var definition=EnemyDefinitionDatabase.For(room.AssetRoot).Get(Id,subId);
        InitializeEnemy(position,EnemyCharacterConfiguration.FromImported(definition),
            positionedOam:true,deferNativeInitialization:true);
        Visible=false;
        Body._pieces[subId]=this;
    }

    internal static MultipartBossSpawner Spawner(Vector2 position,RoomEntityManager world,OracleRoomData room,
        EnemyCombatSourceDescriptor source)=>new(world,source,9,enabled=>
    {
        var body=new GleeokCharacter(world,room,position,1);
        world.TryAllocateEnemy(_=>new GleeokRoomEntity(body,source with {SubId=1},world),enabled);
        for(int sub=2;sub<=9;sub++)
        {
            var child=new GleeokCharacter(world,room,position,sub,body);
            world.TryAllocateEnemy(_=>new GleeokRoomEntity(child,
                source with {SubId=child.SubId,ObjectFlags=EnemyCombatSourceDescriptor.Uncounted},world));
        }
    },allocateOnInitialize:true,nativePosition:position);

    internal override bool TakeSwordHit(Vector2 origin,int damage)
        =>TakeSpeciesNoKnockbackHit(origin,damage,ref _collision);
    internal override bool TakeDeferredNoKnockbackHit(Vector2 origin,int damage)=>TakeSwordHit(origin,damage);

    internal void Update(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)
    {
        if(State==0)
        {
            ConsumeNativeStandardInit(_world.Random);
            State=8;_speed=0x0a;Visible=true;
            if(IsBody)
            {
                _collision=false;Position=new(120,32);SetCollisionRadii(14,12);
                RestartAnimation(3);ZIndex=ObjectDrawPriority.FromVisible(0x83);
                PublishNeckPalette(15);
            }
            else
            {
                Position=new((SubId&1)==0?118:122,36);_collision=true;
                RestartAnimation(IsHead?0:2);ZIndex=ObjectDrawPriority.FromVisible(0x82);
            }
            return;
        }
        bool hit=NativeHitPending;
        AdvanceInvincibilityCounter();ConsumeNativeHitStatus();
        if(!hit&&Health==0)
        {
            if(IsBody){_counter=AdvanceBossDeath(_world,Id,ref _dying,_counter,spawns);return;}
            if(!IsHead||State>=14){Finish();return;}
            if(IsHead)
            {
                Body._flags|=HeadBit;
                if(State==11&&_attack<3&&OtherHead.State==11)OtherHead.State=12;
                State=14;_collision=true;Mode=4;Health=0x19;
                _angle=(SubId&1)==0?20:12;
                _speed=0x50;_counter=150;RestartAnimation(0);return;
            }
        }
        if(!IsBody&&Body.IsDead){Finish();return;}
        Vector2 target=frame.LinkTarget??frame.Player?.EnemyContactPosition??new Vector2(120,88);
        if(IsBody)UpdateBody(target,frame.Player,spawns);
        else if(IsHead)UpdateHead(target,frame.Counter,spawns);
        else UpdateNeck();
    }

    private void PublishNeckPalette(byte value)
    {
        foreach(int start in new[]{0xce16,0xce26})
            for(int offset=0;offset<3;offset++)_world.RuntimeState.SetWramByte(start+offset,value);
    }

    private void UpdateBody(Vector2 target,Player? player,ICollection<RoomEntitySpawn> spawns)
    {
        switch(State)
        {
            case 8:
                if(_world.BossEntrySignal!=0)return;
                State=9;_world.SetNativeActiveMusic(0x2e);_world.OnSoundRequested(0x2e);return;
            case 9:
                if((_flags&6)!=6){AdvanceAnimation();return;}
                State=10;_counter2=60;
                for(int sub=2;sub<=3;sub++){_pieces[sub].Health=0;_pieces[sub]._collision=false;}
                PublishNeckPalette(0);_world.OnSoundRequested(0x67);_world.OnSoundRequested(0xf0);return;
            case 10:
                if(_counter2!=0&&--_counter2!=0){Visible=!Visible;return;}
                if(!TrySpawnNativePart(new BossShadowSpawn(this,()=>ZHigh,()=>!IsDead,2,12),spawns))
                {Visible=!Visible;return;}
                State=11;_counter=30;RestartAnimation(4);goto case 11;
            case 11:
                if(--_counter!=0){Visible=!Visible;return;}
                State=12;_counter=1;_collision=true;
                _world.SetNativeActiveMusic(0x2e);_world.OnSoundRequested(0x2e);goto case 12;
            case 12:
                if(--_counter==0){State=13;_speedZ=-0x240;Visible=true;ZIndex=ObjectDrawPriority.FromVisible(0x81);}
                else if(_counter>=10)AdvanceAnimation();
                return;
            case 13:
                if(!OracleObjectMath.UpdateSpeedZ(ref _z,ref _speedZ,0x20))return;
                State=14;_counter=150;Visible=true;ZIndex=ObjectDrawPriority.FromVisible(0x82);
                _world.BeginScreenShake(120);_world.OnSoundRequested(0x81);return;
            case 14:
                if(--_counter==0)
                {State=15;_speed=0x50;_angle=Toward(target);AdvanceAnimation();}
                else if(_counter<0x87)AdvanceAnimation();
                else if((frameLinkEnabled()&0x80)==0)
                {
                    player?.RequestCollapse(0);
                }
                return;
            case 15:
                var walls=EnemyAdjacentWallResolver.Shared.Probe(Position,_angle,
                    point=>point.X<0||point.X>=_room.Width||point.Y<0||point.Y>=_room.Height||_room.IsSolidForEnemyMovement(point,holesAreWalls:false));
                if(walls.Bitset==0){Move();AdvanceAnimation();return;}
                _world.BeginScreenShake(40);State=16;_speed=0x14;_angle^=16;_speedZ=-0x180;
                AdvanceAnimation();return;
            case 16:
                _terrain.MoveAtAngle(_angle,_speed,false);
                if(OracleObjectMath.UpdateSpeedZ(ref _z,ref _speedZ,0x20)){State=12;_counter=60;}
                AdvanceAnimation();return;
        }
        int frameLinkEnabled()=>_world.RuntimeState.ReadWramByte(0xd00f);
    }

    private void UpdateHead(Vector2 target,int frame,ICollection<RoomEntitySpawn> spawns)
    {
        switch(State)
        {
            case 8:
                State=9;_angle=SubId==2?20:12;_speed=0x14;_counter=60;_collision=true;return;
            case 9:
            case 16:
                if(--_counter==0)State++;else Move();
                return;
            case 10:
                ChooseAttack(target);return;
            case 11:
                ExecuteAttack(target,spawns);return;
            case 12:
                State=13;_counter2=120;
                if(_attack is 0 or 3)_wander=_wanderCounter=0;
                RestartAnimation(0);return;
            case 13:
                if(--_counter2==0)State=10;else Wander();
                return;
            case 14:
                if((frame&1)==0&&--_counter==0){State=15;_speed=0x28;}
                Move();
                if(Position.X<12||Position.X>_room.Width-12)_angle=(-_angle)&31;
                if(Position.Y<12||Position.Y>_room.Height-12)_angle=(16-_angle)&31;
                return;
            case 15:
                if(!MoveToward(new(SubId==2?118:122,36)))return;
                State=16;Mode=0x0d;_speed=0x14;_counter=60;_wander=_wanderCounter=0;
                _angle=SubId==2?20:12;Body._flags^=HeadBit;return;
            case 17:
                if(OtherHead.State>=14||OtherHead.State==10){State=10;if(SubId==2)ChooseAttack(target);}
                else Wander();return;
        }
    }

    private void ChooseAttack(Vector2 target)
    {
        // func_6905: one head claims the shared attack bit; a severed
        // partner forces the alternative, still using the source Y/RNG case.
        int variant=3;
        if((Body._flags&(1<<((OtherHead.SubId&1)+1)))==0&&(Body._flags&1)==0&&
            (SubId==3||OtherHead.State>=16||target.X<120))
        {Body._flags|=1;variant=0;}
        else if((Body._flags&(1<<((OtherHead.SubId&1)+1)))!=0){Body._flags|=1;variant=0;}
        int b=target.Y<88?0:target.Y>=112&&target.Y<176?2:1+(_world.Random.Next().Value&1);
        _attack=variant+b;State=11;_substate=0;
    }

    private void ExecuteAttack(Vector2 target,ICollection<RoomEntitySpawn> spawns)
    {
        if(_attack is 0 or 3)
        {
            if(_substate==0)
            {
                if(MoveToward(new(SubId==2?96:144,58)))_substate++;
                return;
            }
            if(_attack==3)return;
            if(_substate==1){_substate++;_counter=30;RestartAnimation(1);return;}
            if(--_counter==8)
            {
                Position-=new Vector2(0,4);TrySpawnNativePart(new GleeokFlameSpawn(Position,0),spawns);
            }
            if(_counter==0){Position+=new Vector2(0,4);EndAttack();}
        }
        else if(_attack==1)
        {
            if(_substate==0){_substate++;_counter=40;RestartAnimation(1);return;}
            if(_substate==1)
            {
                if(--_counter==0){_substate++;_counter=65;_target=target.Floor();}
                return;
            }
            if(--_counter==0){EndAttack();return;}
            if((_counter&15)==8)Position+=Vector2.Down*2;
            if((_counter&15)==0)
            {
                Position-=Vector2.Down*2;
                Vector2 at=_target+_data.FireOffset((_counter&0x30)>>4);
                if(TrySpawnNativePart(new GleeokFlameSpawn(at,1),spawns))_world.TryCreatePuzzlePuff(Position);
            }
        }
        else if(_attack==2)
        {
            if(_substate==0){_substate++;_counter=8;_counter2=2;RestartAnimation(1);return;}
            if(_substate==1){if(--_counter==0)_substate++;return;}
            if(!TrySpawnNativePart(new GleeokFlameSpawn(Position,2),spawns))return;
            if(--_counter2==0)EndAttack();else{_counter=20;_substate--;}
        }
        else Wander();
    }

    private void EndAttack()
    {
        Body._flags&=~1;
        if(OtherHead.State==11)OtherHead.State=12;
        State=12;
        if(SubId==2){State=13;_counter2=120;if(_attack is 0 or 3)_wander=_wanderCounter=0;RestartAnimation(0);}
    }

    private void Wander()
    {
        if(_wanderCounter>0)_wanderCounter--;
        if(_wanderCounter==0)
        {
            if((_wander&31)==0)_wander=_world.Random.Next().Value&32;
            _angle=_data.WanderAngle(_wander&63);_wander=(_wander+1)&63;_wanderCounter=6;
        }
        Move();
    }

    private void UpdateNeck()
    {
        if(Head.IsDead){Finish();return;}
        if(State==8){State=9;Mode=4;_collision=true;}
        if(State==9&&Head.State==14)
        {
            State=10;_collision=false;Visible=false;_world.TryCreatePuzzlePuff(Position);return;
        }
        if(State==10)
        {
            if((Body._flags&HeadBit)!=0)return;
            State=9;_collision=true;Visible=true;
            Position=new((SubId&1)==0?118:122,36);
            return;
        }
        Vector2 anchor=new((SubId&1)==0?118:122,36);
        Vector2 d=(Head.Position.Floor()-anchor)/4;
        int scale=SubId<=5?3:SubId<=7?2:1;
        Position=anchor+d.Floor()*scale;
    }

    private bool MoveToward(Vector2 target)
    {
        if(Position.Floor()==target)return true;
        _angle=Toward(target);Move();return false;
    }
    private int Toward(Vector2 target)=>OracleObjectMovement.Shared.RelativeAngle(Position.Floor(),target.Floor());
    private void Move()=>Position=NativeObjectMovement.ApplySpeed(_world.RuntimeState,
        OracleObjectPosition.FromPixels(Position),_speed,_angle).PrecisePosition;
}

internal sealed class GleeokRoomEntity(GleeokCharacter actor,EnemyCombatSourceDescriptor source,RoomEntityManager world)
    :DungeonBossRoomEntity<GleeokCharacter>(actor,source,world,()=>actor.ZHigh,actor.IsBody)
{
    public override int DimitriCollisionMode=>Entity.Mode;
    public override int DimitriCollisionType=>GleeokCharacter.Id;
    public override void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)=>Entity.Update(frame,spawns);
}

namespace Oracles;

// ENEMY $7f: a counted entrance controller creates four orbiting images in
// descending native subid order; only image $01 survives as the actual boss.
internal sealed partial class MedusaHeadCharacter : EnemyCharacter
{
    internal const int Id = 0x7f;
    private static readonly Lazy<Dictionary<string,byte[]>> Data = new(() => GeneratedTable.Load(
        SeasonsGameContent.AssetRoot + "objects/medusa_head.tsv",new("Medusa Head operands",GeneratedTableKeySemantics.Unique,
            ["label","values"],["label"],headerRequired:true)).Rows.ToDictionary(r=>r.RequiredString(0),r=>r.SplitRequired(1,',').Select(byte.Parse).ToArray()));
    private readonly RoomEntityManager _world;
    private readonly OracleRoomData _room;
    private readonly EnemyTerrainMovement _terrain;
    private int _counter,_counter2,_speed,_angle,_height,_orbit,_hitFlag,_stun;
    private Vector2 _chargeTarget;
    private bool _collision,_dying,_extraShot,_swordHitPending;
    internal int SubId { get; }
    internal int State { get; private set; }
    internal int Substate { get; private set; }
    internal int Counter => _counter;
    internal int Counter2 => _counter2;
    internal int Angle => _angle;
    internal int Speed => _speed;
    internal int ZHigh => _height;
    internal bool IsBody => SubId == 1;
    internal bool Stunned => _stun != 0;
    internal bool ChargeEmitterActive => State == 11 && Substate is >= 4 and <= 7;
    internal override bool InitializationPending => State == 0;
    internal override bool NativeCollisionEnabled => _collision && base.NativeCollisionEnabled;
    internal override bool CollisionEnabled => NativeCollisionEnabled && Visible;
    protected override Vector2 AnimationDrawOffset => base.AnimationDrawOffset + Vector2.Down * _height;
    protected override void CompleteKnockbackDeath() { }
    internal override bool TakeBurnHit(int damage) => false;
    internal override bool TakeSwordHit(Vector2 origin,int damage)
    {
        if(!TakeSpeciesNoKnockbackHit(origin,damage,ref _collision))return false;
        _swordHitPending=true;return true;
    }
    internal override bool TakeDeferredNoKnockbackHit(Vector2 origin,int damage) => TakeSwordHit(origin,damage);

    private MedusaHeadCharacter(RoomEntityManager world,OracleRoomData room,Vector2 position,int angle,int subid)
    {
        _world=world; _room=room; _terrain=new(this,room); SubId=subid; _angle=angle;
        InitializeEnemy(position,EnemyCharacterConfiguration.FromImported(EnemyDefinitionDatabase.For(room.AssetRoot).Get(Id,subid)),
            positionedOam:true,deferNativeInitialization:true);
        Visible=false;
    }
    internal static MultipartBossSpawner Spawner(Vector2 position,RoomEntityManager world,OracleRoomData room,EnemyCombatSourceDescriptor source) =>
        new(world,source,4,enabled=>
        {
            var starts=Data.Value["enemyCode7f@table_7c04"];
            for(int sub=4;sub>=1;sub--)
            {
                int p=(sub-1)*3;
                var child=new MedusaHeadCharacter(world,room,new(starts[p+1],starts[p]),starts[p+2],sub);
                world.TryAllocateEnemy(_=>new MedusaHeadRoomEntity(child,source with {SubId=sub,
                    ObjectFlags=sub==1?source.ObjectFlags:EnemyCombatSourceDescriptor.Uncounted},world),sub==1?enabled:(byte?)null);
            }
        },ready:()=>world.BossEntrySignal==0,nativePosition:position,additionalInitialize:()=>
        {
            var row=OracleGraphicsData.LoadPaletteColors(room.AssetRoot+"objects/medusa_head_palette.bin",transparentZero:true);
            var palette=new Color[1,4];for(int i=0;i<4;i++)palette[0,i]=row[i];world.LoadNativeObjectPaletteSlots(6,palette);
        });
    private void SetHighPosition(Vector2 position)=>Position=new Vector2(unchecked((byte)(int)position.X),unchecked((byte)(int)position.Y)) + (Position-Position.Floor());
    private void Show(bool visible){Visible=visible;ZIndex=ObjectDrawPriority.FromVisible(0x83);}
    private void Flicker()=>Show(!Visible);
    private void MoveToward(Vector2 target)
    { _angle=OracleObjectMovement.Shared.RelativeAngle(Position.Floor(),target); Position=ApplyMovementSpeed(OracleObjectPosition.FromPixels(Position),_speed,_angle).PrecisePosition; }
    private bool Within(Vector2 target,int range)=>OracleObjectMath.TryObjectDirectionWithinDistance(Position.Floor(),target,range,out _);
    private void Spawn(int id,int subid=0,int angle=0)=>_world.TryCreatePart(new MedusaHeadPartSpawn(this,id,subid,angle));
    internal void ExtraShot()=>_extraShot=true;
    internal void ReflectedBeamHit(Vector2 target)
    {
        // partCode44 publishes stun/recoil without subtracting health.
        _stun=0x78; KnockbackCounter=0x18; KnockbackAngle=OracleObjectMovement.Shared.RelativeAngle(Position.Floor(),target)^16; _world.OnSoundRequested(0x4e);
    }
    private void EnterAttack(int state){State=state;Substate=0;}
    internal void Update(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)
    {
        if(State==0){ConsumeNativeStandardInit(_world.Random);State=8;_speed=0x3c;return;}
        bool hit=NativeHitPending;AdvanceInvincibilityCounter();ConsumeNativeHitStatus();
        if(!hit&&Health==0)
        {
            if(IsBody)_counter=AdvanceBossDeath(_world,Id,ref _dying,_counter,spawns,_height);
            else Finish();return;
        }
        // enemyCode7f's sword JUST_HIT path publishes the orbit-exit
        // signal, clears stun and returns before ordinary state dispatch.
        if(hit&&_swordHitPending){_swordHitPending=false;_hitFlag=1;_stun=0;return;}
        if(_stun!=0){_stun--;if(HasActiveKnockback)UpdateKnockback();AdvanceAnimation();return;}
        var link=frame.LinkTarget??frame.Player?.EnemyContactPosition??new Vector2(120,88);
        switch(State)
        {
            case 8:
                if(Substate==0){Substate=1;_counter=0x70;_height=-2;if(IsBody)_world.OnSoundRequested(0x8d);}
                Flicker();if((frame.Counter&1)!=0)return;
                if(--_counter!=0)
                {
                    SetHighPosition(new Vector2(120,88)+(Vector2)MovementCircleArcOffset(_counter,_angle));
                    _angle=(_angle+1)&31;return;
                }
                if(!IsBody){Finish();return;}
                _counter=30;State=9;Show(true);_world.OnSoundRequested(0x73);_world.SetNativeActiveMusic(0x2e);_world.OnSoundRequested(0x2e);return;
            case 9:
                if(--_counter!=0)return;_counter=1;
                if(!_world.TryCreatePart(new BossShadowSpawn(this,()=>_height,()=>!IsDead,2,11)))return;
                State=10;Substate=0;_collision=true;return;
            case 10: UpdateCircle(link,frame.Counter);return;
            case 11: UpdateRush(frame.Counter);return;
            case 12: UpdateBeam();return;
        }
    }
    private void UpdateCircle(Vector2 link,int frame)
    {
        switch(Substate)
        {
            case 0:
                Substate=1;_counter=180;_counter2=90;_speed=0x46;_orbit=8;_hitFlag=0;
                if(_extraShot){_extraShot=false;Spawn(0x46);RestartAnimation(1);return;}break;
            case 1:
                if(Within(link,0x40))Substate=2;else MoveToward(link);break;
            case 2:
                if((frame&7)==0&&--_counter2==0){Substate=3;break;}
                if(_hitFlag!=0&&AnimationParameter!=1){_hitFlag=0;Substate=3;break;}
                if(--_counter==0)
                {
                    _counter=60;
                    if(_counter2>=15&&_world.Random.Next().Value<0x60){_counter=90;Spawn(0x46);RestartAnimation(1);}
                }
                int direction=OracleObjectMovement.Shared.RelativeAngle(Position.Floor(),link);
                _angle=(direction+_orbit)&31;
                int distance=(int)(Math.Abs(Position.Floor().X-link.X)+Math.Abs(Position.Floor().Y-link.Y))&0xf0;
                if(distance is not (0x40 or 0x50))Position=EnemyTerrainMovement.ApplyGivenVelocity(this,_room,Position,distance<0x40?direction^16:direction,0x1e);
                if(!_terrain.MoveUsingAdjacentWalls(_angle,_speed,allowHoles:false,topDown:true))
                {_orbit=-_orbit;_world.OnSoundRequested(0xc9);}break;
            case 3: EnterAttack(_world.Random.Next().Value<0x60?12:11);return;
        }
        AdvanceAnimation();
    }
    private void UpdateRush(int frame)
    {
        switch(Substate)
        {
            case 0: Substate=1;_counter=30;_collision=false;goto case 1;
            case 1:
                if(--_counter!=0){Flicker();return;}
                _counter=20;Substate=2;_height=0;
                bool left=Position.Floor().X<120;
                SetHighPosition(new(left?32:212,32));_chargeTarget=new(left?212:28,32);Show(false);return;
            case 2:
                if(--_counter==0){_counter=30;Substate=3;_height=-2;}return;
            case 3:
                if(--_counter!=0){Flicker();return;}
                _counter=15;Substate=4;_collision=true;Show(true);return;
            case 4:
                if(--_counter==0){_counter=5;Substate=5;Spawn(0x45);RestartAnimation(2);return;}break;
            case 5:
                if(--_counter!=0)goto Sound;
                Substate=6;_speed=Data.Value["table_7edf"][_world.Random.Next().Value&3];goto case 6;
            case 6:
                if(Math.Abs(Position.Floor().X-_chargeTarget.X)<=2&&Math.Abs(Position.Floor().Y-_chargeTarget.Y)<=2)
                {Substate=7;_counter=8;RestartAnimation(0);return;}
                MoveToward(_chargeTarget);goto Sound;
            case 7:
                if(--_counter==0){EnterAttack(12);return;}goto Sound;
        }
        AdvanceAnimation();return;
    Sound:
        if((frame&7)==0)_world.OnSoundRequested(0xa8);
        AdvanceAnimation();
    }
    private void UpdateBeam()
    {
        switch(Substate)
        {
            case 0:Substate=1;_counter=30;_collision=false;break;
            case 1:
                if(--_counter!=0){Flicker();return;}
                _counter=20;Substate=2;_height=0;Show(false);return;
            case 2:
                if(--_counter!=0)return;
                _counter=30;Substate=3;SetHighPosition(new(120,88));_height=-2;goto case 3;
            case 3:
                if(--_counter!=0){Flicker();return;}
                _counter=20;Substate=4;_collision=true;Show(true);break;
            case 4:if(--_counter==0){_counter=20;Substate=5;RestartAnimation(4);return;}break;
            case 5:if(--_counter==0){_counter=32;Substate=6;_world.OnSoundRequested(0xd2);}break;
            case 6:
                if(--_counter==0){_counter=12;Substate=7;break;}
                if((_counter&1)!=0)Spawn(0x44,(_counter-1)>>1);break;
            case 7:if(--_counter==0){_counter=15;Substate=8;RestartAnimation(3);return;}break;
            case 8:if(--_counter==0){EnterAttack(10);RestartAnimation(0);return;}Flicker();return;
        }
        AdvanceAnimation();
    }
}
internal sealed class MedusaHeadRoomEntity(MedusaHeadCharacter actor,EnemyCombatSourceDescriptor source,RoomEntityManager world)
    : DungeonBossRoomEntity<MedusaHeadCharacter>(actor,source,world,()=>actor.ZHigh,actor.IsBody)
{
    public override void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)=>Entity.Update(frame,spawns);
}
internal sealed record MedusaHeadPartSpawn(MedusaHeadCharacter Parent,int Id,int SubId,int Angle) : PartSlotSpawn;

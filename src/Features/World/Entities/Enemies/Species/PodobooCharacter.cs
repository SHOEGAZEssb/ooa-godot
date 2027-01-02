namespace Oracles;

// ENEMY_PODOBOO $29 uses vertical world Y (not object Z) for the lava leap.
// Subtype 01 is the same enemy's uncounted animated lava particle.
internal sealed partial class PodobooCharacter : EnemyCharacter
{
    private static readonly Lazy<int[]> Operands = new(() => GeneratedTable.Load(SeasonsGameContent.AssetRoot+"objects/podoboo_behavior.tsv",
        new("Podoboo native operands",GeneratedTableKeySemantics.Ordered,["value","source"],headerRequired:true))
        .Rows.Select(r=>r.Decimal(0)).ToArray());
    private readonly RoomEntityManager _world;
    private readonly EnemyCombatSourceDescriptor _source;
    private readonly PodobooCharacter? _parent;
    private bool _collision;
    internal ImportedEnemyDefinition Record { get; }
    internal int State { get; private set; }
    internal int Counter { get; private set; }
    internal int SpeedY { get; private set; }
    internal int BaseY { get; private set; }
    internal int NativeAnimation { get; private set; }
    internal override bool InitializationPending => State == 0;
    internal override bool NativeCollisionEnabled => _collision && base.NativeCollisionEnabled;
    internal override bool CollisionEnabled => NativeCollisionEnabled && Visible;
    internal override bool TakeSwordHit(Vector2 origin,int damage)=>false;
    internal override bool TakeBurnHit(int damage)=>false;

    internal PodobooCharacter(RoomEntityManager world,Vector2 position,EnemyCombatSourceDescriptor source,PodobooCharacter? parent=null)
    {
        _world=world;_source=source;_parent=parent;
        Record=EnemyDefinitionDatabase.For(source.AssetRoot).Get(source.Id,source.SubId);
        InitializeEnemy(position,EnemyCharacterConfiguration.FromImported(Record),positionedOam:true,deferNativeInitialization:true);
        Visible=false;ZIndex=ObjectDrawPriority.FromVisible(0x82);
    }
    private void SetPose(int animation){NativeAnimation=animation;RestartAnimation(animation);}
    private bool Splash()=>_world.TryCreateSplash(Position,HazardType.Lava,subId:1);
    private void BeginLeap()
    {
        if(!Splash())return;
        Visible=true;ZIndex=ObjectDrawPriority.FromVisible(0x82);SetPose(2);
        SpeedY=Operands.Value[1];State=9;_collision=true;
    }
    private void Particle()
    {
        var childSource=_source with {SubId=1,ObjectFlags=EnemyCombatSourceDescriptor.Uncounted,KillableEnemyIndex=0};
        _world.TryAllocateEnemy(_=>new PodobooRoomEntity(new PodobooCharacter(_world,Position.Floor(),childSource,this),childSource,_world),nativeEnabled:1);
    }
    internal void Update(Vector2 link)
    {
        if(IsDead)return;
        if(State==0)
        {
            ConsumeNativeStandardInit(_world.Random);State=8;
            if(_parent!=null){State=12;SetPose(_parent.NativeAnimation+1);Visible=true;ZIndex=ObjectDrawPriority.FromVisible(0x83);}
            return;
        }
        switch(State)
        {
            case 8:
                if((((int)link.X-(int)Position.X+Operands.Value[0])&255)>Operands.Value[0]*2)return;
                BaseY=(int)Position.Y;BeginLeap();return;
            case 9:
                AdvanceAnimation();
                int next=(OracleObjectPosition.FromPixels(Position).YFixed+SpeedY)&0xffff;
                if((next>>8)>BaseY)
                {
                    Position=new(Position.X,BaseY);_collision=false;State=10;goto case 10;
                }
                Position=new(Position.X,next/256f);SpeedY=unchecked((short)(SpeedY+Operands.Value[2]));
                if((SpeedY>>8)!=0)
                {
                    Counter=(Counter-1)&255;
                    if((Counter&15)==0)Particle();
                }
                else if(NativeAnimation!=0){SetPose(0);Particle();}
                return;
            case 10:
                if(!Splash())return;
                Counter=Operands.Value[3+(_world.Random.Next().Value&3)];State=11;Visible=false;return;
            case 11:
                Counter=(Counter-1)&255;if(Counter!=0)return;
                Counter=1;BeginLeap();return;
            case 12:
                AdvanceAnimation();
                if(AnimationParameter==0xff){Finish();return;}
                if(AnimationParameter==0)Visible=!Visible;else Visible=false;
                return;
        }
    }
}
internal sealed class PodobooRoomEntity(PodobooCharacter actor,EnemyCombatSourceDescriptor source,RoomEntityManager world)
    : CombatEnemyRoomEntityAdapter<PodobooCharacter>(actor,actor.SetTransitionDrawOffset,
        EnemyCombatDescriptor.WithContactDamage(source,actor,actor.Record.DamageQuarters,actor.TakeSwordHit,actor.TakeBurnHit,
            (_,_)=>{},world.OnSoundRequested,deathPuffAllowed:()=>false,completedOutcome:()=>RoomEnemyOutcome.SilentDeletion(false),dropsItem:false)), IFixedRoomEntity
{
    public void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)=>
        Entity.Update(frame.LinkTarget??frame.Player.EnemyContactPosition);
}

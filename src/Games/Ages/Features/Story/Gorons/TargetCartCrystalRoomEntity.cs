
namespace Oracles;

internal sealed class TargetCartCrystalRoomEntity(NpcCharacter actor,int subid,
    OracleRuntimeState state,GoronCaveDatabase data,Action<int> sound,OracleRandom random,RoomEntityManager owner)
    : RoomEntityAdapter<NpcCharacter>(actor,actor.SetTransitionDrawOffset, NativeObjectPool.Enemy),
      IFixedRoomEntity,IRoomEntityLifetime,IRoomEnemyCounterEntity,ISeedCollisionTarget,
      IObjectCollisionHeightRoomEntity,IScreenTransitionPreloadRoomEntity,
      IUpdatesDuringDialogueRoomEntity,IUpdatesDuringRoomEntityFreeze,INativeObjectGraphicsInitialization
{
    public bool UpdatesDuringDialogue => _state == 0;
    public bool UpdatesDuringRoomEntityFreeze => _state == 0;
    private int _state, _behaviour, _counter, _angle;
    private NativeEnemyHitLatch _hit;
    public bool GraphicsOnlyOnRoomArrival=>false;
    public byte? PendingGraphicsHeader=>_state==0&&!Finished
        ? EnemyDefinitionDatabase.For(AssetRoot).GraphicsHeader(AgesEnemyId.TargetCartCrystal) : null;
    internal int NativeState=>_state;
    internal int? NativeRenderOamFlags => EnemyDefinitionDatabase.For(AssetRoot)
        .NativeOamFlags(AgesEnemyId.TargetCartCrystal, subid) is byte flags ?
            (flags & 0xf8) | Entity.Record.Palette : null;
    internal int NativeBehaviour=>_behaviour;
    internal int NativeCounter=>_counter;
    internal int NativeAngle=>_angle;
    internal int NativeSpeed=>_behaviour==0?0:0x14;
    internal bool NativeHitPending=>_hit.Pending;
    internal Vector2 NativePosition=>_position;
    private Vector2 _position;
    public bool Finished {get;private set;}
    public bool CountsAsEnemy=>!Finished;
    public int CollisionZ=>0;
    internal int SubId=>subid;
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        // bank0.updateEnemies dispatches state zero during scrolling.
        // ENEMY $63 loads its configuration position before objectSetVisible80;
        // its state-one movement and counters remain frozen until the scroll ends.
        Initialize();
        return Finished ? ScreenTransitionPresentation.Hidden : ScreenTransitionPresentation.Visible;
    }
    private void Initialize()
    {
        if(_state!=0||Finished) return;
        random.Next(); // bank0.s: enemyStandardUpdate initializes var3d before enemyCode63.
        int configuration=state.ReadWramByte(0xcfd4);
        if(configuration>2) throw new InvalidOperationException($"ENEMY $63 configuration ${configuration:x2} is outside its source tables.");
        int[] positions=data.Bytes("crystal-configuration"+configuration);
        _position=new(positions[subid*2+1],positions[subid*2]);
        _behaviour=data.Bytes("crystal-behaviourTable")[configuration*16+subid];
        _counter=_behaviour==0?0:0x20; _angle=_behaviour==2?ObjectAngle.Left:ObjectAngle.Up; _state=1;
        Entity.SetAnimationRate(0); Entity.Position=_position;
        Entity.SetFixedDrawPriority(ObjectDrawPriority.FixedHighPriorityZIndex); // ENEMY $63: objectSetVisible80
    }
    public void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)
    {
        if(Finished) return;
        if(_state==0)
        {
            Initialize(); return;
        }
        if(_hit.Consume()) _state=2;
        if(_state==2)
        {
            state.SetWramByte(0xcfde,(byte)(state.ReadWramByte(0xcfde)+1));
            if(subid<5) state.SetWramByte(0xcfdd,(byte)(state.ReadWramByte(0xcfdd)|(1<<subid)));
            sound(0x90); // SND_GALE_SEED
            for(int i=3;i>=0;i--) if(!owner.TryCreateFallingRock(3,0,_position,0,i))break;
            Finish(); return;
        }
        if(_behaviour!=0)
        {
            if(--_counter==0) { _counter=0x40; _angle^=0x10; }
            NativeObjectMovement.ApplySpeed(state,ref _position,0x14,_angle);
        }
        if(subid<5&&state.ReadWramByte(0xcfdf)!=0) { Finish(); return; }
        Entity.Position=_position; Entity.AdvanceAnimationUpdates(1);
    }
    public SeedHitResult ApplySeedHit(Rect2 hitbox,Vector2 source,int seed,ICollection<RoomEntitySpawn> spawns)=>
        SeedSatchelDatabase.For(AssetRoot).TryGet(seed,out var record)
            ? ApplySeedCollision(hitbox,source,record,record.Collision&ObjectCollisionFlags.TypeMask,spawns).Effect
            : SeedHitResult.None;
    public SeedCollisionResponse ApplySeedCollision(Rect2 hitbox,Vector2 source,SeedRecord seed,int collisionType,ICollection<RoomEntitySpawn> spawns)
    {
        if(Finished||_state!=1||_hit.Pending) return default;
        var collisions=ObjectCollisionDatabase.For(AssetRoot);
        int id=AgesEnemyId.TargetCartCrystal;
        if(!collisions.EnemyEnabled(id,collisionType)||
            collisions.Effect(collisions.EnemyMode(id),collisionType)!=CollisionEffect.Effect20||
            !RoomEntityManager.ObjectCollisionXYOverlaps(new Rect2(_position-new Vector2(6,6),new Vector2(12,12)),hitbox))
            return default;
        // effect20 publishes LINKDMG_24/ENEMYDMG_44; the item retains
        // its own lifecycle and enters the appropriate impact animation.
        _hit.Publish();
        return new(true,seed.SeedItem==ItemId.MysterySeed?SeedHitResult.ActivateRandomSeed:SeedHitResult.Activate,true);
    }
    internal void Finish() { Finished=true; Entity.SetActive(false); }
}

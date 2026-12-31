
namespace Oracles;

internal sealed partial class KingMoblinMinion : EnemyCharacter, ITerrainShadowSource
{
    internal override bool InitializationPending => State == 0;
    int? ITerrainShadowSource.TerrainShadowZHigh => State==0 ? null : ZFixed >> 8; // visiblec2.
    // Actual rendering state: state0 sets visiblec2, and the later
    // actor handlers retain body visibility, terrain shadow and bucket.
    internal int NativeVisibleFlags => (Visible ? 0x80 : 0) |
        (((ITerrainShadowSource)this).TerrainShadowZHigh.HasValue ? 0x40 : 0) |
        ObjectDrawPriority.ToVisibleBucket(ZIndex);

    internal KingMoblinBoss Boss { get; private set; } = null!;
    internal KingMoblinBomb? Bomb { get; set; }
    internal int State { get; private set; }
    internal int SubId { get; private set; }
    internal int ZFixed => _z;
    private int _counter, _counter2, _z, _speedZ, _direction, _speed, _angle;
    internal int Counter => _counter;
    internal int Counter2 => _counter2;
    internal int Direction => _direction;
    internal int SpeedZ => _speedZ;
    internal int EscapeSpeed => _speed;
    internal int EscapeAngle => _angle;

    internal override bool CollisionEnabled => false;
    protected override Vector2 AnimationDrawOffset => base.AnimationDrawOffset+new Vector2(0,_z>>8);
    internal void Initialize(KingMoblinBoss boss,int subid)
    {
        AssetRoot = AgesGameContent.AssetRoot;
        Boss=boss; SubId=subid; boss.Minions[subid]=this;
        InitializeEnemy(Vector2.Zero,EnemyCharacterConfiguration.FromImported(boss.Data.Actor(0x56,subid)),positionedOam:true,
            animationNativeCursors:boss.Data.MinionCursors(subid));
        Visible=false;
    }
    internal void StartFight() => State=2;
    internal void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)
    {
        if(IsDead) return;
        switch(State)
        {
            case 0:
                Boss.World.Random.Next();
                var data=Boss.Data.Bytes("minions"); int offset=SubId*4;
                _counter=data[offset]; _direction=data[offset+1]; Position=new(data[offset+3],data[offset+2]);
                _speed=ObjectSpeed.Speed200; _angle=ObjectAngle.Up;
                ZIndex=ObjectDrawPriority.BehindLinkZIndex; // kingMoblinMinion_state0: visiblec2.
                State=1; Visible=true; RestartAnimation(2); break;
            case 1: AdvanceAnimation(); break;
            case 2: State=3; _counter2=12; RestartAnimation(_direction); break;
            case 3:
                if(_counter2>0) _counter2--;
                if(_counter2!=0) {AdvanceAnimation(); break;}
                if(!Boss.World.PartSlot()) break;
                spawns.Add(new KingMoblinBombSpawn(Boss,this)); State=4; RestartAnimation(2); break;
            case 4:
                if(--_counter==0) {State=5; _speedZ=-0x180;}
                else if(Boss.World.Shaking()) State=7;
                AdvanceAnimation(); break;
            case 5:
                if(OracleObjectMath.UpdateSpeedZ(ref _z,ref _speedZ,0x20)) {State=6; _counter=16; AdvanceAnimation();}
                // objectGetAngleTowardEnemyTarget reads the independent
                // hEnemyTarget snapshot, not live Link or the Scent target.
                else if(_speedZ==0) Bomb!.Throw(OracleObjectMovement.Shared.RelativeAngle(
                    Position,frame.LinkTarget??frame.Player.EnemyContactPosition),null);
                break;
            case 6:
                if(--_counter==0) {_counter=200; State=2;}
                AdvanceAnimation(); break;
            case 7:
                State=8; _counter=24;
                Bomb!.Throw(Boss.Data.Bytes("escape-angles")[SubId],-0x100,0x37,terrainEffects:false);
                RestartAnimation(SubId*2+1); break;
            case 8:
                if(--_counter==0)
                {
                    State=9; _speedZ=-0x140;
                    if(Boss.World.InteractionSlot()) spawns.Add(new ExclamationMarkSpawn(Position+new Vector2(SubId==0?-12:12,-8)));
                    // kingMoblinMinion_state8 falls through state9 after
                    // creating the mark, integrating the first hop immediately.
                    goto case 9;
                }
                break;
            case 9:
                if(OracleObjectMath.UpdateSpeedZ(ref _z,ref _speedZ,0x20)) {State=10; _counter=12; _counter2=8; RestartAnimation(0);} break;
            case 10:
                if(_counter2>0) _counter2--;
                if(_counter2==0)
                {
                    if(--_counter==0) {Boss.EscapeSignal=true; Finish(); break;}
                    Position=NativeObjectMovement.ApplySpeed(Boss.World.RuntimeState,
                        OracleObjectPosition.FromPixels(Position),_speed,_angle).PrecisePosition;
                }
                AdvanceAnimation(); break;
        }
        QueueRedraw();
    }
}

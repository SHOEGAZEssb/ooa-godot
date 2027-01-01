
namespace Oracles;

// miscellaneous1.s:INTERAC $6b:$10, the unfinished credits statue.
internal sealed class MakuStatueConstructionRoomEntity : CreditsScriptActorRoomEntity
{
    private readonly Action<int> _scrollY;
    private readonly Action _palette;
    private int _z,_speedZ;
    private bool _ended;
    internal int Substate {get;private set;}
    internal int Counter {get;private set;}
    internal int ZFixed=>_z;
    internal int SpeedZ=>_speedZ;
    internal MakuStatueConstructionRoomEntity(RoomEventContext context,BlackTowerEndingDatabase data,Vector2 position,Action palette,Action<int> scrollY)
        : base(context, data, 0x6b, 0x10, position)
    {
        _palette = palette; _scrollY = scrollY;
        _actor.SetSourceGrayscaleInverted(MakuSproutRoomDatabase.Shared.Record.StatueSourceInverted);
        _actor.SetScriptAnimation(_actor.Record.DownAnimation);
        _runner.Start(data.Commands("credits-statue"));
        _runner.SetInitialMotionRegisters(new("Actor"),0,0);
    }
    public override void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)
    {
        if(State==0)
        {
            State=1;_palette();
            // PALH_c8 writes OBJ palette $06; retain its original shade order.
            _actor.SetScriptPaletteOverride(Context.Entities.NativeObjectPalettes![6]);
            _actor.SetFixedDrawPriority(ObjectDrawPriority.BehindLinkZIndex,withTerrainEffects:true);return;
        }
        switch(Substate)
        {
            case 0:_runner.AdvanceFrame();if(Signal==2){Substate=1;Counter=32;}break;
            case 1:
                if(--Counter==0){Substate=2;Context.Entities.RuntimeState.SetWramByte(0xcfc0,3);}
                else if((Counter&7)==0)_z=unchecked((short)(_z-256));break;
            case 2:_runner.AdvanceFrame();if(_ended)Substate=3;break;
            case 3:
                _actor.AdvanceAnimationUpdates(1);MoveActorAtSpeed("Actor",_runner.ActorSpeed(new("Actor")),_runner.ActorAngle(new("Actor")));
                if(Signal==6){Substate=4;_position=new(0x84+_position.X%1,0x40+_position.Y%1);_actor.Position=_position.Floor();}break;
            case 4:if(Signal==7)Substate=5;break;
            case 5:
                if(OracleObjectMath.UpdateSpeedZ(ref _z,ref _speedZ,1))
                {Substate=6;Counter=30;_actor.SetFixedDrawPriority(ObjectDrawPriority.BehindLinkZIndex);_actor.SetScriptAnimation(_data.Animation(0x6b,5));}break;
            case 6:
                Counter=(Counter-1)&255;
                if(Counter==0){Substate=7;_scrollY(0);}else _scrollY((Counter&1)!=0?1:255);break;
            case 7:break;
            default:throw UnsupportedCommand($"miscellaneous1.s $6b:$10 substate ${Substate:x2}");
        }
        _actor.SetScriptDrawOffset(Vector2.Down*(_z>>8));
    }
    public override bool MemoryEquals(string binding,int value)=>binding=="CreditsSignal"?Signal==value:throw UnsupportedCommand(binding);
    public override void WriteMemory(string binding,int value)
    {if(binding!="CreditsSignal")throw UnsupportedCommand(binding);Context.Entities.RuntimeState.SetWramByte(0xcfc0,(byte)value);}
    public override void SetActorAnimation(string actor,int index,string animation)=>_actor.SetScriptAnimation(animation);
    public override void ScriptEnded()=>_ended=true;
}

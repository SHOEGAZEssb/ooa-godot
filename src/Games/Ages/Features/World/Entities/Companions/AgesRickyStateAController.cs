
namespace Oracles;

// ricky.s: Ages rickyStateASubstate2-$07. The shared body retains D1 and its presenter.
internal sealed class AgesRickyStateAController(OracleRuntimeState memory,RoomSession rooms,RickyDatabase data,
    AgesRickyDepartureDatabase departure,Func<bool> textActive,Action<int,string,Vector2> showText,Action<int> playSound)
{
    private TingleDatabase? _text;
    private int Direction {get=>memory.ReadWramByte(0xd108);set=>memory.SetWramByte(0xd108,(byte)value);}
    private int Angle {get=>memory.ReadWramByte(0xd109);set=>memory.SetWramByte(0xd109,(byte)value);}
    private int Counter {get=>memory.ReadWramByte(0xd106);set=>memory.SetWramByte(0xd106,(byte)value);}
    private int Stage {get=>memory.ReadWramByte(0xd103);set=>memory.SetWramByte(0xd103,(byte)value);}
    private int Speed {get=>memory.ReadWramByte(0xd110);set=>memory.SetWramByte(0xd110,(byte)value);}
    private int Word(int at)=>unchecked((short)(memory.ReadWramByte(at)|memory.ReadWramByte(at+1)<<8));
    private void Word(int at,int value)
    {memory.SetWramByte(at,unchecked((byte)value));memory.SetWramByte(at+1,unchecked((byte)(value>>8)));}
    private bool Gravity(int gravity)
    {
        int z=Word(0xd10e),speedZ=Word(0xd114);
        bool landed=OracleObjectMath.UpdateSpeedZ(ref z,ref speedZ,gravity);
        Word(0xd10e,z);Word(0xd114,speedZ);return landed;
    }
    private void SetAnimation(RickyCompanionRoomEntity body,int mode)
    {body.NativeAnimation.SetAnimation(mode);memory.SetWramByte(0xd130,(byte)mode);}
    internal void Update(RickyCompanionRoomEntity body,RoomEntityFrame frame)
    {
        var p=departure.Parameters;var behavior=data.Behavior;
        switch(Stage)
        {
            case 2:
                if(!Gravity(data.IdleGravity))return;
                showText(0x2006,(_text??=new()).Text(0x2006),body.PrecisePosition);
                Direction=OracleObjectPosition.HighByte(body.PrecisePosition.Y)<OracleObjectPosition.HighByte(frame.Player.PrecisePosition.Y)?2:0;
                memory.SetWramByte(0xd13f,(byte)p.AirAnimation);
                SetAnimation(body,p.AirAnimation);Stage=3;body.StartCutsceneHop();return;
            case 3:
                if(textActive())return;
                Direction=2;Angle=p.DiagonalAngle;
                SetAnimation(body,p.GroundAnimationBase+Direction);Stage=4;return;
            case 4:
            case 7:
                int air=memory.ReadWramByte(0xd13f);
                if(body.NativeAnimation.AnimationIndex!=air)SetAnimation(body,air);
                if(!body.DepartureHopComplete(p.GroundAnimationBase))return;
                Angle=p.WallProbeAngle;
                if(CompanionMovement.FacingWallMask(Angle,memory.ReadWramByte(0xd133))!=0)
                {
                    Angle=p.ExitAngle;
                    if(CompanionMovement.FacingWallMask(Angle,memory.ReadWramByte(0xd133))!=0)
                    {
                        Word(0xd114,behavior.LongJumpSpeedZ);Speed=behavior.LongJumpSpeed;Counter=behavior.LongJumpDelay;
                        SetAnimation(body,behavior.LongJumpAnimation+Direction);playSound(behavior.JumpSound);Stage++;return;
                    }
                }
                if(!OracleObjectMath.IsInsideOriginalScreenBoundary(body.PrecisePosition))
                {Finish(body,frame.Player);return;}
                Angle=Stage==7?p.ExitAngle:p.DiagonalAngle;body.StartCutsceneHop();return;
            case 5:
                body.NativeAnimation.Advance();body.ApplyRawMovement(Speed);
                if(!Gravity(behavior.HopGravity))return;
                SetAnimation(body,p.PunchAnimation);Stage=6;return;
            case 6:
                body.NativeAnimation.Advance();int parameter=body.NativeAnimation.CurrentParameter;
                if(parameter==0){playSound(SoundId.SndRicky);return;}
                if((parameter&0x80)==0)return;
                body.StartCutsceneHop();Angle=p.ExitAngle;SetAnimation(body,p.GroundAnimationBase+Direction);Stage=7;return;
            default:
                throw new NotSupportedException($"ricky.s: Ages state$0a var03${Stage:x2} has no bound departure handler ($02-$07).");
        }
    }
    private void Finish(RickyCompanionRoomEntity body,Player player)
    {
        memory.SetField("wDisabledObjects",0);memory.SetField("wMenuDisabled",0);
        CompanionRuntimeState.ForgetRemembered(memory);
        rooms.SaveData.WriteField("wRickyState",(byte)(rooms.SaveData.ReadField("wRickyState")|departure.Parameters.LeftMask));
        body.FinishDeparture(player);
    }
}

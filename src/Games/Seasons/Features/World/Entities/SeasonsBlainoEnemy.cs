namespace Oracles;

// enemyCode54. The glove reads var31 to select the matching attack script.
internal sealed partial class SeasonsBlainoEnemy : SeasonsBoxingEnemy
{
    internal SeasonsBlainoGlove? Glove { get; private set; }
    internal int Facing => Read(0x30);
    private int LinkAngle => OracleObjectMovement.Shared.RelativeAngle(Position,Session.Link.Position);
    private int CenterAngle => OracleObjectMovement.Shared.RelativeAngle(Position,new(0x50,0x40));
    internal SeasonsBlainoEnemy(SeasonsGameplaySession session,SeasonsTalkNpcDatabase data)
        : base(session,data,0x54,new(0x40,0x40)) { }

    public override void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)
    {
        if(Finished) return;
        int contact=Read(0x2a); Write(0x2a,contact&0x7f);
        if(State==0) { Write(0x3d,Session.Random.Next().Value); Write(0x3e,1); }
        else if(contact is 0x8a or 0x8b)
        {
            Write(0x29,0x40); Write(6,10); Write(7,Read(7)+1);
            if(Glove!=null) Glove.Write(0x2b,Read(0x2b));
            if(State!=15)
            {
                State=15; Write(7,0); SetAnimation(Facing+5); Glove?.StunWithFighter();
            }
        }
        else if((contact&0x80)==0 && (Read(0x2d)&0x7f)!=0)
        {
            Write(0x2d,Read(0x2d)-1);
            int angle=Read(0x2c);
            Vector2 position=Precise;
            var walls=EnemyAdjacentWallResolver.Shared.Probe(Position,angle,p=>Session.Room.IsSolidForEnemyMovement(p,holesAreWalls:true));
            if(!EnemyTerrainMovement.ApplyGivenAdjacentWalls(ref position,angle,OracleObjectMovement.Shared.Velocity(0x50,angle),walls,Speed))
                Write(0x2d,0);
            SetXY(position);
            AdvanceInvincibility(); return;
        }
        else if((contact&0x80)==0 && Read(0x2e)!=0)
        {
            int stun=Read(0x2e), z=(short)ReadWord(0x0e), fall=(short)ReadWord(0x14);
            SetXY(EnemyStunMotion.Update(Precise,State,frame.Counter,ref stun,ref z,ref fall));
            Write(0x2e,stun); Word(0x0e,z); Word(0x14,fall);
            AdvanceInvincibility(); return;
        }
        AdvanceInvincibility();
        if((State!=12 || Read(0x31)==1) && (frame.Counter&7)==0)
        {
            int facing=((LinkAngle+4)&0x18)>>3;
            if(facing!=Facing) { Write(0x30,facing); SetAnimation(facing); }
        }
        if(State!=0 && Session.Memory.ReadWramByte(0xcced)!=2) { Bounce(); return; }
        switch(State)
        {
            case 0:
                Glove=Session.Entities.TryAllocateEnemy(slot=>new SeasonsBlainoGlove(Session,Data,this)) as SeasonsBlainoGlove;
                if(Glove==null) return;
                Write(0x18,0x80); Write(0x19,0xd0+Glove.Slot);
                Reset(); Write(0x30,1); SetAnimation(1); DrawFacing(0); Visible=true; return;
            case 8:
                int edge=Edge(); Write(0x32,edge);
                var delta=(Session.Link.Position-Position).Abs();
                bool attack=Math.Min(delta.X,delta.Y)<=9 && delta.X+delta.Y<0x1c && ((Facing*8-LinkAngle+4)&255)<9;
                State=edge!=0xff ? 13 : attack ? 11 : 9; AdvanceAnimation(); return;
            case 9:
                State=10; var d=(Session.Link.Position-Position).Abs(); Angle=LinkAngle;
                if(d.X+d.Y<0x20) Angle+= (Session.Random.Next().Value&1)==0 ? -8 : 8;
                return;
            case 10: if(Bounce()) Reset(); Move(); AdvanceAnimation(); return;
            case 11:
                State=12; Substate=0;
                int roll=Session.Random.Next().Value;
                int action=roll<0x30 ? 0 : roll<0x90 ? 1 : roll<0xe0 ? 2 : roll<0xff ? 3 : 4;
                Write(3,action); Write(0x31,action+1); return;
            case 12: Attack(); return;
            case 13:
                State=14; Substate=0; Speed=0x2d;
                if(((LinkAngle-CenterAngle+2)&255)<5) Angle=Data.NativeTable("blaino-retreat")[Read(0x32)];
                else { Angle=CenterAngle; Substate=1; }
                return;
            case 14:
                if(Substate==1) { if(Bounce()) Reset(); Move(); AdvanceAnimation(); return; }
                if(!Bounce()) { Move(); AdvanceAnimation(); return; }
                Substate=1; Angle=CenterAngle; return;
            case 15:
                if(!Tick(6)) return;
                Glove?.RecoverGuard(); SetAnimation(Facing); Reset(); return;
        }
    }

    private void AdvanceInvincibility()
    {
        int value=(sbyte)Read(0x2b);
        if(value!=0) Write(0x2b,value-Math.Sign(value));
    }
    private void Reset() { State=8; Mode=0x56; Speed=0x0f; Write(0x31,0); }
    private bool Bounce()
    {
        if(CollisionZ!=0) return Gravity(0x0e);
        Write(0x0f,0xff); Word(0x14,-0x80); return false;
    }
    private int Edge()
    {
        int x=(int)Position.X,y=(int)Position.Y;
        if(y<0x20 || y>=0x56) return (y<0x39 ? 0 : 6)+(x<0x50 ? 0 : 1);
        if(x>=0x30 && x<0x70) return 0xff;
        return 2+(x<0x50 ? 0 : 1)+(y<0x39 ? 0 : 2);
    }
    private void Attack()
    {
        switch(Read(3))
        {
            case 0: if(Bounce()) Reset(); else AdvanceAnimation(); return;
            case 1:
                if(Substate==0) { Substate=1; Write(6,60); }
                if(Tick(6)) Reset(); return;
            case 2:
                if(Substate==0) { Substate=1; Write(6,30); Speed=0x0a; Angle=Facing*8^16; }
                if(Substate==1) { if(!Tick(6)) { Move(); return; } Substate=2; Write(6,4); }
                if(Substate==2)
                {
                    if(!Tick(6)) return;
                    Substate=3; Write(6,30); Speed=0x50; Angle^=16;
                }
                if(Substate==3)
                {
                    if(!Tick(6)) { if(Read(6)>=0x1a) Move(); return; }
                    Substate=4; Write(6,30);
                }
                if(Tick(6)) Reset(); return;
            case 3:
                if(Substate==0) { Substate=1; Write(6,3); }
                if(Substate==1)
                {
                    if(!Bounce() || !Tick(6)) return;
                    Substate=2; Write(6,10); Speed=0x28; Angle=Facing*8;
                }
                if(Substate==2)
                {
                    if(!Tick(6)) { Move(); return; }
                    Substate=3; Write(6,40);
                }
                if(Tick(6)) Reset(); return;
            case 4:
                if(Substate==0) { Substate=1; Speed=0x28; Write(0x24,Read(0x24)&0x7f); Angle=LinkAngle; SetAnimation(4); return; }
                if(Substate==1)
                {
                    if(!Bounce()) { Move(); AdvanceAnimation(); return; }
                    Substate=2; Word(0x14,-0x340); Speed=0x0f;
                }
                if(Gravity(0x28)) { Write(0x30,2); SetAnimation(2); Reset(); return; }
                if((sbyte)Read(0x15)==0) Write(0x24,Read(0x24)|0x80);
                if((sbyte)Read(0x15)<0) Move();
                AdvanceAnimation(); return;
        }
    }
}

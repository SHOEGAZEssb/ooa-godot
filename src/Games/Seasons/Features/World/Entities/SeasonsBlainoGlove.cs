namespace Oracles;

// enemyCode5f. A hit on the guard exposes Blaino for 30 updates. Other glove modes attack Link.
internal sealed partial class SeasonsBlainoGlove : SeasonsBoxingEnemy
{
    private readonly SeasonsBlainoEnemy _parent;
    internal SeasonsBlainoGlove(SeasonsGameplaySession session,SeasonsTalkNpcDatabase data,SeasonsBlainoEnemy parent)
        : base(session,data,0x5f,parent.Position) { _parent=parent; }

    internal void StunWithFighter() { Write(0x24,Read(0x24)&0x7f); State=3; }
    internal void RecoverGuard() { Write(0x24,Read(0x24)|0x80); Mode=0x40; State=1; Substate=0; }

    public override void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)
    {
        if(Finished) return;
        int contact=Read(0x2a); Write(0x2a,contact&0x7f);
        if(State==0)
        {
            Write(0x3d,Session.Random.Next().Value); Write(0x3e,1);
            Write(0x16,0x80); Write(0x17,0xd0+_parent.Slot); State=1;
        }
        else if(_parent.Finished) { Delete(); return; }
        if((contact&0x80)!=0 && (sbyte)Read(0x2b)<0) Write(0x2b,0);
        if(Mode==0x40 && contact is 0x8a or 0x8b)
        {
            State=2; Write(0x24,Read(0x24)&0x7f); Write(7,30); Word(0x0e,0);
            _parent.Write(0x2b,0xf8); _parent.Write(0x0e,0); _parent.Write(0x0f,0);
        }
        if(State==2)
        {
            if(Tick(7)) { State=1; Write(0x24,Read(0x24)|0x80); _parent.Write(0x25,0x56); }
            else { _parent.Write(0x2e,2); _parent.Write(0x25,0x3b); }
            StunnedPosition(); return;
        }
        if(State==3) { Write(0x2b,_parent.Read(0x2b)); StunnedPosition(); return; }
        int action=_parent.Read(0x31);
        if(action!=Read(0x31)) { Write(0x31,action); Mode=0x40; Substate=0; }
        switch(action)
        {
            case 0: case 1: Guard(); return;
            case 2:
                if(Substate==0) { Substate=1; Mode=0x57; }
                Guard();
                SetXY(Position+Offset("blaino-jab",_parent.Facing*4+((frame.Counter&4)>>1))); return;
            case 3: LungingPunch(); return;
            case 4: StraightPunch(); return;
            case 5: Uppercut(contact); return;
        }
    }

    private Vector2 Offset(string table,int index)
    {
        var offsets=Data.NativeTable(table);
        return new((sbyte)offsets[index+1],(sbyte)offsets[index]);
    }
    private void Guard()
    {
        Write(0x0f,_parent.Read(0x0f)); SetXY(_parent.Position+Offset("blaino-guard",_parent.Facing*2));
        DrawFacing(_parent.Facing); Visible=true;
    }
    private void StunnedPosition()
    {
        SetXY(_parent.Position+new Vector2((sbyte)Data.NativeTable("blaino-stunned")[_parent.Facing],-8));
        DrawFacing(_parent.Facing); Visible=true;
    }
    private void SaveOffset()
    { Write(0x32,(int)(Position.Y-_parent.Position.Y)); Write(0x33,(int)(Position.X-_parent.Position.X)); }
    private void Follow(bool moving)
    {
        SetXY(_parent.Position+new Vector2((sbyte)Read(0x33),(sbyte)Read(0x32)));
        DrawFacing(_parent.Facing);
        if(moving) Move();
        SaveOffset();
    }
    private void LungingPunch()
    {
        if(Substate==0)
        {
            Substate=1; Mode=4; Speed=0x0a; Write(7,30); Guard(); Angle=_parent.Facing*8^16; SaveOffset();
        }
        if(Substate==1) { if(!Tick(7)) { Follow(true); return; } Substate=2; Write(7,4); }
        if(Substate==2)
        {
            if(!Tick(7)) { Follow(false); return; }
            Substate=3; Write(7,10); Speed=0x78; Angle^=16;
        }
        if(Substate==3) { if(!Tick(7)) { Follow(true); return; } Substate=4; Write(7,20); }
        if(Substate==4)
        {
            if(!Tick(7)) { Follow(false); return; }
            Substate=5; Write(7,20); Speed=0x28; Angle^=16;
        }
        if(Tick(7)) Guard(); else Follow(true);
    }
    private void StraightPunch()
    {
        if(Substate==0) { Substate=1; Mode=0x57; }
        if(Substate==1)
        {
            Guard(); if(_parent.Read(5)<2) return;
            Angle=_parent.Read(9); SaveOffset(); Word(0x14,-0x80); Mode=0x58; Substate=2; Write(7,10); Speed=0x50;
        }
        if(Substate==2)
        {
            if(Tick(7)) { Substate=3; Write(7,8); Speed=0x64; Angle^=16; }
            Follow(true); Word(0x0e,ReadWord(0x0e)-ReadWord(0x14)); Word(0x14,ReadWord(0x14)+0x80); return;
        }
        if(Tick(7)) { Guard(); return; }
        Write(0x0f,Read(0x0f)+2); Follow(true);
    }
    private void Uppercut(int contact)
    {
        if(Substate==0) { Substate=1; Write(0x24,Read(0x24)&0x7f); Mode=0x58; }
        if(Substate==1 && _parent.Read(5)>=2)
        {
            Write(7,30); Write(0x26,8); Write(0x27,8);
            Write(0x24,Read(0x24)|0x80); Substate=2; Word(0x14,-0x440);
        }
        if(Substate==2)
        {
            if(!Tick(7)) { Write(0x26,6); Write(0x27,6); }
            if(Read(0x34)>0 && Tick(0x34)) Session.Link.SetNativeContactRecoilCounters(_parent.Read(9),20);
            if(contact==0x80)
            {
                Write(0x34,8);
                Session.Link.SetScriptedZHigh(unchecked((byte)(Session.Link.ScriptedZHigh-8)));
                int angle=_parent.Read(9);
                Vector2 offset=((angle+4)&0x18) switch {0=>Vector2.Up,8=>Vector2.Right,16=>Vector2.Down,_=>Vector2.Left};
                Session.Link.SetScriptedPosition(Position+offset*4);
                Session.Link.SetNativeContactRecoilCounters(angle,0);
            }
        }
        SetXY(_parent.Position+Offset("blaino-guard",_parent.NativeAnimationParameter));
        DrawFacing(_parent.NativeAnimationParameter); if(Substate==2) Gravity(0x34);
    }
}

namespace Oracles;

// gnarledKeyhole.s: INTERAC$21 owns the rising entrance in its native slot.
internal sealed class SeasonsGnarledKeyholeRoomEntity(SeasonsGameplaySession session,
    SeasonsTalkNpcDatabase data, NativeObjectInstruction source) : SeasonsKeyholeRoomEntity(session, source)
{
    private const int Counter1 = 0x46, Counter2 = 0x47;

    protected override IReadOnlyList<CutsceneCommand> InitializeClosed()
    {
        Session.Memory.SetField("wDisableWarpTiles", 1);
        SetCollisions("gnarled-closed-collisions");
        return data.Program("gnarledKeyholeScript");
    }

    protected override void CancelOpening() => Session.Memory.SetField("wDisableWarpTiles", 0);

    protected override void AdvanceOpening()
    {
        switch (State)
        {
            case 2:
                State=3; Slot[Counter1]=30;
                Session.Memory.SetField("wLinkForceState",8); Session.Memory.SetField("wcc50",0);
                Input.SetDisabledObjects((byte)(Session.DisabledObjects|0x80));
                Session.Entities.BeginHorizontalScreenShake(15);
                goto case 3;
            case 3:
                SpawnStone();
                Slot[Counter1]--;
                if (Slot[Counter1]!=0) { Session.Entities.BeginHorizontalScreenShake(15); return; }
                int step=Slot[Counter2];
                if (step<4)
                {
                    Slot[Counter2]=++step;
                    Session.World.ApplyUniqueGraphics(Session.Room,data.NativeTable("gnarled-graphics")[step]);
                    Session.Sound.PlaySound(SoundId.SndRoller);
                    var counters=data.NativeTable("gnarled-counters");
                    Slot[Counter1]=counters[step*2];
                    if (counters[step*2+1]!=0) State++;
                }
                else State++;
                Session.Entities.SetVerticalScreenShake(4);
                return;
            case 4:
                SetCollisions("gnarled-open-collisions");
                Session.Memory.SetField("wDisableWarpTiles",0);
                Input.SetDisabledObjects(0); Input.SetMenuDisabled(0);
                Session.Sound.PlaySound(SoundId.SndSolvePuzzle);
                SetMusic(Session.Sound.NativeRoomMusic);
                Finished=true;
                return;
            default: throw new NotSupportedException($"{Placement.Source}: INTERAC$21 state ${State:x2}.");
        }
    }
    private void SetCollisions(string table)
    {
        var positions=data.NativeTable("gnarled-positions"); var collisions=data.NativeTable(table);
        for(int i=0;i<positions.Length;i++) Session.Room.SetPackedTileCollision(positions[i],collisions[i]);
    }
    private void SpawnStone()
    {
        int counter=Session.FrameCounter;
        if((counter&1)!=0)return;
        // RNG precedes allocation even when every interaction slot is occupied.
        int random=Session.Random.Next().Value;
        int subid=data.NativeTable("gnarled-stone-subids")[(counter&6)>>1];
        var position=new Vector2(0x48+((random&0xf8)>>3)-0x10,0x48+(random&7)-4);
        Session.Entities.TryAllocateInteraction(()=>new SeasonsGnarledStoneRoomEntity(Session,data,
            Placement with { Id=0x4b,SubId=subid,X=(int)position.X,Y=(int)position.Y },Session.Room));
    }
}

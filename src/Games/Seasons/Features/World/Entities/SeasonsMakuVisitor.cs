namespace Oracles;

// Zelda $44:$08 and Impa $9d:$03 accompany the linked return to Maku's canopy.
internal sealed class SeasonsMakuVisitor : NativeNpcRoomEntity
{
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;
    private bool Zelda => Npc.Record.Id==0x44;
    internal SeasonsMakuVisitor(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data, NativeObjectInstruction source, OracleRoomData room)
        : base(data.Create(source,room,session.World.SpritePalettes),session.Memory,session.Link,
            index=>data.Animation(source.Id,index),data.Text) { _session=session; _data=data; }
    protected override bool InitializeNpc(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)
    {
        if(!_session.Save.HasGlobalFlag(SeasonsGlobalFlag.GotMakuSeed) || _session.Save.HasGlobalFlag(SeasonsGlobalFlag.ZeldaKidnappedSeen) ||
            !Zelda && _session.Save.HasGlobalFlag(0x28)) { Delete(); return false; }
        Npc.SetScriptVisible(true);
        Npc.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(0x82));
        Script=new SeasonsMakuVisitorScriptHost(this,_session,_data,Zelda ? "zeldaScript_blessingBeforeFightingOnox" : "impaScript_gotMakuSeedDidntSeeZeldaKidnapped");
        return Zelda;
    }
    protected override void AdvanceNpc(RoomEntityFrame frame)
    {
        if(_session.Save.HasGlobalFlag(0x26)) Npc.FaceLinkAndAnimateOneUpdate(frame.Player);
        else if(Zelda) Npc.AdvanceAnimationUpdates(1);
        else Npc.AnimateAsNpcOneUpdate(frame.Player);
    }
}

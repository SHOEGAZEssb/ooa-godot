namespace Oracles;

internal sealed class SeasonsMakuTreeScriptHost : NpcInteractionCommandHost
{
    private readonly SeasonsMakuTreeRoomEntity _owner;
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;
    private bool _movementLock;
    internal SeasonsMakuTreeScriptHost(SeasonsMakuTreeRoomEntity owner,SeasonsGameplaySession session,
        SeasonsTalkNpcDatabase data,string program):base(owner,session.Rooms,session.Entities,session.Dialogue,data.Program(program))
    {_owner=owner;_session=session;_data=data;}
    public override void PlaySound(int sound)=>_session.Sound.PlaySound(sound);
    public override void OrRoomFlag(int flag)=>_session.Save.SetRoomFlag(_session.Rooms.ActiveGroup,_session.RoomId,(byte)flag);
    public override bool GateOpen(string gate) => gate == "flagset $00, $cd00"
        ? (_session.Memory.ReadField("wScrollMode") & 1) != 0 : base.GateOpen(gate);
    public override void SetMusic(int music)
    { _session.Sound.SetNativeActiveMusic(music); _session.Sound.PlayNativeSound(music); }
    public override int ReadMemory(string binding)=>binding switch
    {
        "wIsLinkedGame"=>_session.Memory.ReadField(binding),
        "$cc39"=>_session.Memory.ReadWramByte(0xcc39),
        "cfc0bit7"=>(_session.Memory.ReadWramByte(0xcfc0)>>7)&1,
        "$cfc0"=>_session.Memory.ReadWramByte(0xcfc0),
        "wcc95"=>_session.Memory.ReadField(binding),
        "Interaction.state"=>_owner.ReadByte(0x44),
        "$61" or "Interaction.animParameter"=>_owner.Npc.CurrentAnimationParameter,
        string flag when flag.StartsWith("flag:",StringComparison.Ordinal)=>_session.Save.HasGlobalFlag(Convert.ToInt32(flag[5..],16))?1:0,
        _=>throw UnsupportedCommand($"read {binding}")
    };
    public override void WriteMemory(string binding,int value)
    {
        if(binding!="wcc95")throw UnsupportedCommand($"write {binding}");
        _session.Memory.SetField(binding,(byte)value);_movementLock=value==0x80;
    }
    public override void RunNativeHandler(string handler)
    {
        if(handler.StartsWith("setcounter1 ", StringComparison.Ordinal))
        { _owner.WriteByte(0x46, Convert.ToInt32(handler["setcounter1 ".Length..].TrimStart('$'), 16)); return; }
        if(handler=="incstate"){_owner.WriteByte(0x44,_owner.ReadByte(0x44)+1);return;}
        if(handler=="gate-sword-grant")
        {
            if(_session.Entities.TryCreateGroundTreasure(new(_session.Rooms.ActiveGroup,_session.RoomId,0,
                (int)ScriptPlayer.Position.Y,(int)ScriptPlayer.Position.X,"TREASURE_OBJECT_SWORD_03",
                "scripts.s:makuTreeScript_gateHit giveitem ITEM_SWORD,$03")
                {GrabMode=TreasureGrabMode.SpinSlash,RoomFlagTiming=GroundTreasureRoomFlagTiming.Never,
                    ExpectedTreasureId=TreasureId.Sword,ExpectedSubId=3,ExpectedObjectParameter=1}))
                _owner.WriteByte(0x46,3);
            return;
        }
        string[] pieces=handler.Split(' ',2);
        string[] args=pieces.Length==1?[]:pieces[1].Split(',',StringSplitOptions.TrimEntries);
        if(pieces[0]!="asm15")throw UnsupportedCommand(handler);
        int argument=args.Length>1?Convert.ToInt32(args[1].StartsWith("<TX_",StringComparison.Ordinal)?args[1][4..]:args[1].TrimStart('$'),16)&255:0;
        switch(args[0])
        {
            case "scriptHelp.makuTree_checkGateHit":
                if(!ScriptPlayer.IsAttacking || _session.Memory.ReadField("wcc63")!=0 || ScriptPlayer.IsDying)return;
                Vector2 link=ScriptPlayer.Position,gate=ScriptActor.Position;
                if(unchecked((byte)(ScriptPlayer.ObjectZHigh+7))<14 &&
                    unchecked((byte)((int)link.Y-(int)gate.Y+_owner.ReadByte(0x66)+6))<(_owner.ReadByte(0x66)+6)*2 &&
                    unchecked((byte)((int)link.X-(int)gate.X+_owner.ReadByte(0x67)+6))<(_owner.ReadByte(0x67)+6)*2)
                    _session.Memory.SetWramByte(0xcfc0,1);
                return;
            case "scriptHelp.makuTree_storeIntoVar37SpawnBubbleIf0":_owner.SetMakuAnimation(argument);return;
            case "scriptHelp.makuTree_setMakuMapText":_session.Save.SetMakuMapTextPresent(Localized(argument));return;
            case "scriptHelp.makuTree_showTextAndSetMapTextBasedOnStage":argument=_owner.StageMapText;goto case "scriptHelp.makuTree_showTextAndSetMapText";
            case "scriptHelp.makuTree_showTextBasedOnVar":ShowText(0x1700|argument,_data.Text(0x1700|argument));return;
            case "scriptHelp.makuTree_dropMakuSeed":
                _session.Entities.TryAllocateInteraction(() => new SeasonsFallingMakuSeedRoomEntity(_session,_data,
                    new(0,0,2,false,0,0x93,1,(int)ScriptActor.Position.Y,(int)ScriptActor.Position.X,0,0,0,0,"scriptHelp.makuTree_dropMakuSeed")));
                return;
            case "scriptHelp.makuTree_OnoxTauntingAfterMakuSeedGet":
                _session.Memory.SetField("wCutsceneTrigger",0x0e);_session.Save.SetGlobalFlag(SeasonsGlobalFlag.GotMakuSeed);return;
            case "fadeoutToBlackWithDelay":
                _session.StartOpening(SeasonsOpeningPhase.Complete).Fade(true,black:true);return;
            case "scriptHelp.makuTree_disableEverythingIfUnlinked":
                if (_session.Memory.ReadField("wIsLinkedGame")==0)
                { _session.Memory.SetField("wMenuDisabled",0);_session.DisabledObjects=0; }
                return;
            case "scriptHelp.seasonsFunc_15_619a":
                if (_session.Memory.ReadWramByte(0xcc66)==0)
                {
                    _session.Memory.SetField("wLinkForceState",8);_session.Memory.SetField("wcc50",0x80);
                    _session.Link.SetScriptedPosition(new(0x50,0x68)); _session.Link.Face(Vector2I.Up);
                }
                return;
            case "scriptHelp.makuTree_showTextAndSetMapText":_session.Save.SetMakuMapTextPresent(Localized(argument));goto case "scriptHelp.makuTree_showText";
            case "scriptHelp.makuTree_showText":argument=Localized(argument);ShowText(0x1700|argument,_data.Text(0x1700|argument));return;
            case "scriptHelp.makuTree_dropGnarledKey":_owner.SpawnKey(true);return;
        }
        throw UnsupportedCommand(handler);
    }
    private int Localized(int index)=>_session.Memory.ReadField("wIsLinkedGame")==0?index:index+0x1b;
    protected override void ResetHostState()
    {
        if(_movementLock && (_session.Memory.ReadField("wcc95")&0x80)!=0)_session.Memory.SetField("wcc95",0);
        _movementLock=false;base.ResetHostState();
    }
}

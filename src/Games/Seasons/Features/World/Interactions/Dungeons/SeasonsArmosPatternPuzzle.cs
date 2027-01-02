namespace Oracles;

// INTERAC $67: demonstrate one imported movement program, then accept the
// same ordered floor positions from Link. The reward uses the normal treasure lane.
internal sealed class SeasonsArmosPatternPuzzle : NativeNpcRoomEntity
{
    private static readonly Lazy<IReadOnlyDictionary<string,IReadOnlyList<CutsceneCommand>>> Programs =
        new(() => CutsceneCommandCatalog.LoadPrograms(SeasonsGameContent.AssetRoot + "cutscenes/d8_armos_pattern.tsv"));
    private static readonly Lazy<byte[][]> Paths = new(() => GeneratedTable.Load(
        SeasonsGameContent.AssetRoot + "objects/d8_armos_paths.tsv",
        new("D8 Armos paths", GeneratedTableKeySemantics.Unique, ["pattern","positions","source"], ["pattern"], headerRequired:true))
        .Rows.OrderBy(r=>r.UnsignedDecimal(0)).Select(r=>Convert.FromHexString(r.RequiredString(1))).ToArray());
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _npcs;
    private readonly NativeObjectInstruction _source;
    private readonly OracleRoomData _room;
    private PatternScript? _program;
    private bool _cameraOwned;
    private readonly NativeScriptInputControl _input;
    private const int State = 0x44, Pattern = 0x43, PathIndex = 0x78, LastTile = 0x79;
    internal SeasonsArmosPatternPuzzle(SeasonsGameplaySession session, SeasonsTalkNpcDatabase npcs,
        NativeObjectInstruction source, OracleRoomData room)
        : base(npcs.Create(source,room,session.World.SpritePalettes), session.Memory, session.Link,
            index=>npcs.Animation(source.Id,index),npcs.Text)
    {
        _session=session;_npcs=npcs;_source=source;_room=room;_input=new(session.Memory);
        Npc.SetBlocksLink(false);Npc.SetScriptVisible(false);
        InitializationGraphics=()=>session.Save.HasRoomFlag(room.Group,room.Id,OracleSaveData.RoomFlagItem)
            ? null : InteractionGraphicsHeaders.For(room.AssetRoot).Get(source.Id,source.SubId);
    }
    private int LinkTile(Player link) => (((int)link.Position.Y+4)&0xf0)|(((int)link.Position.X>>4)&15);
    public override NpcCharacter? FindTalkTarget(Player player)=>null;
    private void Show(int flags)
    {
        WriteByte(0x5a,flags);Npc.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(flags));
        Npc.SetScriptVisible((flags&0x80)!=0);
    }
    protected override bool InitializeNpc(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)
    {
        if(_session.Save.HasRoomFlag(_room.Group,_room.Id,OracleSaveData.RoomFlagItem)){Delete();return false;}
        Npc.SetCollisionRadii(10,10); SetAnimation(0); return false;
    }
    protected override bool UpdateNativeNpc(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)
    {
        var link=frame.Player;
        switch(ReadByte(State))
        {
            case 1:
                if(_session.Memory.ReadField("wLinkDeathTrigger")!=0 ||
                    !link.NativeActiveLinkOverlaps(Npc.ObjectCollisionBounds,0))return true;
                int p=_session.Entities.Random.Next().Value&3;
                WriteByte(Pattern,p);WriteByte(State,2);WriteByte(LastTile,LinkTile(link));
                _input.SetDisabledObjects(0x81);Show(0x82);
                _session.Memory.SetField("wCameraFocusedObject",Npc.NativeState!.Page);
                _session.Memory.SetField("wCameraFocusedObjectType",0x40);_cameraOwned=true;
                _session.Transitions.NativeCameraFocus=Npc.Position;
                _session.Entities.TryCreatePuzzlePuff(Npc.Position);
                _program=new(this,_session,_npcs,Programs.Value[$"d8ArmosScript_pattern{p+1}"]);return true;
            case 2:
                if((frame.Counter&1)!=0)Show(ReadByte(0x5a)^0x80);
                Npc.AdvanceAnimationUpdates(1);_program!.AdvanceObjectUpdate(link);
                if(_cameraOwned)_session.Transitions.NativeCameraFocus=Npc.Position;return true;
            case 3:
                Show(0);int tile=LinkTile(link);
                if(tile==ReadByte(LastTile))return true;
                var path=Paths.Value[ReadByte(Pattern)];int index=ReadByte(PathIndex);
                if(tile!=path[index]){_session.Sound.PlaySound(0x5a);Delete();return true;}
                _session.Entities.TryWriteQueuedRoomTile(_session.Rooms,(byte)tile,0xa2);
                _session.Sound.PlaySound(0x62);
                if(tile==0x1c)
                {
                    WriteByte(State,4);_session.Sound.PlaySound(0x4d);
                    _program=new(this,_session,_npcs,Programs.Value["d8ArmosScript_giveKey"]);
                }
                else {WriteByte(PathIndex,index+1);WriteByte(LastTile,tile);}
                return true;
            case 4:
                _program!.AdvanceObjectUpdate(link);
                if(!_program.HasState)Delete();return true;
            default:return true;
        }
    }
    private void RestoreCamera()
    {
        if(!_cameraOwned)return;
        _cameraOwned=false;_session.Transitions.NativeCameraFocus=null;
        _session.Memory.SetField("wCameraFocusedObject",_session.Memory.ReadField("wLinkObjectIndex"));
        _session.Memory.SetField("wCameraFocusedObjectType",0);
    }
    public override void ReleaseNativeInteractionSlot()
    {
        if(_cameraOwned)RestoreCamera();
        _input.Cancel();
        _program?.Cancel();base.ReleaseNativeInteractionSlot();
    }
    private sealed class PatternScript(SeasonsArmosPatternPuzzle owner, SeasonsGameplaySession session,
        SeasonsTalkNpcDatabase npcs,IReadOnlyList<CutsceneCommand> commands)
        : SeasonsTalkNpcScriptHost(owner,session,npcs,commands)
    {
        public override void ScriptEnded() { }
        public override void RunNativeHandler(string handler)
        {
            if(handler=="asm15 setCameraFocusedObjectToLink"){owner.RestoreCamera();return;}
            base.RunNativeHandler(handler);
        }
        public override void SpawnItem(CutsceneSpawnItemCommand item)
        {
            var treasure=Session.Entities.Treasures.GetObject(item.TreasureId,item.Parameter);
            Session.Entities.TryCreateGroundTreasure(GroundTreasureGrantRequest.FromNativeObject(owner._room,
                owner._source.Address,(int)owner.Npc.Position.Y,(int)owner.Npc.Position.X,treasure,owner._source.Source));
        }
    }
}

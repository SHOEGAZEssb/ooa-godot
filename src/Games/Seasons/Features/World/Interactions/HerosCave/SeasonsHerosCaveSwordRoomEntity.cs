
namespace Oracles;

// INTERAC$c6 owns the chest signal, direct grant, $60 spin presentation and return.
internal sealed class SeasonsHerosCaveSwordRoomEntity : NpcCharacterRoomEntityAdapter,
    INativeInteractionRoomEntity, IFixedRoomEntity, IRoomEntityLifetime,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, IAlwaysUpdateDuringScreenTransitionRoomEntity, INativeObjectGraphicsInitialization
{
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsHerosCaveDatabase _data;
    private NativeInteractionState _state = null!;
    private bool _retired, _finished;
    private OracleRuntimeState Memory=>_session.Memory;
    internal int State=>_state is null?0:_state[0x44];
    internal int Counter=>_state[0x46];
    internal bool SequenceActive=>State>=2 && !Finished;
    public bool Finished=>_finished || _retired || _state is not null && _state[0x40]==0;
    public bool NativeInitializationPending=>State==0;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => NativeInitializationPending
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(0xc6, 0) : null;
    public bool UpdatesDuringDialogue=>State==0 || _state is not null && (_state[0x40]&0x80)!=0;
    public bool UpdatesDuringRoomEntityFreeze=>UpdatesDuringDialogue;

    internal SeasonsHerosCaveSwordRoomEntity(SeasonsGameplaySession session,SeasonsHerosCaveDatabase data,NpcCharacter actor)
        :base(actor,actor.SetTransitionDrawOffset)
    {
        _session=session;_data=data;
        Entity.SetWorldToScreen(session.Transitions.WorldToGameplayScreen,()=>session.Scrolling);
    }
    public void BindNativeInteractionSlot(int slot)
    {
        _state = new(Memory, slot);
        _state.InitializeHeader(0xc6, 0);_state[0x44] = 0;
        _state[0x4b] = (int)Entity.Position.Y;_state[0x4d] = (int)Entity.Position.X;
    }
    public void ReleaseNativeInteractionSlot()
    {
        if(!_retired && _state is not null && _state[0x41]==0xc6)
            _state.Clear();
        _retired=true;
    }
    private bool Tick(){_state[0x46] = _state[0x46]-1;return _state[0x46]==0;}
    public void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)=>Advance();
    public void UpdateDuringScreenTransition(RoomEntityFrame frame){if(State==0 || UpdatesDuringDialogue)Advance();}
    public override ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if(State==0)Advance();
        return Entity.Visible?ScreenTransitionPresentation.Visible:ScreenTransitionPresentation.Hidden;
    }
    private void Advance()
    {
        if(Finished)return;
        switch(State)
        {
            case 0:
                _state[0x44] = 1;Memory.SetField("wcca1",1);return;
            case 1:
                if(Memory.ReadField("wcca2")==0)return;
                Memory.SetField("wDisableLinkCollisionsAndMenu",(byte)_data.Constant("input-mask"));
                Memory.SetField("wDisabledObjects",(byte)_data.Constant("input-mask"));
                _state[0x44] = 2;_state[0x40] = _state[0x40]|0x80;_state[0x50] = _data.Constant("move-speed");_state[0x46] = _data.Constant("move-wait");
                _state[0x5a] = 0x80;Entity.SetFixedDrawPriority(ObjectDrawPriority.FixedHighPriorityZIndex);Entity.SetScriptVisible(true);return;
            case 2:
                if(!Tick())
                {
                    Vector2 precise = _state.Position;
                    Vector2 pixel=OracleObjectMovement.Shared.ApplySpeed(ref precise,_state[0x50],_state[0x49]);
                    int x=(int)(precise.X*256),y=(int)(precise.Y*256);
                    _state.SetWord(0x4c, x); _state.SetWord(0x4a, y); Entity.SetStatePosition(pixel);return;
                }
                _state[0x44] = 3;_session.Inventory.GiveTreasure(TreasureId.Sword,1);
                _session.Sound.PlaySound(SoundId.SndGetItem);_session.ShowText(0x001c,_data.Text(0x001c));return;
            case 3:
                if(_session.Entities.TextActiveSource())return;
                _state[0x44] = 4;_state[0x5a] = 0;Entity.SetScriptVisible(false);_state[0x46] = _data.Constant("return-wait");
                var request=new GroundTreasureGrantRequest(_session.Rooms.ActiveGroup,_session.RoomId,0,
                    (int)_session.Link.Position.Y&255,(int)_session.Link.Position.X&255,"TREASURE_OBJECT_SWORD_03","herosCaveSwordChest.s:@state3")
                {GrabMode=TreasureGrabMode.SpinSlash,RoomFlagTiming=GroundTreasureRoomFlagTiming.Never,
                    ExpectedTreasureId=TreasureId.Sword,ExpectedSubId=3,ExpectedObjectParameter=1};
                if(_session.Entities.TryCreateGroundTreasure(request))_session.Sound.PlaySound(SoundId.SndCtrlMediumFadeOut);
                return;
            case 4:
                if(!Tick())return;
                _session.Save.SetRoomFlag(_session.Rooms.ActiveGroup,_session.RoomId,OracleSaveData.RoomFlagItem);
                _session.Entities.OnRoomWarpRequested(_data.ReturnWarp(_session.Rooms.ActiveGroup,_session.RoomId));
                _session.Sound.PlaySound(SoundId.SndFadeOut);_finished=true;return;
            default:throw new NotSupportedException($"herosCaveSwordChest.s: unsupported INTERAC$c6 state${State:x2}.");
        }
    }
}

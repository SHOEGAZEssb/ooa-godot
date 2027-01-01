
namespace Oracles;

// $71:$06 runs after D1. Its raw state-zero request is consumed on D1's next visit.
internal sealed class DimitriDepartureRoomEntity : INativeInteractionRoomEntity,IFixedRoomEntity,IRoomEntityLifetime,IScreenTransitionPreloadRoomEntity
{
    private readonly RoomSession _rooms;
    private readonly RoomEntityManager _entities;
    private readonly DimitriDepartureScriptHost _script;
    private NativeInteractionState _state = null!;
    private bool _retired;
    internal OracleRuntimeState Memory=>_entities.RuntimeState;
    public Node2D Node {get;}=new(){Name="DimitriDeparture_71_06",Visible=false};
    public bool Finished=>_retired || _state is not null && _state[0x40]==0;
    public bool NativeInitializationPending=>!Finished && (_state is null || _state[0x44]==0);
    internal DimitriDepartureRoomEntity(RoomSession rooms,RoomEntityManager entities,DimitriDepartureDatabase data)
    {_rooms=rooms;_entities=entities;_script=new(this,rooms,entities,data);}
    public void BindNativeInteractionSlot(int slot)
    {_state = new(Memory, slot);_state.InitializeHeader(0x71, 6);}
    public void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)
    {
        if(Finished)return;
        // player owns the live death trigger; its raw WRAM alias is not produced yet.
        if(frame.Player.IsDying)
        {Memory.SetField("wDisabledObjects",0);_script.Relinquish();ReleaseNativeInteractionSlot();return;}
        if(_state[0x44]==0)
        {
            if((_rooms.SaveData.ReadField("wDimitriState")&0x40)!=0 || Memory.ReadWramByte(0xd101)!=0x0c)
            {ReleaseNativeInteractionSlot();return;}
            if(Memory.ReadWramByte(0xd138)!=0)return;
            _state[0x44] = 1;_script.Begin();
            _script.SetTransitions(1);
            Memory.SetWramByte(0xd103,2);Memory.SpecialObjectSlotState = AnimalCompanionState.Scripted;
            return;
        }
        if(_state[0x44]!=1)throw new NotSupportedException($"companionScripts.s:$71:$06 state${_state[0x44]:x2}.");
        _script.Advance(frame.Player);
    }
    internal Vector2 NativePosition=>new(_state[0x4d],_state[0x4b]);
    internal void SetFacing(int[] frame)
    {
        _state[0x60] = frame[0]; _state[0x61] = frame[1]; _state.SetWord(0x62, frame[2]);
        _state.SetWord(0x5e, frame[3]);
    }
    internal void EndScript()
    {Memory.SetField("wStatusBarNeedsRefresh",(byte)(Memory.ReadField("wStatusBarNeedsRefresh")|2));_script.Relinquish();ReleaseNativeInteractionSlot();}
    public void ReleaseNativeInteractionSlot()
    {
        if(_retired)return;
        _script.Cancel();
        if(_state is not null && _state[0x41]==0x71 && _state[0x42]==6)
            _state.Clear();
        _retired=true;
    }
    public void SetTransitionDrawOffset(Vector2 offset) { }
    // No sprite; the incoming state-zero visit still evaluates the D1 gate.
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)=>ScreenTransitionPresentation.Hidden;
    public ScreenTransitionPresentation PrepareForScreenTransition(Player? player, ICollection<RoomEntitySpawn> spawns)
    {
        if (player is not null && NativeInitializationPending)
            UpdateFrame(new(player, _entities.FrameCounter, false, null), spawns);
        return ScreenTransitionPresentation.Hidden;
    }
}

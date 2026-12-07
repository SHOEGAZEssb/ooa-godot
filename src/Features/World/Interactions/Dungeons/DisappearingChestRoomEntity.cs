namespace Oracles;

internal sealed class DisappearingChestRoomEntity(RoomEntityManager owner, RoomSession rooms,
    NativeObjectInstruction source, OracleRoomData room) : CutsceneCommandHost, INativeInteractionRoomEntity,
    IFixedRoomEntity, IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    private NativeInteractionState _state = null!;
    private CutsceneCommandRunner _script = null!;
    public bool Finished { get; private set; }
    public bool NativeInitializationPending => !Finished && _state[0x44] == 0;
    public bool UpdatesDuringDialogue => NativeInitializationPending;
    public bool UpdatesDuringRoomEntityFreeze => NativeInitializationPending;
    public Node2D? PresentationNode => null;
    public override bool ScriptExecutionBlocked => owner.IsScriptTextActive() || owner.RuntimeState.ReadField("wLinkDeathTrigger") != 0;
    public override bool DialogueOpen => owner.IsScriptTextActive();
    public void SetTransitionDrawOffset(Vector2 offset) { }
    public void BindNativeInteractionSlot(int slot)
    {
        _state=new(owner.RuntimeState,slot);
        _state.Clear();
        _state[0x40]=1; _state[0x41]=source.Id; _state[0x42]=source.SubId;
        _state.Position=new(source.X,source.Y);
        _script=new(this,_state);
    }

    private void Advance()
    {
        if (owner.IsOutgoingEntity(this)) { Finished=true; return; }
        bool first=NativeInitializationPending;
        if (first)
        {
            _state[0x44]=1;
            owner.RuntimeState.SetWramByte(0xcfc1,0);
            owner.RuntimeState.SetWramByte(0xcfc2,0);
            _script.Start(CutsceneCommandCatalog.Load(room.AssetRoot+"cutscenes/disappearing_chest.tsv"));
        }
        _script.AdvanceFrame();
        // dungeonScript.s: state0 tail-calls the interpreter. State1 handles deletion.
        Finished=!first && !_script.Active;
    }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) Advance();
        return ScreenTransitionPresentation.Hidden;
    }
    public void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)=>Advance();
    public override bool RoomFlagSet(int flag)=>rooms.SaveData.HasRoomFlag(room.Group,room.Id,(byte)flag);
    public override void PlaySound(int sound)=>owner.OnSoundRequested(sound);
    public override void RunNativeHandler(string handler)
    {
        switch (handler)
        {
            case "CreatePuff": owner.TryCreatePuzzlePuff(_state.Position); break;
            case "WriteFloor":
                if (rooms.TrySetTile((byte)room.GetPackedPosition(_state.Position),0xa0)) owner.OnRoomTileChanged();
                break;
            default: throw UnsupportedCommand(handler);
        }
    }
    public override void ScriptEnded() { }
}

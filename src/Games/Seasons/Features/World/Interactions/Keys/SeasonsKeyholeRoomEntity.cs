namespace Oracles;

// nextToOverworldKeyhole sets the room flag and signals the waiting interaction.
// Its script and the native steps after incstate share one slot and input lock.
internal abstract class SeasonsKeyholeRoomEntity(SeasonsGameplaySession session, NativeObjectInstruction source)
    : CutsceneCommandHost, INativeInteractionRoomEntity, IFixedRoomEntity, IRoomEntityLifetime,
      IScreenTransitionPreloadRoomEntity
{
    protected const int Enabled = 0x40;
    private const int Id = 0x41, SubId = 0x42, StateOffset = 0x44;
    private const int WaitingForKey = 1;
    private CutsceneCommandRunner _runner = null!;
    protected NativeInteractionState Slot { get; private set; } = null!;
    protected int State { get => Slot[StateOffset]; set => Slot[StateOffset] = value; }
    protected SeasonsGameplaySession Session => session;
    protected NativeObjectInstruction Placement => source;
    internal NativeScriptInputControl Input { get; } = new(session.Memory);
    internal bool CanTrigger => !Finished && State == WaitingForKey && InKeyholeRoom;
    public bool Finished { get; protected set; }
    public bool NativeInitializationPending => !Finished && State == 0;
    public Node2D? PresentationNode => null;
    public override bool DialogueOpen => session.Dialogue.IsOpen;
    public override bool ScriptExecutionBlocked => DialogueOpen && !session.Dialogue.AllowsNativeScriptCommands;

    public void BindNativeInteractionSlot(int slot)
    {
        Slot = new(session.Memory, slot);
        Slot.Clear();
        Slot[Enabled] = 1;
        Slot[Id] = source.Id;
        Slot[SubId] = source.SubId;
        Slot.Position = new(source.X, source.Y);
        _runner = new(this, Slot);
    }

    public void ReleaseNativeInteractionSlot()
    {
        Input.Cancel();
        if (State != 0 && !Finished) CancelOpening();
        _runner.Clear();
        Slot.Clear();
        Finished = true;
    }

    public void SetTransitionDrawOffset(Vector2 offset) { }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) Initialize();
        return ScreenTransitionPresentation.Hidden;
    }

    private void Initialize()
    {
        if (session.Save.HasRoomFlag(session.Rooms.ActiveGroup, session.RoomId, OracleSaveData.RoomFlag80))
        {
            Finished = true;
            return;
        }
        State = WaitingForKey;
        _runner.Start(InitializeClosed());
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        if (NativeInitializationPending) Initialize();
        else if (State == WaitingForKey)
        {
            if (InKeyholeRoom) _runner.AdvanceFrame();
            else Finished = true;
        }
        else AdvanceOpening();
    }

    protected virtual bool InKeyholeRoom => true;
    protected abstract IReadOnlyList<CutsceneCommand> InitializeClosed();
    protected abstract void AdvanceOpening();
    protected virtual void CancelOpening() { }

    // miscellaneous1.s: the floodgate and D4 share the tail after selecting music.
    protected void FinishPuzzle()
    {
        Input.SetMenuDisabled(0);
        Input.SetDisabledObjects(0);
        PlaySound(SoundId.SndCtrlStopSfx);
        PlaySound(SoundId.SndSolvePuzzle);
        Finished = true;
    }

    public override bool MemoryEquals(string binding, int value) => binding == "cfc0bit0"
        ? (session.Memory.ReadField("wTmpcfc0") & 1) == value : throw UnsupportedCommand($"read {binding}");
    public override void SetInputEnabled(bool enabled) => Input.SetEnabled(session.Link, enabled);
    public override void PlaySound(int sound) => session.Sound.PlayNativeSound(sound);
    public override void SetMusic(int music)
    {
        session.Sound.SetNativeActiveMusic(music);
        PlaySound(music);
    }
    public override void OrRoomFlag(int flag) => session.Save.SetRoomFlag(session.Rooms.ActiveGroup, session.RoomId, (byte)flag);
    public override void RunNativeHandler(string handler)
    {
        switch (handler)
        {
            case "incstate": State++; break;
            case "ShakeScreen120": session.Entities.BeginHorizontalScreenShake(120); break;
            default: throw UnsupportedCommand(handler);
        }
    }
    public override void ScriptEnded() { }
}

namespace Oracles;

// jewelHelper.s:$90:$02 creates PART $06 once. The script starts running on the following visit.
internal sealed class SeasonsJewelBridge(SeasonsGameplaySession session, NativeObjectInstruction source,
    OracleRoomData room, LightableTorchState torches, byte[] torch, IReadOnlyList<CutsceneCommand> commands)
    : CutsceneCommandHost, INativeInteractionRoomEntity, IFixedRoomEntity, IRoomEntityLifetime,
    IScreenTransitionPreloadRoomEntity, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    internal const byte SubId = 0x02;
    private const int State = 0x44;
    private NativeInteractionState _slot = null!;
    private CutsceneCommandRunner _script = null!;
    public bool Finished { get; private set; }
    public bool NativeInitializationPending => !Finished && _slot[State] == 0;
    public bool UpdatesDuringDialogue => NativeInitializationPending;
    public bool UpdatesDuringRoomEntityFreeze => NativeInitializationPending;
    public Node2D? PresentationNode => null;
    public void SetTransitionDrawOffset(Vector2 offset) { }

    public void BindNativeInteractionSlot(int slot)
    {
        _slot = new(session.Memory, slot);
        _slot.Clear();
        _slot[0x40] = 1;
        _slot[0x41] = source.Id;
        _slot[0x42] = source.SubId;
        _slot.Position = new(source.X, source.Y);
        _script = new(this, _slot);
    }

    public void ReleaseNativeInteractionSlot()
    {
        if (Finished) return;
        _slot.Clear();
        Finished = true;
    }

    private void Initialize()
    {
        _slot[State] = 1;
        _script.Start(commands);
        if (!RoomFlagSet(torch[0])) session.Entities.TryCreateLightableTorch(torches, torch[1]);
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) Initialize();
        return ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) Initialize();
        else _script.AdvanceFrame();
    }

    public override bool DialogueOpen => session.Dialogue.IsOpen;
    public override bool ScriptExecutionBlocked => DialogueOpen || session.Memory.ReadField("wLinkDeathTrigger") != 0;
    protected override (RoomSession Rooms, RoomEntityManager Entities) ScriptTileRoom => (session.Rooms, session.Entities);
    public override bool RoomFlagSet(int flag) => session.Save.HasRoomFlag(room.Group, room.Id, checked((byte)flag));
    public override void OrRoomFlag(int flag) => session.Save.SetRoomFlag(room.Group, room.Id, checked((byte)flag));
    public override bool MemoryEquals(string binding, int value) =>
        binding == "wNumTorchesLit" ? torches.LitCount == value : throw UnsupportedCommand(binding);
    public override void PlaySound(int sound) => session.Sound.PlayNativeSound(sound);
    public override void ScriptEnded() => ReleaseNativeInteractionSlot();
}

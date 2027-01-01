namespace Oracles;

internal abstract class SeasonsJewelScript(SeasonsGameplaySession session, NativeObjectInstruction source,
    OracleRoomData room, IReadOnlyList<CutsceneCommand> commands)
    : CutsceneCommandHost, INativeInteractionRoomEntity, IFixedRoomEntity, IRoomEntityLifetime,
    IScreenTransitionPreloadRoomEntity, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    protected SeasonsGameplaySession Session => session;
    protected Vector2 Position { get => _slot.Position; set => _slot.Position = value; }
    protected NativeScriptInputControl Input { get; } = new(session.Memory);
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
        _slot.InitializeHeader(source.Id, source.SubId);
        _slot.Position = new(source.X, source.Y);
        _script = new(this, _slot);
    }

    public void ReleaseNativeInteractionSlot()
    {
        if (Finished) return;
        Input.Cancel();
        _script.Clear();
        _slot.Clear();
        Finished = true;
    }

    private void Initialize()
    {
        _slot[State] = 1;
        _script.Start(commands);
        InitializeScript();
    }

    protected abstract void InitializeScript();
    protected void RunScript() => _script.AdvanceFrame();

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
    public override byte ScriptTilePosition => (byte)room.GetPackedPosition(Position);
    public override void PlaySound(int sound) => session.Sound.PlayNativeSound(sound);
    public override void SpawnItem(CutsceneSpawnItemCommand item)
    {
        var treasure = TreasureDatabase.For(room.AssetRoot).GetObject(item.TreasureId, item.Parameter);
        Session.Entities.TryCreateGroundTreasure(GroundTreasureGrantRequest.FromNativeObject(
            room, source.Address, (int)Position.Y, (int)Position.X, treasure, source.Source));
    }

    public override void ScriptEnded() => ReleaseNativeInteractionSlot();
}

namespace Oracles;

// INTERAC $20 runs the selected game's program against its live interaction slot.
internal abstract class DungeonScriptRoomEntity(RoomEntityManager owner, DungeonObjectRecord record,
    IReadOnlyList<CutsceneCommand> commands, LightableTorchState? torches = null)
    : CutsceneCommandHost, INativeInteractionRoomEntity, INativeInteractionCounter2RoomEntity,
    IFixedRoomEntity, IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    private const int Enabled = 0x40, Id = 0x41, SubId = 0x42, State = 0x44, Counter2 = 0x47;
    private const int TriggerScratch1 = 0xcfc1, TriggerScratch2 = 0xcfc2;
    protected RoomEntityManager Owner => owner;
    protected DungeonObjectRecord Record => record;
    protected LightableTorchState? TorchState => torches;
    protected Vector2 ScriptPosition => _state.Position;
    protected int ScriptAngle => _state[0x49];
    protected int ScriptDirection => _state[0x48];
    internal int Counter2Alias => _state[Counter2];
    private NativeInteractionState _state = null!;
    private CutsceneCommandRunner _script = null!;
    public bool Finished { get; private set; }
    public bool NativeInitializationPending => !Finished && _state[State] == 0;
    public bool UpdatesDuringDialogue => NativeInitializationPending;
    public bool UpdatesDuringRoomEntityFreeze => NativeInitializationPending || (_state[Enabled] & 0x80) != 0;
    public Node2D? PresentationNode => null;
    public override bool ScriptExecutionBlocked => DialogueOpen || owner.RuntimeState.ReadField("wLinkDeathTrigger") != 0;
    public override bool DialogueOpen => owner.IsScriptTextActive();
    public void SetTransitionDrawOffset(Vector2 offset) { }

    public void BindNativeInteractionSlot(int slot)
    {
        _state = new(owner.RuntimeState, slot);
        _state.Clear();
        _state[Enabled] = 1;
        _state[Id] = record.Id;
        _state[SubId] = record.SubId;
        _state.Position = record.Position;
        _script = new(this, _state);
    }

    public void WriteCounter2Alias(int value)
    {
        // interactionSetScript clears any alias inherited before allocation.
        if (_state is not null) _state[Counter2] = value;
    }

    public void ReleaseNativeInteractionSlot()
    {
        // interactionDelete clears the page immediately. A later interaction can
        // reuse it before the manager retires this controller at the end of the pass.
        if (Finished) return;
        if (_state is not null && owner.InteractionSlots.IndexOf(this) >= 0) _state.Clear();
        Finished = true;
    }

    private void Advance()
    {
        if (owner.IsOutgoingEntity(this)) { ReleaseNativeInteractionSlot(); return; }
        bool first = NativeInitializationPending;
        if (first)
        {
            _state[State] = 1;
            owner.RuntimeState.SetWramByte(TriggerScratch1, 0);
            owner.RuntimeState.SetWramByte(TriggerScratch2, 0);
            _script.Start(commands);
        }
        if (ScriptExecutionBlocked) return;
        if (_state[Counter2] != 0) { _state[Counter2]--; return; }
        _script.AdvanceFrame();
        // dungeonScript.s: state0 tail-calls the interpreter. State1 handles deletion.
        if (!first && !_script.Active) ReleaseNativeInteractionSlot();
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) Advance();
        return ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Advance();
    public override bool HasActorBinding(CutsceneActorId actor) => actor.Value == "DungeonScript";
    private OracleSaveData Save => owner.SaveData ??
        throw new InvalidOperationException($"{record.Source}: INTERAC $20 requires the room flag owner.");
    public override bool RoomFlagSet(int flag) => Save.HasRoomFlag(record.Group, record.Room, checked((byte)flag));
    public override void OrRoomFlag(int flag) => Save.SetRoomFlag(record.Group, record.Room, checked((byte)flag));
    public override void PlaySound(int sound) => owner.OnSoundRequested(sound);
    public override bool GateOpen(string gate) => gate == "NoEnemies" ? owner.RoomEnemyCount == 0 : throw UnsupportedCommand(gate);
    public override byte ReadWramByte(ushort address) => owner.RuntimeState.ReadWramByte(address);
    public override bool MemoryEquals(string binding, int value) =>
        binding == "wNumTorchesLit" && torches is not null ? torches.LitCount == value : base.MemoryEquals(binding, value);


    public override void WriteMemory(string binding, int value)
    {
        if (binding != "wDisableLinkCollisionsAndMenu" || value != 0) throw UnsupportedCommand(binding);
        owner.EnableLinkCollisionsAndMenu();
    }

    protected void SetAlwaysUpdate() => _state[Enabled] |= 0x80;

    public override byte ScriptTilePosition => checked((byte)((int)ScriptPosition.Y & 0xf0 | (int)ScriptPosition.X >> 4));

    public override void SetActorCoordinates(string actor, int y, int x)
    {
        if (actor != "DungeonScript") throw UnsupportedCommand(actor);
        _state.Position = new(x, y);
    }

    public override void WriteObjectByte(string actor, int address, int value)
    {
        if (actor != "DungeonScript" || address is not (0x48 or 0x49)) throw UnsupportedCommand(actor);
        _state[address] = checked((byte)value);
    }

    protected void SetScriptDirection(int value) => _state[0x48] = checked((byte)value);
    protected void SetScriptAngle(int value) => _state[0x49] = checked((byte)value);

    public override void RunNativeHandler(string handler)
    {
        switch (handler)
        {
            case "CreatePuff": owner.TryCreatePuzzlePuff(_state.Position); break;
            case "MakeTorchesLightable":
                owner.TryCreateLightableTorchScanner(torches ?? throw UnsupportedCommand(handler));
                break;
            case "SpawnMinibossPortal": owner.TryCreateMinibossPortal(); break;
            case "SpawnHeartContainer":
                owner.TryCreateGroundTreasure(new(record.Group, record.Room, record.Order,
                    (int)ScriptPosition.Y, (int)ScriptPosition.X, "TREASURE_OBJECT_HEART_CONTAINER_00", record.Source)
                {
                    SpawnMode = TreasureSpawnMode.Puff, GrabMode = TreasureGrabMode.TwoHands,
                    SpawnDelayFrames = DungeonRewardDatabase.For(owner.AssetRoot).TreasurePuffWait,
                    ExpectedTreasureId = TreasureId.HeartContainer, ExpectedSubId = 0
                });
                break;
            default: throw UnsupportedCommand(handler);
        }
    }

    public override void ScriptEnded() { }
}

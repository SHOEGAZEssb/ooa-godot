namespace Oracles;

// INTERAC $20. The pointer table selects a program. Only the native helper
// calls and the bindings to room state belong to this interaction.
internal sealed class SeasonsDungeonScriptRoomEntity(RoomEntityManager owner, RoomSession rooms,
    NativeObjectInstruction source, OracleRoomData room, SeasonsDungeonScriptDispatch scripts,
    SeasonsDungeonScriptDispatch.Entry entry, CommonRoomEntityFactory common, LightableTorchState torches)
    : CutsceneCommandHost, INativeInteractionRoomEntity, INativeInteractionCounter2RoomEntity,
    IFixedRoomEntity, IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    private const int State = 0x44, Counter2 = 0x47;
    private const byte Floor = 0xa0, Upstairs = 0x44, Downstairs = 0x45, EssenceDoorPosition = 0x07;
    private NativeInteractionState _state = null!;
    private CutsceneCommandRunner _script = null!;
    public bool Finished { get; private set; }
    public bool NativeInitializationPending => !Finished && _state[State] == 0;
    public bool UpdatesDuringDialogue => NativeInitializationPending;
    public bool UpdatesDuringRoomEntityFreeze => NativeInitializationPending;
    public Node2D? PresentationNode => null;
    public override bool ScriptExecutionBlocked => DialogueOpen || owner.RuntimeState.ReadField("wLinkDeathTrigger") != 0;
    public override bool DialogueOpen => owner.IsScriptTextActive();
    public void SetTransitionDrawOffset(Vector2 offset) { }

    public void BindNativeInteractionSlot(int slot)
    {
        _state = new(owner.RuntimeState, slot);
        _state.Clear();
        _state[0x40] = 1;
        _state[0x41] = source.Id;
        _state[0x42] = source.SubId;
        _state.Position = new(source.X, source.Y);
        _script = new(this, _state);
    }

    public void WriteCounter2Alias(int value)
    {
        // interactionSetScript clears any alias inherited before allocation.
        if (_state is not null) _state[Counter2] = value;
    }

    private void Advance()
    {
        if (owner.IsOutgoingEntity(this)) { Finished = true; return; }
        bool first = NativeInitializationPending;
        if (first)
        {
            _state[State] = 1;
            owner.RuntimeState.SetWramByte(0xcfc1, 0);
            owner.RuntimeState.SetWramByte(0xcfc2, 0);
            _script.Start(scripts.Commands(entry));
        }
        if (ScriptExecutionBlocked) return;
        if (_state[Counter2] != 0) { _state[Counter2]--; return; }
        _script.AdvanceFrame();
        // dungeonScript.s: state0 tail-calls the interpreter. State1 handles deletion.
        Finished = !first && !_script.Active;
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) Advance();
        return ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Advance();
    public override bool HasActorBinding(CutsceneActorId actor) => actor.Value == "DungeonScript";
    public override bool RoomFlagSet(int flag) => rooms.SaveData.HasRoomFlag(room.Group, room.Id, checked((byte)flag));
    public override void OrRoomFlag(int flag) => rooms.SaveData.SetRoomFlag(room.Group, room.Id, checked((byte)flag));
    public override void PlaySound(int sound) => owner.OnSoundRequested(sound);
    public override bool GateOpen(string gate) => gate == "NoEnemies" ? owner.RoomEnemyCount == 0 : throw UnsupportedCommand(gate);
    public override bool MemoryEquals(string binding, int value) =>
        binding == "wActiveTriggers" ? owner.ActiveTriggers == value : throw UnsupportedCommand(binding);

    public override void WriteMemory(string binding, int value)
    {
        switch (binding)
        {
            case "PitSpreaderStart": owner.RuntimeState.SetWramByte(HallwayFloorTrap.StartSignal, checked((byte)value)); break;
            case "wDisableLinkCollisionsAndMenu" when value == 0: owner.EnableLinkCollisionsAndMenu(); break;
            default: throw UnsupportedCommand(binding);
        }
    }

    public override void SetActorCoordinates(string actor, int y, int x)
    {
        if (actor != "DungeonScript") throw UnsupportedCommand(actor);
        _state.Position = new(x, y);
    }

    public override void RunNativeHandler(string handler)
    {
        switch (handler)
        {
            case "CreatePuff": owner.TryCreatePuzzlePuff(_state.Position); break;
            case "WriteFloor": SetTileHere(Floor); break;
            case "WriteUpstairs": SetTileHere(Upstairs); break;
            case "WriteDownstairs": SetTileHere(Downstairs); break;
            case "SpawnMinibossPortal": owner.TryCreateMinibossPortal(); break;
            case "SpawnHeartContainer":
                owner.TryCreateGroundTreasure(common.HeartContainer(source, room, (Vector2I)_state.Position));
                break;
            case "D3spawnPitSpreader":
                if (owner.PartSlotAvailable) owner.AddEntity(new HallwayFloorTrap(owner, rooms, room));
                break;
            case "D3StatuePuzzleCheck":
                owner.WriteActiveTriggers(0);
                foreach (var (position, tile) in scripts.Statues)
                    if (room.GetPackedStorageMetatile(position) != tile) return;
                owner.WriteActiveTriggers(1);
                break;
            case "D3openEssenceDoorIfBossBeat_body":
                if (rooms.SaveData.HasRoomFlag(room.Group, MothulaCharacter.BossRoom, OracleSaveData.RoomFlag80)
                    && owner.InteractionSlotAvailable)
                {
                    var door = source with { Id = InteractionId.DoorController, SubId = 0, Y = EssenceDoorPosition, X = 0 };
                    owner.AddEntity(common.TryCreateStreamInteraction(door, room, default, torches)
                        ?? throw UnsupportedCommand(handler));
                }
                break;
            default: throw UnsupportedCommand(handler);
        }
    }

    private void SetTileHere(byte tile) => common.SetPuzzleTile(room, (byte)room.GetPackedPosition(_state.Position), tile);
    public override void ScriptEnded() { }
}

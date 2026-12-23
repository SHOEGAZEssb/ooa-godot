namespace Oracles;

// miscellaneous1.s: Ages interaction6b_subid0f and Seasons natzuSwitch.
internal sealed class OverworldSwitchBridge(DungeonMechanicDatabaseRecord placement, OracleSaveData save,
    OracleRuntimeState memory, SimpleScriptRunner script) : INativeInteractionRoomEntity,
    IFixedRoomEntity, IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity
{
    internal const int Nuun = 0x0f, Natzu = 0x11;
    internal const int SwitchMask = 0x01;
    private const int Enabled = 0x40, Id = 0x41, SubId = 0x42, State = 0x44, Counter1 = 0x46;
    private const int Watching = 1, Building = 2;
    private const byte BridgeLock = 0x81;
    private readonly NativeScriptInputControl _input = new(memory);
    private NativeInteractionState _slot = null!;
    public bool Finished { get; private set; }
    public bool NativeInitializationPending => !Finished && _slot[State] == 0;
    public Node2D? PresentationNode => null;
    public void SetTransitionDrawOffset(Vector2 offset) { }

    public void BindNativeInteractionSlot(int slot)
    {
        _slot = new(memory, slot);
        _slot.Clear();
        _slot[Enabled] = 1;
        _slot[Id] = placement.Id;
        _slot[SubId] = placement.SubId;
        _slot.Position = OracleRoomData.MetatileCenter(placement.PackedPosition);
    }

    public void ReleaseNativeInteractionSlot()
    {
        _input.Cancel();
        _slot.Clear();
    }

    private void Initialize(ICollection<RoomEntitySpawn> spawns)
    {
        _slot[State] = Watching;
        Finished = (placement.SubId == Natzu && save.ReadField("wAnimalCompanion") == SpecialObjectId.Dimitri) ||
            save.HasRoomFlag(placement.Group, placement.Room, OracleSaveData.RoomFlag40);
        // a full part pool loses this single attempt but leaves the watcher alive.
        if (!Finished)
            spawns.Add(new DungeonSwitchSpawn(placement with { Id = PartId.Switch, SubId = placement.Parameter }));
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) Initialize(spawns);
        return ScreenTransitionPresentation.Hidden;
    }

    private void SetLocks(byte value)
    {
        _input.SetMenuDisabled(value);
        _input.SetDisabledObjects(value);
        _input.SetScreenTransitionsDisabled(value);
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        switch (_slot[State])
        {
            case 0:
                Initialize(spawns);
                return;
            case Watching:
                if (memory.ReadField("wSwitchState") == 0) return;
                SetLocks(BridgeLock);
                save.SetRoomFlag(placement.Group, placement.Room, OracleSaveData.RoomFlag40);
                _slot[State] = Building;
                return;
            case Building:
                // Nuun returns after every decrement. Natzu resumes on the zero update.
                if (_slot[Counter1] != 0 && (--_slot[Counter1] != 0 || placement.SubId == Nuun)) return;
                Finished = script.Advance(out int delay);
                _slot[Counter1] = delay;
                if (Finished) SetLocks(0);
                return;
            default:
                throw new NotSupportedException($"INTERAC $6b:${placement.SubId:x2} bridge state ${_slot[State]:x2}.");
        }
    }
}

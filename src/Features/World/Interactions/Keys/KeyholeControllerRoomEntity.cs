
namespace Oracles;

// miscPuzzles_subid11/12/13 and interactiondc_subid01 retain their slot after scriptend (the
// caller ignores interactionRunScript's carry). Script/modal state belongs
// to the room event; this entity owns only source initialization and lifetime.
internal sealed class KeyholeControllerRoomEntity : IRoomEntity,
    IFixedRoomEntity, IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
    IAlwaysUpdateDuringScreenTransitionRoomEntity
{
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    private readonly KeyholeControllerRecord _record;
    private readonly OracleSaveData _save;
    private readonly RoomSession? _rooms;
    private Action? _advanceScript;
    internal KeyholeControllerRecord Record => _record;
    internal bool Initialized { get; private set; }
    public bool Finished { get; private set; }
    public Node2D? PresentationNode => null;
    public void SetTransitionDrawOffset(Vector2 offset) { }

    internal KeyholeControllerRoomEntity(KeyholeControllerRecord record, OracleSaveData save, RoomSession? rooms)
    {
        _record = record;
        _save = save;
        _rooms = rooms;
    }

    // A placed keyhole script owns the original physical interaction visit.
    // Children in higher slots initialize this update; earlier slots wait.
    internal void BindScript(Action advance)
    {
        if (_advanceScript is not null || !Initialized || Finished)
            throw new InvalidOperationException("Keyhole script requires its initialized physical controller.");
        _advanceScript = advance;
    }

    internal void UnbindScript() => _advanceScript = null;

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!Initialized) Initialize();
        else _advanceScript?.Invoke();
    }

    public void UpdateDuringScreenTransition(RoomEntityFrame frame)
    {
        // only miscPuzzles_subid11 tests returnIfScrollMode01Unset before
        // state0. Other handlers admit pending enabled$02 objects too.
        if (_record.Id == 0x90 && _record.SubId == 0x11 || Initialized || Finished) return;
        if (_rooms is null)
            throw new InvalidOperationException($"{_record.Source}: scrolling keyhole initialization requires active room identity.");
        Initialize();
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        // $11's returnIfScrollMode01Unset defers state0 until ordinary room
        // updates resume; $12/$13 initialize during destination preload.
        if (_record.Id != 0x90 || _record.SubId != 0x11) Initialize();
        return ScreenTransitionPresentation.Hidden;
    }

    private void Initialize()
    {
        if (Initialized || Finished) return;
        // miscPuzzles_subid11 runs returnIfScrollMode01Unset before
        // getThisRoomFlags, including the column-reveal main object pass.
        if (_record.Id == 0x90 && _record.SubId == 0x11 &&
            ((_rooms ?? throw new InvalidOperationException("Crown keyhole needs live room state."))
                .RuntimeState.ReadField("wScrollMode") & 1) == 0) return;
        // bank0.getThisRoomFlags samples wActiveGroup/wActiveRoom, which
        // already identify the destination when outgoing state0 runs.
        if (_save.HasRoomFlag(_rooms?.ActiveGroup ?? _record.Group,
            _rooms?.CurrentRoom.Id ?? _record.Room, OracleSaveData.RoomFlag80))
            Finished = true;
        else
            Initialized = true;
    }
}

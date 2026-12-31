
namespace Oracles;

// INTERAC $24:$x0/$x1 never leaves state0; enabled bit 1 deletes before writing.
internal sealed partial class SwitchTriggerTranslatorRoomEntity : Node2D,
    IRoomEntity, IFixedRoomEntity, IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
    IAlwaysUpdateDuringScreenTransitionRoomEntity
{
    private readonly DungeonObjectRecord _record;
    private readonly OracleRuntimeState _runtime;
    private readonly Action<int, bool> _setTrigger;
    private readonly Func<IRoomEntity, bool> _isOutgoing;

    public SwitchTriggerTranslatorRoomEntity(DungeonObjectRecord record, OracleRuntimeState runtime,
        Action<int, bool> setTrigger, Func<IRoomEntity, bool> isOutgoing)
    {
        _record = record;
        _runtime = runtime;
        _setTrigger = setTrigger;
        _isOutgoing = isOutgoing;
        Visible = false;
    }

    internal int NativeSubId => _record.SubId;
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    public Node2D Node => this;
    public bool Finished { get; private set; }
    public bool UpdatesDuringDialogue => true;
    public bool UpdatesDuringRoomEntityFreeze => true;
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Dispatch();
    public void UpdateDuringScreenTransition(RoomEntityFrame frame) => Dispatch();
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    { Dispatch(); return ScreenTransitionPresentation.Hidden; }
    public void SetTransitionDrawOffset(Vector2 offset) { }
    private void Dispatch()
    {
        if (Finished) return;
        if (_isOutgoing(this)) { Finished = true; return; }
        int bit = (_record.SubId >> 4) & 7;
        string symbol = (_record.SubId & 15) switch {
            0 => "wToggleBlocksState",
            1 => "wSwitchState",
            _ => throw new InvalidOperationException($"{_record.Source}: unsupported translator $24:${_record.SubId:x2}.") };
        _setTrigger(bit, (_runtime.ReadField(symbol) & (1 << bit)) != 0);
    }
}

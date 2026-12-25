namespace Oracles;

// The placed $dc:$02 owns its physical slot. The existing collapse event
// handles tile changes, Bracelet control and the subsequent cutscene.
internal sealed class WingDungeonCollapseRoomEntity(
    WingDungeonCollapseRecord record, RoomEntityManager owner, OracleSaveData save,
    Func<WingDungeonCollapseEvent?> eventSource)
    : RoomEntityAdapter<Node2D>(new Node2D { Name = "WingDungeonCollapseTrigger", Visible = false },
        static _ => { }, NativeObjectPool.Interaction),
        INativeInteractionRoomEntity, IFixedRoomEntity, IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity
{
    private NativeInteractionState _state = null!;

    public bool Finished { get; private set; }
    public bool NativeInitializationPending => !Finished && _state[0x44] == 0;

    public void BindNativeInteractionSlot(int slot)
    {
        _state = new(owner.RuntimeState, slot);
        _state.Clear();
        _state[0x40] = 1;
        _state[0x41] = record.InteractionId;
        _state[0x42] = record.SubId;
        _state.Position = new(record.X, record.Y);
    }

    public void ReleaseNativeInteractionSlot() => _state.Clear();

    internal void ArmGate()
    {
        if (!Finished && _state[0x44] == 0)
            owner.RuntimeState.SetWramByte(AgesWramAddress.wDiggingUpEnemiesForbidden, _state.Page);
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Dispatch();

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Dispatch();
        return ScreenTransitionPresentation.Hidden;
    }

    private void Dispatch()
    {
        if (Finished) return;
        if (_state[0x44] == 0)
        {
            // interactionDeleteAndRetIfEnabled02 and the persistent room flag
            // precede the gate and tile check.
            if (owner.IsOutgoingEntity(this) || save.HasRoomFlag(record.Group, record.Room, record.RoomFlag))
            {
                Finished = true;
                return;
            }
            ArmGate();
            eventSource()?.ObserveTriggerTile();
        }

        // The state machine already owns these counters and transitions;
        // publish its current state in the original interaction slot.
        if (eventSource() is not { } collapse) return;
        if (_state[0x44] == 1) collapse.TryBeginPickup();
        else if (_state[0x44] == 2) collapse.AdvancePlacedInteraction();
        switch (collapse.Stage)
        {
            case WingDungeonCollapseStage.AwaitingPickup:
                _state[0x44] = 1;
                break;
            case WingDungeonCollapseStage.PickupWait:
                _state[0x44] = 2;
                _state[0x45] = 0;
                _state[0x46] = collapse.Counter;
                break;
            case WingDungeonCollapseStage.PreCollapseShake:
                _state[0x44] = 2;
                _state[0x45] = 1;
                _state[0x46] = collapse.Counter;
                break;
            case >= WingDungeonCollapseStage.CollapseStart:
                Finished = true;
                break;
        }
    }
}

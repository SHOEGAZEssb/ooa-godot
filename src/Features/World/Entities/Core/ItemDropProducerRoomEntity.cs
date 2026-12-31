
namespace Oracles;

internal sealed class ItemDropProducerRoomEntity(
    ItemDropProducer producer,
    int killableEnemyIndex,
    OracleRuntimeState memory)
    : RoomEntityAdapter<ItemDropProducer>(producer, static _ => { }, NativeObjectPool.Enemy),
        IFixedRoomEntity, IRoomEntityLifetime, IRoomEnemyOutcomeSource,
        IScreenTransitionPreloadRoomEntity, IUpdatesDuringDialogueRoomEntity,
        IUpdatesDuringRoomEntityFreeze, INativeEnemyCounter1RoomEntity, INativeEnemySlotRoomEntity
{
    private bool _outcomeTaken;
    private int _slotAddress;

    public void BindEnemySlot(int slot, Func<int, IRoomEntity?> resolve)
    {
        _slotAddress = 0xd080 + slot * 0x100;
        // objectLoading.s publishes the checked placement index in enabled's
        // high nibble; the low lifecycle bits are changed by room scrolling.
        memory.SetWramByte(_slotAddress, (byte)(1 | (killableEnemyIndex << 4)));
    }

    public void ReleaseEnemySlot()
    {
        if (_slotAddress == 0) return;
        for (int offset = 0; offset < 0x40; offset++)
            memory.SetWramByte(_slotAddress + offset, 0);
        _slotAddress = 0;
    }

    public bool Finished => Entity.Finished;
    public bool UpdatesDuringDialogue => !Entity.Initialized;
    public bool UpdatesDuringRoomEntityFreeze => !Entity.Initialized;
    public int Counter1 { get => Entity.Counter1; set => Entity.Counter1 = value; }
    public bool RetainsCounter1AfterDeletion => false;

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns)
    {
        Entity.UpdateFrame();
        // enemyCode59 deletes its own page after successful child admission
        // or a failed availability gate, before later handlers may reuse it.
        if (Entity.Finished) ReleaseEnemySlot();
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(
        ICollection<RoomEntitySpawn> spawns) =>
        Entity.PrepareForScreenTransition();

    public bool TryTakeEnemyOutcome(out RoomEnemyOutcome outcome)
    {
        if (!Finished || !Entity.SpawnedDrop || _outcomeTaken)
        {
            outcome = default;
            return false;
        }

        _outcomeTaken = true;
        outcome = RoomEnemyOutcome.PlacementConsumed(killableEnemyIndex);
        return true;
    }
}

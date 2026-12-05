namespace Oracles;

internal sealed class NativeCategoryProbe(NativeObjectPool pool, Action? update = null, Node2D? presenter = null)
    : IRoomEntity, IFixedRoomEntity, INativePartSlotRoomEntity, INativeInteractionCounter2RoomEntity
{
    public NativeObjectPool NativePool => pool;
    internal int PartSlot { get; private set; } = -1;
    internal int Counter2 { get; private set; }
    public void WriteCounter2Alias(int value) => Counter2 = value;
    public void BindPartSlot(int slot)
    {
        if (PartSlot >= 0) throw new InvalidOperationException("A PART slot was published twice.");
        PartSlot = slot;
    }
    public Node2D? PresentationNode => presenter;
    public void SetTransitionDrawOffset(Vector2 offset) { }
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => update?.Invoke();
}

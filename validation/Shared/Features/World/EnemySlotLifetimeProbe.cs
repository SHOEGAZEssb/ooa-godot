namespace Oracles;

internal sealed class EnemySlotLifetimeProbe : IRoomEntity, IRoomEntityLifetime,
    INativeEnemyCounter1RoomEntity, INativeEnemySlotRoomEntity
{
    public Node2D? PresentationNode => null;
    public bool Finished { get; set; }
    public int Counter1 { get; set; }
    public bool RetainsCounter1AfterDeletion { get; set; }
    internal int Slot { get; private set; } = -1;
    internal Action? Releasing { get; set; }
    public void SetTransitionDrawOffset(Vector2 offset) { }
    public void BindEnemySlot(int slot, Func<int,IRoomEntity?> resolve) => Slot = slot;
    public void ReleaseEnemySlot() { Releasing?.Invoke(); Slot = -1; }
}

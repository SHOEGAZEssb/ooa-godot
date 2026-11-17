namespace Oracles;

internal sealed class NativeCategoryProbe(NativeObjectPool pool, Action? update = null, Node2D? presenter = null)
    : IRoomEntity, IFixedRoomEntity
{
    public NativeObjectPool NativePool => pool;
    public Node2D? PresentationNode => presenter;
    public void SetTransitionDrawOffset(Vector2 offset) { }
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => update?.Invoke();
}

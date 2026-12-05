
namespace Oracles;

internal sealed class SeedTreeControllerRoomEntity(
    SeedTreeController controller, Action<SeedTreeController, int> initialize)
    : RoomEntityAdapter<SeedTreeController>(
        controller, controller.SetTransitionDrawOffset, NativeObjectPool.Enemy),
        IFixedRoomEntity, IRoomEntityLifetime, INativeEnemySlotRoomEntity,
        IScreenTransitionPreloadRoomEntity
{
    public bool Finished => Entity.Finished;
    private int _slot = -1;
    private bool _initialized;
    public void BindEnemySlot(int slot, Func<int, IRoomEntity?> resolve) => _slot = slot;

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (_initialized) Entity.UpdateFrame();
        else Initialize();
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(
        ICollection<RoomEntitySpawn> spawns)
    {
        if (!_initialized) Initialize();
        return ScreenTransitionPresentation.Hidden;
    }

    private void Initialize()
    {
        _initialized = true;
        initialize(Entity, _slot);
    }
}

internal sealed class SeedOnTreeRoomEntity(SeedOnTree seed)
    : RoomEntityAdapter<SeedOnTree>(
        seed, seed.SetTransitionDrawOffset, NativeObjectPool.Part),
        IFixedRoomEntity, IRoomEntityLifetime,
        ILinkSwordCollectibleRoomEntity
{
    public bool Finished => Entity.Finished;

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame(frame.Player);

    public bool TryCollectWithSword(Godot.Rect2 hitbox) =>
        Entity.TryCollectWithSword(hitbox);

}

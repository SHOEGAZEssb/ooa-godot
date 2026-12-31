
namespace Oracles;

internal sealed class SeedTreeControllerRoomEntity(
    SeedTreeController controller, int subId, Action<SeedTreeController, int> initialize)
    : RoomEntityAdapter<SeedTreeController>(
        controller, controller.SetTransitionDrawOffset, NativeObjectPool.Enemy),
        IFixedRoomEntity, IRoomEntityLifetime, INativeEnemySlotRoomEntity,
        IScreenTransitionPreloadRoomEntity, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    public bool Finished => Entity.Finished;
    internal int NativeSubId => subId;
    internal int NativeState => _initialized ? 1 : 0;
    private int _slot = -1;
    private bool _initialized;
    // bank0._updateEnemiesIfStateIsZero admits the tree during the destination fade.
    public bool UpdatesDuringDialogue => !_initialized;
    public bool UpdatesDuringRoomEntityFreeze => !_initialized;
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
        ILinkSwordCollectibleRoomEntity, IPostObjectMeleeCollisionRoomEntity, IObjectCollisionHeightRoomEntity,
        IScreenTransitionPreloadRoomEntity, INativeObjectGraphicsInitialization
{
    public bool MeleeReportsContact => false;
    public int CollisionZ => Entity.CollisionZ;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => !Entity.NativeInitialized
        ? PartGraphicsHeaders.For(Entity.AssetRoot).Get(PartId.SeedOnTree) : null;
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Entity.AdmitNativeStateZero();
        return ScreenTransitionPresentation.Visible;
    }
    public bool Finished => Entity.Finished;

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame(frame.Player);

    public bool TryCollectWithSword(Godot.Rect2 hitbox) =>
        Entity.TryCollectWithSword(hitbox);

}

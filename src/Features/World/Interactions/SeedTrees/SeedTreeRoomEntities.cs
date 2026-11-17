
namespace Oracles;

internal sealed class SeedTreeControllerRoomEntity(
    SeedTreeController controller)
    : RoomEntityAdapter<SeedTreeController>(
        controller, controller.SetTransitionDrawOffset, NativeObjectPool.None),
        IFixedRoomEntity, IRoomEntityLifetime,
        IScreenTransitionPreloadRoomEntity
{
    public bool Finished => Entity.Finished;

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame();

    public ScreenTransitionPresentation PrepareForScreenTransition(
        ICollection<RoomEntitySpawn> spawns) =>
        ScreenTransitionPresentation.Hidden;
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

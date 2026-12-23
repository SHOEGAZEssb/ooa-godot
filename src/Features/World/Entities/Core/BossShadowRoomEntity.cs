
namespace Oracles;

internal sealed class BossShadowRoomEntity(BossShadowEffect shadow)
    : RoomEntityAdapter<BossShadowEffect>(shadow, shadow.SetTransitionDrawOffset, NativeObjectPool.Part),
        IFixedRoomEntity, IRoomEntityLifetime, INativeObjectGraphicsInitialization
{
    public bool Finished => Entity.Finished;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => Entity.InitializationPending
        ? PartGraphicsHeaders.For(AssetRoot).Get(PartId.Shadow) : null;
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame();
}

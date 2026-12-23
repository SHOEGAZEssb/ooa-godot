
namespace Oracles;

internal sealed class EnemyArrowRoomEntity(EnemyArrowProjectile arrow)
    : PostObjectHostileProjectileRoomEntity<EnemyArrowProjectile>(arrow, PartId.EnemyArrow),
        IScreenTransitionPreloadRoomEntity, INativeObjectGraphicsInitialization
{
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => ((IHostileProjectile)Entity).InitializationPending
        ? PartGraphicsHeaders.For(AssetRoot).Get(PartId.EnemyArrow) : null;
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Entity.InitializeFlight();
        return ScreenTransitionPresentation.Visible;
    }
}

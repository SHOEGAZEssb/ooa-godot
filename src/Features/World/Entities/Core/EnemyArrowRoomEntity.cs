
namespace Oracles;

internal sealed class EnemyArrowRoomEntity(EnemyArrowProjectile arrow)
    : HostileProjectileRoomEntity<EnemyArrowProjectile>(arrow), IPostObjectLinkContactRoomEntity,
        IScreenTransitionPreloadRoomEntity, INativeObjectGraphicsInitialization
{
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => ((IHostileProjectile)Entity).InitializationPending
        ? PartGraphicsHeaders.For(AssetRoot).Get(PartId.EnemyArrow) : null;
    public void HandleLinkContact(Player player) => ((ILinkContactEntity)Entity).HandleLinkContact(player);
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Entity.InitializeFlight();
        return ScreenTransitionPresentation.Visible;
    }
}

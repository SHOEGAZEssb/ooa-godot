
namespace Oracles;

internal sealed class BabyCuccoRoomEntity(BabyCuccoCharacter cucco)
    : RoomEntityAdapter<BabyCuccoCharacter>(
        cucco, cucco.SetTransitionDrawOffset, NativeObjectPool.Enemy),
        IFixedRoomEntity, IBraceletInteractableRoomEntity,
        IRoomEntityLifetime, IRoomEnemyCounterEntity, INativeObjectGraphicsInitialization, IScreenTransitionPreloadRoomEntity
{
    public bool Finished => Entity.IsDead;
    public bool CountsAsEnemy => !Finished;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => Entity.InitializationPending
        ? EnemyDefinitionDatabase.For(AssetRoot).GraphicsHeader(EnemyId.BabyCucco) : null;

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Entity.InitializeStateZero();
        return ScreenTransitionPresentation.Visible;
    }

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame(frame.Player, spawns);

    public bool TryUseBracelet(Player player, Vector2I releaseDirection) =>
        Entity.TryUseBracelet(player, releaseDirection);
}

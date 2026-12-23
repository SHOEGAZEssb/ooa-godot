namespace Oracles;

internal sealed class ButterflyRoomEntity(ButterflyCharacter actor, RoomEntityManager owner, int flags)
    : RoomEntityAdapter<ButterflyCharacter>(actor, actor.SetTransitionDrawOffset, NativeObjectPool.Enemy),
        IFixedRoomEntity, IRoomEntityLifetime, IRoomEnemyCounterEntity, IScreenTransitionPreloadRoomEntity, INativeObjectGraphicsInitialization
{
    public bool Finished => Entity.IsDead;
    bool INativeObjectGraphicsInitialization.GraphicsOnlyOnRoomArrival => false;
    byte? INativeObjectGraphicsInitialization.PendingGraphicsHeader => Entity.InitializationPending
        ? EnemyDefinitionDatabase.For(AssetRoot).GraphicsHeader(EnemyId.Butterfly) : null;
    public bool CountsAsEnemy => !Finished && (flags & EnemyCombatSourceDescriptor.Uncounted) == 0;

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.InitializationPending) InitializeState();
        else Entity.UpdateFlight();
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.InitializationPending) InitializeState();
        return Finished ? ScreenTransitionPresentation.Hidden : ScreenTransitionPresentation.Visible;
    }

    private void InitializeState()
    {
        Entity.InitializeState(owner.RuntimeState);
        // enemyCode37 uses plain enemyDelete, leaving wNumEnemies unchanged.
        if (Finished) owner.RetainPlacementCount(flags);
    }
}

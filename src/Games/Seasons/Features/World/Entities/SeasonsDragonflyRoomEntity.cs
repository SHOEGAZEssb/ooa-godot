namespace Oracles;

internal sealed class SeasonsDragonflyRoomEntity(DragonflyCharacter actor, RoomEntityManager owner, int flags)
    : RoomEntityAdapter<DragonflyCharacter>(actor, actor.SetTransitionDrawOffset, NativeObjectPool.Enemy),
        IFixedRoomEntity, IRoomEntityLifetime, IRoomEnemyCounterEntity, IScreenTransitionPreloadRoomEntity,
        INativeEnemyCounter1RoomEntity
{
    private const int Autumn = 0x02; // constants/seasons/seasons.s: SEASON_AUTUMN
    public bool Finished => Entity.IsDead;
    public bool CountsAsEnemy => !Finished && (flags & EnemyCombatSourceDescriptor.Uncounted) == 0;
    public int Counter1 { get => Entity.Counter; set => Entity.Counter = value; }
    public bool RetainsCounter1AfterDeletion => false;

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
        Entity.InitializeState(owner.RuntimeState.ReadField("wRoomStateModifier") == Autumn);
        // dragonfly_state0 jumps to enemyDelete without decrementing wNumEnemies.
        if (Finished) owner.RetainPlacementCount(flags);
    }
}

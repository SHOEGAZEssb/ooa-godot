namespace Oracles;

internal sealed class SeasonsDragonflyRoomEntity(DragonflyCharacter actor, RoomEntityManager owner, int flags)
    : RoomEntityAdapter<DragonflyCharacter>(actor, actor.SetTransitionDrawOffset, NativeObjectPool.Enemy),
        IFixedRoomEntity, IRoomEntityLifetime, IRoomEnemyCounterEntity, IScreenTransitionPreloadRoomEntity,
        INativeEnemyCounter1RoomEntity, INativeObjectGraphicsInitialization
{
    private const int Autumn = 0x02; // constants/seasons/seasons.s: SEASON_AUTUMN
    // enemyStandardUpdate loads graphics before dragonfly_state0 tests the season.
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => Entity.InitializationPending
        ? EnemyDefinitionDatabase.For(owner.AssetRoot).GraphicsHeader(0x53) : null;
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

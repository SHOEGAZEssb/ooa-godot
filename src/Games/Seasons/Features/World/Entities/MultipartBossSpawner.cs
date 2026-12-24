namespace Oracles;

// ENEMY $73:00 and $7b:00 retain their counted slot until every child fits.
// enemyDelete then transfers the room contribution to the encounter owner.
internal sealed partial class MultipartBossSpawner(RoomEntityManager world, EnemyCombatSourceDescriptor source,
    int requiredSlots, Action allocate) : Node2D, IRoomEntity, IFixedRoomEntity, IRoomEntityLifetime,
    IRoomEnemyCounterEntity, IScreenTransitionPreloadRoomEntity, INativeObjectGraphicsInitialization, ITasEnemySlotIdentity
{
    private bool _initialized;
    public Node2D Node => this;
    public bool Finished { get; private set; }
    public bool CountsAsEnemy => !Finished && source.CountsAsEnemy;
    public NativeObjectPool NativePool => NativeObjectPool.Enemy;
    EnemyCombatSourceDescriptor? ITasEnemySlotIdentity.Source => source;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => !_initialized
        ? EnemyDefinitionDatabase.For(source.AssetRoot).GraphicsHeader(source.Id) : null;
    public void SetTransitionDrawOffset(Vector2 offset) { }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (!_initialized)
        {
            Initialize();
            // gohma_state_uninitialized falls through even during the first
            // restricted scroll visit. Agunima returns to the dispatcher.
            if (source.Id == SeasonsEnemyId.Gohma) AllocateChildren();
        }
        return ScreenTransitionPresentation.Hidden;
    }

    private void Initialize()
    {
        _initialized = true;
        Visible = false;
        world.Random.Next();
        world.RuntimeState.SetField("wEnemyIDToLoadExtraGfx", (byte)source.Id);
        world.InitializeBossRoom();
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!_initialized)
        {
            Initialize();
            // gohma_state_uninitialized falls through. Agunima jumps back to the dispatcher.
            if (source.Id == SeasonsEnemyId.Agunima) return;
        }
        AllocateChildren();
    }

    private void AllocateChildren()
    {
        if (!world.CanAllocateEnemies(requiredSlots)) return;
        Finished = true;
        allocate();
    }
}

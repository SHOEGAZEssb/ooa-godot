namespace Oracles;

// Native multipart spawners retain their counted slot until every child fits.
// enemyDelete then transfers the room contribution to the encounter owner.
internal sealed partial class MultipartBossSpawner(RoomEntityManager world, EnemyCombatSourceDescriptor source,
    int requiredSlots, Action<byte?> allocate, bool allocateOnInitialize = false, Func<bool>? ready = null, Vector2? nativePosition = null) : Node2D, IRoomEntity, IFixedRoomEntity, IRoomEntityLifetime,
    IRoomEnemyCounterEntity, IScreenTransitionPreloadRoomEntity, INativeObjectGraphicsInitialization, INativeEnemySlotIdentity
{
    private bool _initialized;
    public Node2D Node => this;
    internal int NativeState => _initialized ? 1 : 0;
    internal Vector2? NativePosition => nativePosition;
    public bool Finished { get; private set; }
    public bool CountsAsEnemy => !Finished && source.CountsAsEnemy;
    public NativeObjectPool NativePool => NativeObjectPool.Enemy;
    EnemyCombatSourceDescriptor? INativeEnemySlotIdentity.Source => source;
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
            if (allocateOnInitialize) AllocateChildren();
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
            if (!allocateOnInitialize) return;
        }
        AllocateChildren();
    }

    private void AllocateChildren()
    {
        if (ready?.Invoke() == false || !world.CanAllocateEnemies(requiredSlots)) return;
        Finished = true;
        allocate(world.EnemySlots.ReadPublishedEnabled(this));
    }
}

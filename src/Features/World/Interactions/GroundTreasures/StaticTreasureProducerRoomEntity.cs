namespace Oracles;

/// <summary>Source state-zero treasure producer; reserves its own interaction
/// slot while trying to allocate the child, then deletes even on failure.</summary>
internal partial class StaticTreasureProducerRoomEntity : Node2D,
    INativeInteractionRoomEntity, IFixedRoomEntity, IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    private readonly Action? _produce;
    public Node2D Node => this;
    public bool Finished { get; private set; }
    public bool NativeInitializationPending => !Finished;
    public bool UpdatesDuringDialogue => !Finished;
    public bool UpdatesDuringRoomEntityFreeze => !Finished;

    protected StaticTreasureProducerRoomEntity(Vector2 position)
    {
        Position = position;
        Visible = false;
    }

    internal StaticTreasureProducerRoomEntity(Vector2 position, Action produce)
        : this(position) => _produce = produce;

    protected virtual bool ReadyToProduce => true;
    protected virtual void Produce() => _produce!();

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Initialize();
        return ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Initialize();

    private void Initialize()
    {
        if (Finished || !ReadyToProduce) return;
        Produce();
        Finished = true;
    }

    public void SetTransitionDrawOffset(Vector2 offset) { }
}

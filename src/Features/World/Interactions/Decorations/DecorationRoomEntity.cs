
namespace Oracles;

// ages/decoration.s and seasons/74.s show the first pose on state zero.
// only subsequent eligible interaction updates advance the animation.
internal sealed partial class DecorationRoomEntity : DungeonInteractionVisualEntity,
    IRoomEntity, IFixedRoomEntity, IScreenTransitionPreloadRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, IRoomEntityLifetime, INativeObjectGraphicsInitialization
{
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    private bool _initialized;
    private readonly Func<bool>? _deleteOnInit;
    private readonly Action? _loadPalette;
    private readonly Func<byte?>? _graphicsHeader;
    bool INativeObjectGraphicsInitialization.GraphicsOnlyOnRoomArrival => false;
    byte? INativeObjectGraphicsInitialization.PendingGraphicsHeader => !_initialized ? _graphicsHeader?.Invoke() : null;
    internal int RemainingUpdates => AnimationCounter;
    internal int? NativeId { get; }
    internal int NativeSubId { get; }
    internal int NativeState => _initialized ? 1 : 0;
    internal int NativeAnimationCounter => _initialized ? AnimationCounter : 0;
    internal int NativeAnimationParameter => _initialized ? AnimationParameter : 0;
    public bool Finished { get; private set; }
    public Node2D Node => this;
    public bool UpdatesDuringDialogue => !_initialized;
    public bool UpdatesDuringRoomEntityFreeze => !_initialized;
    internal DecorationRoomEntity(DungeonObjectRecord record, DungeonInteractionVisual visual)
        : this(record.Position, record.SubId, visual, ObjectDrawPriority.FixedLowPriorityZIndex) { }

    internal DecorationRoomEntity(Vector2 position, int subId, DungeonInteractionVisual visual, int priority,
        Func<bool>? deleteOnInit = null, Action? loadPalette = null, Func<byte?>? graphicsHeader = null, int? nativeId = null)
    {
        _deleteOnInit = deleteOnInit;
        _loadPalette = loadPalette;
        _graphicsHeader = graphicsHeader;
        NativeId = nativeId;
        NativeSubId = subId;
        Name = $"Decoration_{subId:x2}";
        InitializeVisual(visual, position, positionedOam: true);
        ZIndex = priority;
        Visible = false;
    }
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        if (!_initialized) Initialize();
        else AdvanceAnimation();
    }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (!_initialized) Initialize();
        return Finished ? ScreenTransitionPresentation.Hidden : ScreenTransitionPresentation.Visible;
    }
    private void Initialize()
    {
        _initialized = true;
        Finished = _deleteOnInit?.Invoke() == true;
        if (Finished) return;
        _loadPalette?.Invoke();
        Visible = true;
    }
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);
}

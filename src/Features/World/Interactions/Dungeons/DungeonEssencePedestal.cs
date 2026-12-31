
namespace Oracles;

/// <summary>INTERAC_ESSENCE $7f:$01, the persistent pedestal.</summary>
internal sealed partial class DungeonEssencePedestal : DungeonInteractionVisualEntity,
    IRoomEntity, IFixedRoomEntity, IRoomBlocker, IScreenTransitionPreloadRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, INativeObjectGraphicsInitialization
{
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    private readonly OracleRoomData _room;
    private readonly Func<long> _animationTick;
    internal bool Initialized { get; private set; }
    internal const int CollisionRadiusY = 6;
    internal const int CollisionRadiusX = 10;
    internal byte NativeVisibleFlags { get; private set; }
    internal int NativeAnimationCounter => Initialized ? AnimationCounter : 0;
    internal int NativeAnimationParameter => Initialized ? AnimationParameter : 0;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => !Initialized
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(InteractionId.Essence, 1) : null;
    public Node2D Node => this;
    public bool UpdatesDuringDialogue => !Initialized;
    public bool UpdatesDuringRoomEntityFreeze => !Initialized;

    internal DungeonEssencePedestal(Vector2 position, DungeonInteractionVisual visual,
        OracleRoomData room, Func<long> animationTick)
    {
        AssetRoot = visual.AssetRoot;
        _room = room; _animationTick = animationTick;
        InitializeVisual(visual, position);
        Name = "EssencePedestal_7f01";
        ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex; // objectSetVisible83.
        Visible = false;
    }

    internal void InitializeState()
    {
        if (Initialized) return;
        Initialized = true;
        _room.SetPositionTileAndCollision(Position, _room.GetMetatile(Position), 0x0f,
            _animationTick(), preserveRenderedTile: true);
        NativeVisibleFlags = 0x83;
        Visible = true;
    }
    // The native pedestal clamps Link in its object visit, after movement.
    public bool BlocksBeforeInteractions => false;
    public bool BlocksLink(Vector2 linkCenter)
    {
        Vector2 delta = OracleObjectMath.ToPixelPosition(linkCenter) - OracleObjectMath.ToPixelPosition(Position);
        return Initialized && OracleObjectMath.ObjectAxisOverlaps((int)delta.X, CollisionRadiusX, 6) &&
            OracleObjectMath.ObjectAxisOverlaps((int)delta.Y, CollisionRadiusY, 6);
    }
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (frame.Player.IsDying) return;
        if (!Initialized) { InitializeState(); return; }
        // State1 calls objectPreventLinkFromPassing with native radii $06/$0a.
        LinkObjectBlocking.PreventPassing(frame.Player, Position, CollisionRadiusY, CollisionRadiusX);
    }
    internal override void ClearNativeScrollVisibility()
    {
        NativeVisibleFlags = 0;
        base.ClearNativeScrollVisibility();
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    { InitializeState(); return ScreenTransitionPresentation.Visible; }
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);
}

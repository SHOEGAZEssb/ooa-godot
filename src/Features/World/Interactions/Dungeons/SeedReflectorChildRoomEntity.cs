
namespace Oracles;

internal sealed partial class SeedReflectorChildRoomEntity(RotatableSeedThingRoomEntity parent,
    Vector2 offset,int z) : Node2D, IRoomEntity, IFixedRoomEntity, ISeedBounceTarget,
    ISeedHeightAwareHittableRoomEntity, ISeedPreMovementCollisionTarget,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, IScreenTransitionPreloadRoomEntity,
    INativeObjectGraphicsInitialization
{
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => !Initialized ? parent.NativeGraphicsHeader : null;
    internal bool Initialized { get; private set; }
    internal RotatableSeedThingRoomEntity Parent => parent;
    internal int NativeZFixed => Initialized ? z * 256 : 0;

    internal Vector2 CollisionRadii { get; private set; }
    public int SeedBounceOrientation { get; private set; }
    public Node2D Node => this;
    public bool UpdatesDuringDialogue => !Initialized;
    public bool UpdatesDuringRoomEntityFreeze => !Initialized;
    public void SetTransitionDrawOffset(Vector2 offset) { }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Initialize();
        return ScreenTransitionPresentation.Hidden;
    }
    private void Initialize()
    {
        Visible = false;
        if (Initialized) return;
        Initialized = true;
        Position = parent.Position + offset;
    }
    public void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)
    {
        Visible = false;
        if (!Initialized) { Initialize(); return; }
        SeedBounceOrientation = parent.SeedBounceOrientation;
        CollisionRadii = parent.CollisionRadii;
    }
    public bool IntersectsSeed(Rect2 hitbox) => false; // ground-level shooter seeds do not overlap Z=$f2.
    public SeedHitResult ApplySeedHitAtHeight(Rect2 hitbox,Vector2 sourcePosition,int sourceZ,int seedItem,ICollection<RoomEntitySpawn> spawns) =>
        RoomEntityManager.ObjectCollisionZOverlaps(z,sourceZ,7) &&
        RotatableSeedThingRoomEntity.SourceCollisionIntersects(hitbox,Position,CollisionRadii) ? SeedHitResult.Bounce : SeedHitResult.None;
}

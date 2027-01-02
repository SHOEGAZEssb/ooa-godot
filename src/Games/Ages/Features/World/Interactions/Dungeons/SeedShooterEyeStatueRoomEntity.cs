
namespace Oracles;

internal sealed partial class SeedShooterEyeStatueRoomEntity : DungeonInteractionVisualEntity,
    IRoomEntity, IFixedRoomEntity, ISeedCollisionTarget, IObjectCollisionHeightRoomEntity,
    IScreenTransitionPreloadRoomEntity, IUpdatesDuringDialogueRoomEntity,
    IUpdatesDuringRoomEntityFreeze, INativePartHealthRoomEntity
{
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    private readonly SeedShooterEyeStatueRecord _record;
    private readonly Func<int, int?> _hitLockout;
    private readonly bool _consumesSeed;
    private readonly SeedShooterEyeStatueState _state;
    private int _invincibility;
    private bool _pendingHit;
    private bool _dead;

    public Node2D Node => this;
    public int CollisionZ => 0;
    public bool UpdatesDuringDialogue => !_state.Initialized;
    public bool UpdatesDuringRoomEntityFreeze => !_state.Initialized;
    internal int Counter => _state.Counter;
    internal int Invincibility => _invincibility;
    internal bool PendingHit => _pendingHit;
    internal Rect2 CollisionBounds => new(Position - new Vector2(_record.RadiusX,_record.RadiusY),
        new Vector2(_record.RadiusX * 2,_record.RadiusY * 2));

    internal SeedShooterEyeStatueRoomEntity(SeedShooterEyeStatueRecord record,
        SeedShooterEyeStatueDatabase data,DungeonInteractionVisual visual,Action<int,bool> setTrigger)
        : this(record, data.HitLockout, visual, setTrigger, false) { }

    internal SeedShooterEyeStatueRoomEntity(SeedShooterEyeStatueRecord record, Func<int,int?> hitLockout,
        DungeonInteractionVisual visual, Action<int,bool> setTrigger, bool consumesSeed)
    {
        AssetRoot = visual.AssetRoot;
        _record = record; _hitLockout = hitLockout; _consumesSeed = consumesSeed;
        _state = new(record.Subid,record.ActiveCounter,setTrigger);
        Name = $"SeedShooterEyeStatue_{record.Subid:x2}_{record.Order}";
        InitializeVisual(visual,new((record.PackedPosition & 15) * 16 + 8,(record.PackedPosition >> 4) * 16 + 8));
        ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex;
        Visible = false;
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (!_state.Initialized) _state.Update(false);
        Visible = _state.Visible;
        return Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)
    {
        if (!_state.Initialized) { PrepareForScreenTransition(spawns); return; }
        if (_invincibility < 0) _invincibility++;
        else if (_invincibility > 0) _invincibility--;
        _state.Update(_pendingHit || _dead);
        _pendingHit = false;
        Visible = _state.Visible;
        QueueRedraw();
    }

    public SeedCollisionResponse ApplySeedCollision(Rect2 hitbox,Vector2 sourcePosition,
        SeedRecord seed,int collisionType,ICollection<RoomEntitySpawn> spawns)
    {
        int? lockout = _hitLockout(collisionType);
        if (!_state.Initialized || _dead || _pendingHit || _invincibility != 0 || lockout is null ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(CollisionBounds,hitbox)) return default;
        _pendingHit = true;
        _invincibility = lockout.Value;
        // effect $31 changes only the part. The flying seed remains live.
        return _consumesSeed
            ? new(true, seed.SeedItem == ItemId.MysterySeed ? SeedHitResult.ActivateRandomSeed : SeedHitResult.Activate, true)
            : new(true,SeedHitResult.None,false);
    }

    public SeedHitResult ApplySeedHit(Rect2 hitbox,Vector2 sourcePosition,int seedItem,ICollection<RoomEntitySpawn> spawns) =>
        throw new InvalidOperationException("PART $46 requires the seed's native collision index, not only its item ID.");
    public void ClearHealthAndCollision() => _dead = true;
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);
}

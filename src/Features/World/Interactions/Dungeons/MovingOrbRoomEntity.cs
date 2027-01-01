
namespace Oracles;

/// <summary>Common PART_MOVING_ORB $0b: script movement and delayed hit toggle.</summary>
internal sealed partial class MovingOrbRoomEntity : TransitionOffsetNode2D, IRoomEntity, IFixedRoomEntity,
    ISeedCollisionTarget, IObjectCollisionHeightRoomEntity, ISwordHittableRoomEntity,
    IPostObjectMeleeCollisionRoomEntity, ISwitchHookHittableRoomEntity, IPostObjectItemCollisionRoomEntity,
    IScreenTransitionPreloadRoomEntity, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
    INativePartHealthRoomEntity, INativeObjectGraphicsInitialization
{
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => State == 0
        ? PartGraphicsHeaders.For(AssetRoot).Get(PartId.MovingOrb) : null;
    private PartOrbDatabase? _dataSourceCache;
    private PartOrbDatabase _data => _dataSourceCache ??= PartOrbDatabase.For(AssetRoot);
    private readonly OracleRuntimeState _runtime;
    private readonly Action<int> _sound;
    private readonly int _mask;
    private readonly int _switchSound;
    private readonly MovingOrbMotion _motion;
    private int _wait;
    private bool _right = true;
    private readonly EnemyAnimationPlayer _animation;
    private bool _pending;
    private bool _collisionEnabled = true;
    public Node2D Node => this;
    public int CollisionZ => 0;
    public bool MeleeReportsContact => false;
    public bool UpdatesDuringDialogue => State == 0;
    public bool UpdatesDuringRoomEntityFreeze => State == 0;
    internal int SourceSubId { get; }
    internal int State { get; private set; }
    internal int Palette { get; private set; }
    // fixed source draw bucket; scroll rejection clears the same local visibility.
    internal int NativeVisibleFlags => State != 0 && Visible ? 0x82 : 0;
    internal int NativeToggleMask => _mask;
    internal int HitLockout { get; private set; }
    internal bool PendingHit => _pending;
    internal Rect2 CollisionBounds => new(Position - Vector2.One * 4, Vector2.One * 8);
    internal MovingOrbRoomEntity(DungeonObjectRecord record, DungeonInteractionVisual visual,
        OracleRuntimeState runtime, Action<int> sound, int switchSound)
    {
        AssetRoot = visual.AssetRoot;
        if (record.Id != PartId.MovingOrb || record.Var03 == 0)
            throw new InvalidOperationException($"Unsupported moving orb at {record.Source}.");
        SourceSubId = record.SubId;
        _motion = _data.Movement(SourceSubId);
        Position = record.Position; _mask = record.Var03; _runtime = runtime; _sound = sound; _switchSound = switchSound;
        Name = "MovingOrb"; ZIndex = ObjectDrawPriority.BehindLinkZIndex;
        _animation = visual.CreateAnimationPlayer(this, 0, paletteVariants: [1, 2]); Visible = false;
    }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (State == 0)
        {
            State = 9;
            Palette = (_runtime.ReadField("wToggleBlocksState") & _mask) == 0 ? 1 : 2;
            _collisionEnabled = true; _pending = false;
            ZIndex = ObjectDrawPriority.FromVisible(0x82); Visible = true;
        }
        return ScreenTransitionPresentation.Visible;
    }
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (State == 0) { PrepareForScreenTransition(spawns); return; }
        if (HitLockout > 0) HitLockout--;
        if (_pending)
        {
            _pending = false;
            _runtime.SetField("wToggleBlocksState",
                (byte)(_runtime.ReadField("wToggleBlocksState") ^ _mask));
            Palette = Palette == 1 ? 2 : 1; _sound(_switchSound);
        }
        if (State == 12)
        {
            if (--_wait == 0) State = _right ? 9 : 11;
            QueueRedraw();
            return;
        }
        int target = _right ? _motion.Right : _motion.Left;
        int high = OracleObjectPosition.HighByte(Position.X);
        if (_right ? high < target : high > target)
            Position = NativeObjectMovement.ApplySpeed(_runtime, OracleObjectPosition.FromPixels(Position),
                _motion.Speed, _right ? ObjectAngle.Right : ObjectAngle.Left).PrecisePosition;
        else
        {
            // movingOrb.s copies the target into xh on a leftward boundary,
            // but retains the actual xh on a rightward boundary.
            if (!_right) Position = new Vector2(target + Position.X - Mathf.Floor(Position.X), Position.Y);
            _right = !_right;
            _wait = _motion.Wait;
            State = _wait == 0 ? (_right ? 9 : 11) : 12;
        }
        QueueRedraw();
    }
    private bool Accept(Rect2 hitbox, int collision)
    {
        int lockout = _data.HitLockout(collision);
        if (!_collisionEnabled || _pending || HitLockout != 0 || lockout < 0 ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(CollisionBounds, hitbox)) return false;
        HitLockout = lockout; _pending = true; return true;
    }
    public SeedCollisionResponse ApplySeedCollision(Rect2 hitbox, Vector2 origin, SeedRecord seed,
        int collisionType, ICollection<RoomEntitySpawn> spawns) => Accept(hitbox, collisionType)
        ? new(true, seed.SeedItem == ItemId.MysterySeed ? SeedHitResult.ActivateRandomSeed : SeedHitResult.Activate, true) : default;
    public SeedHitResult ApplySeedHit(Rect2 hitbox, Vector2 origin, int seedItem, ICollection<RoomEntitySpawn> spawns)
    {
        if (seedItem == ItemId.MysterySeed) throw new InvalidOperationException("PART_MOVING_ORB $0b requires Mystery's live collision type.");
        return SeedSatchelDatabase.For(AssetRoot).TryGet(seedItem, out var seed)
            ? ApplySeedCollision(hitbox, origin, seed, seed.Collision & ObjectCollisionFlags.TypeMask, spawns).Effect : SeedHitResult.None;
    }
    public bool ApplySwordHit(Rect2 hitbox, Vector2 origin, int damage, EnemyKnockbackStrength strength,
        ICollection<RoomEntitySpawn> spawns) => Accept(hitbox, ItemCollisionType.L1Sword);
    public bool ApplySwitchHookHit(SwitchHookItem hook, Vector2 origin)
    {
        if (!RoomEntityManager.ObjectCollisionZOverlaps(0, hook.ZHigh, 7) || !Accept(hook.CollisionBounds, ItemCollisionType.SwitchHook)) return false;
        hook.NotifyObjectCollision(); return true;
    }
    public bool ApplyItemCollision(RoomEntityItemCollision collision, Rect2 hitbox, Vector2 source, int damage,
        ICollection<RoomEntitySpawn> spawns)
    {
        return Accept(hitbox, ObjectCollisionDatabase.For(AssetRoot).ItemColumn(collision));
    }
    public void ClearHealthAndCollision() => _collisionEnabled = false;
    public override void _Draw()
    {
        if (Visible) DrawTexture(_animation.CurrentTextureForPalette(Palette), _animation.CurrentOffset + SourceOamDrawOffset);
    }
    public new void SetTransitionDrawOffset(Vector2 offset) => base.SetTransitionDrawOffset(offset);
}

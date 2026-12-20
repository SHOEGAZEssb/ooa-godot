namespace Oracles;

internal enum GashaTreeVariant { Banana = 0x00, Nut = 0x01 }

// common/parts/gashaTree.s: both PART $17 variants consume hits before the interaction pass.
internal sealed class GashaTreePart(RoomEntityManager owner, int? interactionSlot,
    GashaTreeVariant variant = GashaTreeVariant.Banana) :
    IRoomEntity, IFixedRoomEntity, IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, IObjectCollisionHeightRoomEntity,
    ISwordHittableRoomEntity, ILinkSwordStateAwareRoomEntity, IPostObjectMeleeCollisionRoomEntity,
    IPostObjectItemCollisionRoomEntity, ISeedCollisionTarget
{
    private const int SoundPage = 0xc000;
    private const int Id = 0x41, YHigh = 0x4b, XHigh = 0x4d, ZHigh = 0x4f, Visibility = 0x5a,
        RadiusY = 0x66, RadiusX = 0x67;
    private const int DrawShadow = 0x40;
    private const int WaitingForHit = 1, Falling = 2;
    private const int FirstArc = 1, Bouncing = 2;
    internal const int HitSignal = 0x6a, NutHit = 0xff;
    private readonly NativeInteractionState? _related = interactionSlot is int slot
        ? new NativeInteractionState(owner.RuntimeState, slot) : null;
    private readonly GashaSpotDatabase _data = GashaSpotDatabase.For(owner.AssetRoot);
    private readonly ObjectCollisionDatabase _collisions = ObjectCollisionDatabase.For(owner.AssetRoot);
    private int _relatedId, _zFixed, _speedZ, _angle;
    private int _swordType = ItemCollisionType.L1Sword;
    private int? _pendingHit;
    private Vector2 _position, _radii;

    public NativeObjectPool NativePool => NativeObjectPool.Part;
    public Node2D? PresentationNode => null;
    public bool Finished { get; private set; }
    public bool UpdatesDuringDialogue => State == 0;
    public bool UpdatesDuringRoomEntityFreeze => State == 0;
    public int CollisionZ => _zFixed >> 8;
    public bool MeleeReportsContact => true;
    public SwordContactFlags MeleeContactFlags => SwordContactFlags.Part;
    internal int State { get; private set; }
    internal int Substate { get; private set; }
    internal GashaTreeVariant Variant { get; } = variant;
    public void SetTransitionDrawOffset(Vector2 offset) { }

    private GroundTreasurePickup? Fruit => interactionSlot is int slot
        ? owner.InteractionSlots.Resolve(slot)?.PresentationNode as GroundTreasurePickup : null;

    private int Read(int offset) => _related is null
        ? owner.NativeSoundAllocationAliasSource(SoundPage + offset) : _related[offset];

    private void Write(int offset, int value)
    {
        if (_related is null) owner.WriteSoundAllocationAlias(SoundPage + offset, unchecked((byte)value));
        else _related[offset] = value;
    }

    private void Initialize()
    {
        _relatedId = Read(Id);
        // a child in a reused lower slot may still be waiting for its own state zero.
        _radii = Fruit is { } fruit ? Vector2.One * fruit.CurrentCollisionRadius : new(Read(RadiusX), Read(RadiusY));
        _position = new(Read(XHigh), Read(YHigh));
        _zFixed = unchecked((sbyte)Read(ZHigh)) << 8;
        State = WaitingForHit;
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Initialize();
        return ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (State == 0) { Initialize(); return; }
        if (Read(Id) != _relatedId) { Finished = true; return; }
        if (State == WaitingForHit)
        {
            int? hit = _pendingHit;
            _pendingHit = null;
            if (hit is not int type || (_data.TreeHitMask & (1 << type)) == 0 ||
                frame.Player.NativeContactSignal || !frame.Player.NativePuzzleResetVulnerable)
                return;
            State = Falling;
            Substate = FirstArc;
            if (Variant == GashaTreeVariant.Nut)
            {
                Write(HitSignal, NutHit);
                _angle = OracleObjectMovement.Shared.RelativeAngle(_position, frame.Player.Position);
            }
            else _angle = ObjectAngle.Down;
            Write(Visibility, Read(Visibility) | DrawShadow);
            _speedZ = _data.NutSpeedZ;
            return;
        }

        // the first landing falls through into a second Z step. Only subsequent
        // movement checks the current ground tile, including on the deletion visit.
        if (Substate == FirstArc && Bounce(out _)) Substate = Bouncing;
        if (Substate == Bouncing && Bounce(out bool stopped)) Finished = stopped;
        if (Substate == FirstArc || !owner.ActiveRoom.IsSolidForEnemyMovement(_position, holesAreWalls: false))
            NativeObjectMovement.ApplySpeed(owner.RuntimeState, ref _position, _data.NutSpeedRaw, _angle);
        Write(YHigh, (int)_position.Y);
        Write(XHigh, (int)_position.X);
        Write(ZHigh, CollisionZ);
        Fruit?.CopyPositionFromPart(_position.Floor(), CollisionZ);
    }

    private bool Bounce(out bool stopped)
    {
        bool landed = OracleObjectMath.UpdateSpeedZ(ref _zFixed, ref _speedZ, _data.TreeGravity);
        stopped = landed && OracleObjectMath.NegateAndHalveSpeedZ(ref _speedZ);
        return landed;
    }

    private bool Contact(Rect2 bounds, int type)
    {
        if (Finished || State != WaitingForHit || _pendingHit.HasValue || !_collisions.PartEnabled(PartId.GashaTree, type) ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(new(_position - _radii, _radii * 2), bounds)) return false;
        int effect = _collisions.Effect(_data.TreeCollisionMode, type);
        if (effect is not (CollisionEffect.Effect1c or CollisionEffect.Effect20))
            throw new NotSupportedException($"PART $17 item ${type:x2} collision effect ${effect:x2}.");
        _pendingHit = type;
        return true;
    }

    public void SetLinkSwordState(SwordActionState state, int swordLevel, int? itemCollisionType = null) =>
        _swordType = itemCollisionType ?? SwordCollision.Type(state, swordLevel);

    public bool ApplySwordHit(Rect2 hitbox, Vector2 sourcePosition, int damage,
        EnemyKnockbackStrength knockbackStrength, ICollection<RoomEntitySpawn> spawns) => Contact(hitbox, _swordType);

    public bool ApplyItemCollision(RoomEntityItemCollision item, Rect2 bounds, Vector2 origin, int damage,
        ICollection<RoomEntitySpawn> spawns) => Contact(bounds, _collisions.ItemColumn(item));

    public SeedHitResult ApplySeedHit(Rect2 hitbox, Vector2 sourcePosition, int seedItem, ICollection<RoomEntitySpawn> spawns) =>
        Contact(hitbox, _collisions.ItemType(seedItem)) ? SeedHitResult.Activate : SeedHitResult.None;

    public SeedCollisionResponse ApplySeedCollision(Rect2 hitbox, Vector2 sourcePosition, SeedRecord seed,
        int collisionType, ICollection<RoomEntitySpawn> spawns) =>
        Contact(hitbox, collisionType) ? new(true, SeedHitResult.Activate, true) : default;
}

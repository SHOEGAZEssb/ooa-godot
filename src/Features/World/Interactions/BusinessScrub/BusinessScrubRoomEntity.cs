
namespace Oracles;

/// <summary>
/// Native INTERAC_BUSINESS_SCRUB $ce and its $ce:$80 mimicked-bush child.
/// The scrub emerges at strict Manhattan distance $20 and remains an
/// always-updating interaction while gameplay text is active.
/// </summary>
internal class BusinessScrubRoomEntity
    : IRoomEntity, IFixedRoomEntity, ITalkTarget, IOrdinaryNpcEntity,
        IUpdatesDuringDialogueRoomEntity, INativeInteractionRoomEntity, IRoomEntityLifetime,
        IScreenTransitionPreloadRoomEntity, IUpdatesDuringRoomEntityFreeze, INativeObjectGraphicsInitialization
{
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    private readonly BusinessScrubDatabase _database;
    private readonly NpcCharacter _npc;
    private bool _linkWasNear;
    private readonly OracleRoomData _room;
    private readonly RoomEntityManager _owner;
    private readonly Func<int> _shieldLevel;
    private NativeInteractionState? _slot;
    internal OracleRuntimeState NativeMemory => _owner.RuntimeState;
    internal int NativePage => _slot?.Page ?? throw new InvalidOperationException("Business Scrub has no physical allocation.");
    internal int NativeState => NativeInitializationPending ? 0 : Talking ? 2 : 1;
    public void BindNativeInteractionSlot(int slot)
    {
        _slot = new(NativeMemory, slot);
        _slot[0x40] = 1;
        _slot[0x41] = InteractionId.BusinessScrub;
        _slot[0x42] = _npc.Record.SubId;
    }
    public void ReleaseNativeInteractionSlot()
    {
        _slot?.Clear();
        _slot = null;
    }
    public bool NativeInitializationPending { get; private set; } = true;
    public bool Finished { get; private set; }
    public bool UpdatesDuringRoomEntityFreeze => true;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => NativeInitializationPending && CanInitialize
        ? InteractionGraphicsHeaders.For(_owner.AssetRoot).Get(InteractionId.BusinessScrub, _npc.Record.SubId) : null;
    protected virtual bool CanInitialize => true;


    public NpcCharacter Npc => _npc;
    internal BusinessScrubDatabase Data => _database;
    public Node2D Node => _npc;
    internal BusinessScrubOffer Offer { get; private set; }
    internal bool Talking { get; set; }
    internal BusinessScrubBushRoomEntity? BushSlot { get; private set; }
    internal void AllocateBushSlot(RoomEntityManager owner)
    {
        if (BushSlot != null) throw new InvalidOperationException("businessScrub.s:$ce:$80 child was allocated twice.");
        if (!owner.InteractionSlotAvailable)
        {
            // businessScrub.s ignores the failed search. HL=$e040 aliases sound RAM,
            // so the id starts at $40, followed by subid, relatedObj2 and XYZ highs.
            const byte bushSubId = 0x80, groundZ = 0;
            byte parentPage = (byte)(0xd0 + owner.InteractionSlots.RequireIndex(this));
            owner.WriteSoundAllocationAlias(0xc040, InteractionId.BusinessScrub);
            owner.WriteSoundAllocationAlias(0xc041, bushSubId);
            owner.WriteSoundAllocationAlias(0xc058, parentPage);
            owner.WriteSoundAllocationAlias(0xc04b, OracleObjectPosition.HighByte(_npc.Position.Y));
            owner.WriteSoundAllocationAlias(0xc04d, OracleObjectPosition.HighByte(_npc.Position.X));
            owner.WriteSoundAllocationAlias(0xc04f, groundZ);
            return;
        }

        var room = owner.ActiveRoom;
        var texture = room.BuildMimickedMetatileTexture((byte)_database.BushTileFor(room.Group));
        // The source allocates a separate drawable interaction. Its logical
        // position, visibility and bucket can survive a parent clip.
        owner.AddEntity(BushSlot = new(this, texture));
    }

    public BusinessScrubRoomEntity(NpcCharacter npc, BusinessScrubDatabase database,
        OracleRoomData room, RoomEntityManager owner, Func<int> shieldLevel)
    {
        _npc = RequireBusinessScrub(npc, database);
        _database = database;
        _room = room;
        _owner = owner;
        _shieldLevel = shieldLevel;
        npc.SetScriptVisible(false);
    }

    private void InitializeMerchant()
    {
        NativeInitializationPending = false;
        // interactionCodece state0 sets bit7 before the conditional delete.
        var slot = _slot ?? throw new InvalidOperationException("Business Scrub has no physical state0 owner.");
        slot[0x40] |= 0x80;
        if (!CanInitialize)
        {
            _npc.SetActive(false);
            Finished = true;
            return;
        }
        Initialize(_room, _owner.AnimationTick(), _owner.OnRoomTileChanged, _shieldLevel());
        slot[0x42] = Offer.EffectiveSubId;
        _npc.SetScriptVisible(true);
        OnMerchantInitialized();
        AllocateBushSlot(_owner);
    }

    protected virtual void OnMerchantInitialized() { }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) InitializeMerchant();
        return _npc.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    private void Initialize(OracleRoomData room, long animationTick, Action roomTileChanged, int shieldLevel)
    {
        var npc = _npc;
        var database = _database;
        Offer = database.OfferFor(npc.Record.SubId, shieldLevel);

        room.SetPositionTileAndCollision(
            npc.Position,
            (byte)database.FloorTile,
            (byte)database.FloorCollision,
            animationTick,
            preserveRenderedTile: true);
        roomTileChanged();

        npc.SetDialogue(0, string.Empty, canFace: false);
        npc.SetCollisionRadii(
            database.CollisionRadius,
            database.CollisionRadius);
        npc.SetScriptButtonSensitive(true);
        npc.SetSourceGrayscaleInverted(
            database.SourceGrayscaleInverted);
        npc.SetScriptAnimation(database.Animation(0));

        npc.SetExplicitDrawPriority(ObjectDrawPriority.FixedHighPriorityZIndex); // state0: objectSetVisible80.
        npc.ShowInitializedPresentation();
    }

    public void SetTransitionDrawOffset(Vector2 offset)
    {
        _npc.SetTransitionDrawOffset(offset);
    }

    public virtual void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending)
        {
            InitializeMerchant();
            return;
        }
        if (Finished) return;
        // state1 returns on the source scroll mask even though allocation
        // bit7 still admits this handler; talking state2 owns its own path.
        if (!Talking && (NativeMemory.ReadField("wScrollMode") & 0x0e) != 0) return;
        _npc.AnimateAndUpdateDrawPriorityOneUpdate(frame.Player);
        if (Talking)
        {
            return;
        }

        Vector2 delta = frame.Player.Position - _npc.Position;
        bool near = Mathf.Abs(delta.X) + Mathf.Abs(delta.Y) <
            _database.ProximityRadius;
        if (near && !_linkWasNear)
        {
            _linkWasNear = true;
            _npc.SetScriptAnimation(_database.Animation(1));
        }
        else if (!near && _linkWasNear)
        {
            _linkWasNear = false;
            _npc.SetScriptAnimation(_database.Animation(3));
        }

    }

    public NpcCharacter? FindTalkTarget(Player player) =>
        !NativeInitializationPending && !Finished && _linkWasNear &&
        _npc.CanScriptTalkTo(
            player,
            _database.CollisionRadius,
            _database.CollisionRadius,
            _database.AButtonPointOffset)
            ? _npc
            : null;

    // objectMimicBgTile uses bank 1 and OBJ palette 6; the bush's
    // actual texture is built from that background tile.
    internal int BushRenderOamFlags => 0x0e;
    internal Vector2 BushLogicalPosition => OracleObjectMath.ToPixelPosition(_npc.Position) +
        new Vector2(0, _database.BushOffsetForParameter(_npc.CurrentAnimationParameter));

    private static NpcCharacter RequireBusinessScrub(
        NpcCharacter npc,
        BusinessScrubDatabase database)
    {
        if (npc.Record.Implementation !=
                NpcImplementationClassification.SpecializedNative ||
            !database.Matches(npc.Record))
        {
            throw new InvalidOperationException(
                $"NPC {npc.Record.Group}:{npc.Record.Room:x2} " +
                $"${npc.Record.Id:x2}:${npc.Record.SubId:x2} cannot use " +
                "the Business Scrub adapter.");
        }
        return npc;
    }
}

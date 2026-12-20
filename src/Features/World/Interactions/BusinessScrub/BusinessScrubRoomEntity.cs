
namespace Oracles;

/// <summary>
/// Native INTERAC_BUSINESS_SCRUB $ce and its $ce:$80 mimicked-bush child.
/// The scrub emerges at strict Manhattan distance $20 and remains an
/// always-updating interaction while gameplay text is active.
/// </summary>
internal class BusinessScrubRoomEntity
    : IRoomEntity, IFixedRoomEntity, ITalkTarget, IOrdinaryNpcEntity,
        IUpdatesDuringDialogueRoomEntity
{
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    private readonly BusinessScrubDatabase _database;
    private readonly NpcCharacter _npc;
    private Sprite2D? _bush;
    private Vector2 _transitionDrawOffset;
    private bool _linkWasNear;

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
        _bush = new Sprite2D
        {
            Name = "BusinessScrubBush",
            Texture = room.BuildMimickedMetatileTexture((byte)_database.BushTileFor(room.Group)),
            // subid $80 stays in front as the merchant's priority changes relative to Link.
            ShowBehindParent = false
        };
        _npc.AddChild(_bush);
        owner.AddEntity(BushSlot = new(this));
    }

    protected BusinessScrubRoomEntity(NpcCharacter npc, BusinessScrubDatabase database)
    {
        _npc = RequireBusinessScrub(npc, database);
        _database = database;
    }

    public BusinessScrubRoomEntity(
        NpcCharacter npc,
        BusinessScrubDatabase database,
        OracleRoomData room,
        long animationTick,
        Action roomTileChanged,
        int shieldLevel = 0) : this(npc, database) =>
        Initialize(room, animationTick, roomTileChanged, shieldLevel);

    protected void Initialize(OracleRoomData room, long animationTick, Action roomTileChanged, int shieldLevel)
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

        npc.ShowInitializedPresentation();
    }

    public void SetTransitionDrawOffset(Vector2 offset)
    {
        _transitionDrawOffset = offset;
        _npc.SetTransitionDrawOffset(offset);
        UpdateBushPosition();
    }

    public virtual void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns)
    {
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
        _linkWasNear &&
        _npc.CanScriptTalkTo(
            player,
            _database.CollisionRadius,
            _database.CollisionRadius,
            _database.AButtonPointOffset)
            ? _npc
            : null;

    internal void UpdateBushPosition()
    {
        if (_bush is null) return;
        _bush.Visible = _npc.Visible;
        _bush.Position = _transitionDrawOffset + new Vector2(
            0,
            _database.BushOffsetForParameter(
                _npc.CurrentAnimationParameter));
    }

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

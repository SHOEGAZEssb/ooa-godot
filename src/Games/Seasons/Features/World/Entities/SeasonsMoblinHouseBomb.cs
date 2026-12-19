using static Oracles.SeasonsMoblinHouse;

namespace Oracles;

// PART $16 receives the item hit after the part pass, then arms on its next update.
internal sealed partial class SeasonsMoblinHouseBomb : TransitionOffsetNode2D, IRoomEntity, IFixedRoomEntity,
    IRoomEntityLifetime, IRoomBlocker, ISeedCollisionTarget, IObjectCollisionHeightRoomEntity,
    IPostObjectItemCollisionRoomEntity, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    internal const int PartId = 0x16;
    private const int FuseUpdates = 180, InitialDelay = 20;
    private readonly SeasonsGameplaySession _session;
    private readonly Vector2 _radius;
    private readonly EnemyAnimationPlayer _animation;
    private bool _hit, _alternate;
    private int _blink, _interval;
    internal int State { get; private set; }
    internal int Counter { get; private set; }
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    public Node2D Node => this;
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);
    public bool Finished { get; private set; }
    public int CollisionZ => 0;
    public bool UpdatesDuringDialogue => State == 0;
    public bool UpdatesDuringRoomEntityFreeze => State == 0;
    private Rect2 Bounds => new(Position - _radius, _radius * 2);
    public bool BlocksLink(Vector2 center) => State != 0 && !Finished && Player.EnemyCollisionOverlaps(center, Bounds);

    internal SeasonsMoblinHouseBomb(SeasonsGameplaySession session, RoomObjectRecord source)
    {
        _session = session;
        AssetRoot = SeasonsGameContent.AssetRoot;
        var row = GeneratedTable.Load(AssetRoot + "effects/moblin_house_bomb.tsv",
            new("Seasons PART $16", GeneratedTableKeySemantics.Ordered,
                ["sprites", "tile-base", "palette", "source-grayscale-inverted", "animations-base64", "radius-y", "radius-x"],
                headerRequired: true)).SingleRow();
        _radius = new(row.UnsignedDecimal(6), row.UnsignedDecimal(5));
        Position = new(source.X, source.Y);
        _animation = new(this, 1);
        _animation.Load(EnemyVisualSource.LoadComposite(row.SplitRequired(0, ','), AssetRoot), row.EncodedAnimations(4),
            row.UnsignedDecimal(1), row.UnsignedDecimal(2), damagePalette: 2,
            sourceGrayscaleInverted: row.Boolean01(3), positionedOam: true);
        _animation.SetAnimation(0);
        Visible = false;
    }

    private bool Contact(Rect2 bounds, int type)
    {
        if (Finished || _hit || State != 1 || !ObjectCollisionDatabase.For(AssetRoot).PartEnabled(PartId, type) ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(Bounds, bounds)) return false;
        _hit = true;
        return true;
    }

    public SeedHitResult ApplySeedHit(Rect2 hitbox, Vector2 sourcePosition, int seedItem, ICollection<RoomEntitySpawn> spawns) =>
        seedItem == ItemId.EmberSeed && Contact(hitbox, ItemCollisionType.EmberSeed) ? SeedHitResult.Consume : SeedHitResult.None;

    public SeedCollisionResponse ApplySeedCollision(Rect2 hitbox, Vector2 sourcePosition, SeedRecord seed,
        int collisionType, ICollection<RoomEntitySpawn> spawns) =>
        Contact(hitbox, collisionType) ? new(true, SeedHitResult.Activate, true) : default;

    public bool ApplyItemCollision(RoomEntityItemCollision item, Rect2 bounds, Vector2 origin, int damage,
        ICollection<RoomEntitySpawn> spawns) => Contact(bounds, ObjectCollisionDatabase.For(AssetRoot).ItemColumn(item));

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        var memory = _session.Memory;
        bool scrolling = (memory.ReadField("wScrollMode") & 1) == 0;
        bool dying = memory.ReadField("wLinkDeathTrigger") != 0;
        if (State == 0) State = 1;
        if (State == 1 && _hit)
        {
            State = 2;
            Counter = InitialDelay;
            if ((_session.Save.GetRoomFlags(_session.Room.Group, _session.Room.Id) & DamageMask) == Repeat && !scrolling)
            {
                if (!dying)
                {
                    LockLink(Trap);
                    memory.SetField("wTmpcfc0", 8);
                    memory.SetField(Armed, 1);
                }
            }
            else memory.SetField(Armed, 1);
        }
        if (memory.ReadField(HouseSignal) == Dismiss) { Finished = true; Visible = false; return; }
        Visible = true;
        ZIndex = ObjectDrawPriority.RelativeToLink(Position.Y, frame.Player.Position.Y);
        if (State != 2 || memory.ReadField(HouseSignal) == Trap) return;
        if (Counter > 0) Counter--;
        if (_interval == 0)
        {
            if (Counter != 0) return;
            Counter = FuseUpdates;
            _blink = _interval = 8;
            return;
        }
        if (Counter == 0 && !scrolling && !dying) LockLink(Exploding);
        if (Counter == FuseUpdates / 2) _interval = 4;
        if (--_blink != 0) return;
        _blink = _interval;
        _alternate = !_alternate;
        QueueRedraw();

        void LockLink(byte signal)
        {
            frame.Player.ApplyInteractionInvincibility(0x80);
            memory.SetField("wDisableScreenTransitions", 1);
            memory.SetField("wDisabledObjects", 1);
            memory.SetField("wDisableLinkCollisionsAndMenu", 1);
            memory.SetField(HouseSignal, signal);
        }
    }

    public override void _Draw()
    {
        if (Visible) DrawTexture(_alternate ? _animation.DamageTexture : _animation.CurrentTexture,
            _animation.CurrentOffset + TransitionDrawOffset);
    }
}

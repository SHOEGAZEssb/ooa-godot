
namespace Oracles;

/// <summary>
/// PART_GROTTO_CRYSTAL $24 owns one wSwitchState bit. Its bitmap accepts swords, beams, boomerangs and
/// seeds. A room flag restores the broken frame.
/// </summary>
internal sealed partial class MoonlitGrottoCrystalRoomEntity : TransitionOffsetNode2D,
    IRoomEntity, IFixedRoomEntity, ISwordHittableRoomEntity,
    IPostObjectMeleeCollisionRoomEntity, IPostObjectItemCollisionRoomEntity, ISeedCollisionTarget,
    IObjectCollisionHeightRoomEntity, INativeObjectGraphicsInitialization, IScreenTransitionPreloadRoomEntity
{
    internal const int NativePartId = 0x24; // constants/ages/parts.s: PART_GROTTO_CRYSTAL
    internal const int NativeCollisionMode = 0x03; // data/ages/partData.s
    private readonly DungeonMechanicDatabaseRecord _record;
    private readonly DungeonMechanicDatabase _data;
    private readonly OracleRuntimeState _runtime;
    private readonly OracleRoomData _room;
    private readonly OracleSaveData? _save;
    private readonly Func<long> _animationTick;
    private readonly Func<Vector2, SarcophagusRoomEntity?> _createBreakEffect;
    private readonly EnemyAnimationPlayer _crystal;
    private SarcophagusRoomEntity? _breakEffect;
    private bool _broken;
    private bool _hitPending;
    private bool _nativeInitialized;

    public Node2D Node => this;
    public int CollisionZ => 0;
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => !_nativeInitialized
        ? PartGraphicsHeaders.For(AssetRoot).Get(NativePartId) : null;

    public bool MeleeReportsContact => true;
    public SwordContactFlags MeleeContactFlags => SwordContactFlags.Part;
    internal bool NativeInitialized => _nativeInitialized;
    // The source only publishes $83 at initialization; outgoing scroll culling
    // clears the entire visible byte via the shared draw boundary.
    internal int NativeVisibleFlags => Visible ? 0x80 | ObjectDrawPriority.ToVisibleBucket(ZIndex) : 0;
    internal int NativeRenderOamFlags => _crystal.BasePalette; // partData $24, bank zero
    internal int NativeCollisionType => NativePartId | (_broken ? 0 : 0x80);
    internal Vector2I NativeCollisionRadii => new(_data.MoonlitCrystalRadiusX, _data.MoonlitCrystalRadiusY);
    internal bool Broken => _broken;
    internal bool BreakEffectActive => _breakEffect is { Finished: false };
    internal bool BreakPending => _hitPending;
    internal int CrystalAnimation => _crystal.AnimationIndex;
    internal Texture2D CrystalTexture => _crystal.CurrentTexture;
    internal int SwitchMask => _record.SubId;
    internal Rect2 CollisionBounds => new(
        Position - new Vector2(
            _data.MoonlitCrystalRadiusX,
            _data.MoonlitCrystalRadiusY),
        new Vector2(
            _data.MoonlitCrystalRadiusX * 2,
            _data.MoonlitCrystalRadiusY * 2));

    internal MoonlitGrottoCrystalRoomEntity(
        DungeonMechanicDatabaseRecord record,
        DungeonMechanicDatabase data,
        DungeonInteractionVisual crystalVisual,
        OracleRoomData room,
        OracleSaveData? save,
        OracleRuntimeState runtime,
        Func<long> animationTick,
        Func<Vector2, SarcophagusRoomEntity?> createBreakEffect)
    {
        AssetRoot = crystalVisual.AssetRoot;
        if (record.Id != AgesInteractionId.TriggerTranslator ||
            record.SubId is not (0x10 or 0x20 or 0x40 or 0x80))
        {
            throw new ArgumentOutOfRangeException(nameof(record));
        }

        _record = record;
        _data = data;
        _runtime = runtime;
        _room = room;
        _save = save;
        _animationTick = animationTick;
        _createBreakEffect = createBreakEffect;
        Name = $"GrottoCrystal_{record.Room:x2}_{record.SubId:x2}";
        Position = Point(record.PackedPosition);
        ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex; // objectSetVisible83

        _crystal = Load(crystalVisual);
        Visible = false;
    }

    private void InitializeNative()
    {
        if (_nativeInitialized) return;
        _nativeInitialized = true;
        _broken = _save?.HasRoomFlag(
            _record.Group, _record.Room, (byte)_data.MoonlitRoomFlag) == true;
        _crystal.SetAnimation(_broken ? 1 : 0);

        // objectMakeTileSolid writes the full collision byte to $ce. The
        // subsequent direct $cf layout write is item-passable, not a redraw.
        _room.SetPositionTileAndCollision(
            Position,
            (byte)_data.MoonlitCrystalBackgroundTile,
            (byte)_data.MoonlitCrystalCollision,
            _animationTick(),
            preserveRenderedTile: true);
        Visible = true;
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        InitializeNative();
        return ScreenTransitionPresentation.Visible;
    }

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns)
    {
        InitializeNative();
        if (!_hitPending) return;
        // partCode24 consumes its post-collision status on the following
        // physical PART visit. The spawned $82:$80 has a separate checked
        // INTERACTION allocation and runs at its own later slot.
        _hitPending = false;
        byte switchState = _runtime.ReadWramByte(AgesGameContent.SwitchStateAddress);
        _runtime.SetWramByte(AgesGameContent.SwitchStateAddress, (byte)(switchState ^ _record.SubId));
        _broken = true;
        _crystal.SetAnimation(1);
        _breakEffect = _createBreakEffect(Position.Floor());
        QueueRedraw();
    }

    public bool ApplySwordHit(
        Rect2 hitbox,
        Vector2 sourcePosition,
        int damage,
        EnemyKnockbackStrength knockbackStrength,
        ICollection<RoomEntitySpawn> spawns)
    {
        // COLLISIONEFFECT_26 invokes applyDamageToBothObjects. LINKDMG_1c
        // ORs the part's $08 contact bit into the sword without disabling it.
        return TryBreak(hitbox);
    }

    public bool ApplyItemCollision(
        RoomEntityItemCollision collision,
        Rect2 hitbox,
        Vector2 sourcePosition,
        int damage,
        ICollection<RoomEntitySpawn> spawns)
    {
        // partActiveCollisions row $24 is indexed by Part.id, not by
        // enemyCollisionMode $03. It accepts $19 but rejects $16 and $18.
        if (collision == RoomEntityItemCollision.SwordBeam)
        {
            TryBreak(hitbox);
        }
        return false;
    }

    public SeedHitResult ApplySeedHit(
        Rect2 hitbox,
        Vector2 sourcePosition,
        int seedItem,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (seedItem == ItemId.MysterySeed)
            throw new InvalidOperationException("PART_GROTTO_CRYSTAL requires Mystery's live collision type.");
        return new SeedSatchelDatabase(AssetRoot).TryGet(seedItem, out var seed)
            ? ApplySeedCollision(hitbox, sourcePosition, seed, seed.Collision & ObjectCollisionFlags.TypeMask, spawns).Effect
            : SeedHitResult.None;
    }

    public SeedCollisionResponse ApplySeedCollision(Rect2 hitbox, Vector2 sourcePosition,
        SeedRecord seed, int collisionType, ICollection<RoomEntitySpawn> spawns)
    {
        var collisions = ObjectCollisionDatabase.For(AssetRoot);
        if (!collisions.PartEnabled(NativePartId, collisionType) ||
            collisions.Effect(NativeCollisionMode, collisionType) != CollisionEffect.Effect20 ||
            !TryBreak(hitbox))
            return default;
        // effect20 disables the item's collision and publishes LINKDMG_24;
        // the seed's own next visit selects its ordinary impact animation.
        return new(true, seed.SeedItem == ItemId.MysterySeed ? SeedHitResult.ActivateRandomSeed : SeedHitResult.Activate, true);
    }

    private bool TryBreak(Rect2 hitbox)
    {
        if (!_nativeInitialized || _broken || _hitPending || !RoomEntityManager.ObjectCollisionXYOverlaps(CollisionBounds, hitbox))
            return false;
        _hitPending = true;
        return true;
    }

    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) =>
        SetTransitionDrawOffset(offset);

    public override void _Draw()
    {
        if (!Visible)
            return;
        DrawTexture(
            _crystal.CurrentTexture,
            _crystal.CurrentOffset + TransitionDrawOffset);
    }

    private EnemyAnimationPlayer Load(DungeonInteractionVisual visual)
    {
        var animation = new EnemyAnimationPlayer(this, visual.Animations.Length);
        animation.Load(
            EnemyVisualSource.LoadComposite(visual.Sprites, visual.AssetRoot),
            visual.Animations,
            visual.TileBase,
            visual.Palette,
            sourceGrayscaleInverted: visual.SourceGrayscaleInverted);
        return animation;
    }

    private static Vector2 Point(int packedPosition) => new(
        (packedPosition & 0x0f) * OracleRoomData.MetatileSize + 8,
        (packedPosition >> 4) * OracleRoomData.MetatileSize + 8);
}

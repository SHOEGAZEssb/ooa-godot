
namespace Oracles;

/// <summary>
/// PART_SEED_ON_TREE ($10). A sword hit knocks the seed toward Link when the
/// Seed Satchel is owned; landing or Link contact gives six seeds.
/// </summary>
internal partial class SeedOnTree : TransitionOffsetNode2D, ITerrainShadowSource
{
    private SeedTreeDatabase _database = null!;
    private SeedTreeController _controller = null!;
    private SeedTreeTypeRecord _type;
    private InventoryState? _inventory;
    private Action<int, string, Vector2> _messageRequested = null!;
    private Func<bool> _dialogueOpen = null!;
    private Action<int> _soundRequested = null!;
    private Texture2D _texture = null!;
    private Vector2 _textureOffset;
    private Vector2 _precisePosition;
    private int _zFixed;
    private int _speedZ;
    private int _angle;
    private bool _pendingSwordHit;
    private bool _collisionEnabled;
    private OracleRuntimeState _movementMemory = null!;


    internal SeedOnTreeState State { get; private set; }
    internal int SeedType => _type.Type;
    internal int Index { get; private set; }
    internal int SpeedZ => _speedZ;
    internal int Angle => _angle;
    internal bool CollisionEnabled => _collisionEnabled;
    internal bool NativeInitialized { get; private set; }
    // partCode10 state0 selects the subtype's actual imported OAM palette,
    // then objectSetVisiblec3 enables terrain effects and priority 3.
    int? ITerrainShadowSource.TerrainShadowZHigh => NativeInitialized ? _zFixed >> 8 : null;
    internal int NativeRenderOamFlags => _type.Palette;
    internal int NativeRenderVisibleFlags => 0xc0 | ObjectDrawPriority.ToVisibleBucket(ZIndex);
    internal Vector2 PrecisePosition => _precisePosition;
    internal int ZFixed => _zFixed;
    internal int CollisionZ => _zFixed >> 8;
    internal bool Finished => State == SeedOnTreeState.Finished;
    internal Rect2 CollisionBounds => new(
        Position - new Vector2(
            _database.CollisionRadiusX,
            _database.CollisionRadiusY),
        new Vector2(
            _database.CollisionRadiusX * 2,
            _database.CollisionRadiusY * 2));

    internal void Initialize(
        OracleRuntimeState memory,
        SeedTreeDatabase database,
        SeedTreeController controller,
        SeedTreeTypeRecord type,
        Vector2 position,
        int index,
        InventoryState? inventory,
        Action<int, string, Vector2> messageRequested,
        Func<bool> dialogueOpen,
        Action<int> soundRequested)
    {
        _movementMemory = memory;
        AssetRoot = database.AssetRoot;
        _database = database;
        _controller = controller;
        _type = type;
        Index = index;
        _inventory = inventory;
        _messageRequested = messageRequested;
        _dialogueOpen = dialogueOpen;
        _soundRequested = soundRequested;
        _precisePosition = position;
        Position = OracleObjectMath.ToPixelPosition(position);
        State = SeedOnTreeState.Perched;
        Visible = false;

        Image source = OracleGraphicsCache.LoadImage(
            AssetRoot + $"gfx/{database.Visual.Sprite}.png");
        AnimationDefinition animation =
            OracleGraphicsCache.GetAnimationDefinition(database.Visual.Animation);
        if (animation.Frames.Length == 0)
            throw new InvalidOperationException(
                "PART_SEED_ON_TREE has no imported animation frame.");
        (_texture, _textureOffset) = OracleOamCompositor.BuildPositionedOamTexture(
            source,
            animation.Frames[0].EncodedOam,
            type.TileBase,
            type.Palette,
            paletteOverride: null,
            sourceGrayscaleInverted: true);
    }

    internal void AdmitNativeStateZero()
    {
        if (NativeInitialized) return;
        NativeInitialized = true;
        _collisionEnabled = true;
        Visible = true;
    }

    internal void UpdateFrame(Player player)
    {
        if (!NativeInitialized) { AdmitNativeStateZero(); return; }
        if (_pendingSwordHit)
        {
            _pendingSwordHit = false;
            KnockOffTree(player);
            return;
        }
        switch (State)
        {
            case SeedOnTreeState.Fallen:
                if (LinkOverlaps(player))
                {
                    State = SeedOnTreeState.AwaitingCollection;
                    return;
                }

                Position = NativeObjectMovement.ApplySpeed(
                    _movementMemory, ref _precisePosition, _database.SpeedRaw, _angle);
                if (OracleObjectMath.UpdateSpeedZ(
                    ref _zFixed, ref _speedZ, _database.Gravity))
                {
                    // objectNegateAndHalveSpeedZ stops once downward speed is
                    // below one pixel/update; otherwise it performs one more
                    // half-height bounce.
                    if (_speedZ < 0x100)
                    {
                        State = SeedOnTreeState.AwaitingCollection;
                        return;
                    }
                    _speedZ = -_speedZ / 2;
                }
                QueueRedraw();
                return;

            case SeedOnTreeState.AwaitingCollection:
                Collect();
                return;

            case SeedOnTreeState.AwaitingIntroText:
                if (!_dialogueOpen())
                    FinishCollection();
                return;
        }
    }

    internal bool TryCollectWithSword(Rect2 hitbox)
    {
        if (State != SeedOnTreeState.Perched || _pendingSwordHit || !_collisionEnabled ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(CollisionBounds, hitbox)) return false;
        // COLLISIONEFFECT_23 sets health to zero after the part's visit.
        // partCode10 @dead consumes it on the next admitted visit.
        _pendingSwordHit = true;
        return true;
    }

    private void KnockOffTree(Player player)
    {
        _collisionEnabled = false;
        if (_inventory?.HasTreasure(
                TreasureId.SeedSatchel) != true)
        {
            // the original clears this part's collision before showing TX_0035.
            // It stays on the tree and is recreated on the next room parse.
            if (_controller.TryClaimNoSatchelMessage())
            {
                _messageRequested(
                    _database.NoSatchelTextId,
                    _database.Visual.NoSatchelMessage,
                    Position);
            }
            return;
        }

        _zFixed = 0;
        _speedZ = _database.InitialSpeedZ;
        _angle = OracleObjectMovement.Shared.RelativeAngle(Position, player.ActiveLinkObjectPosition);
        State = SeedOnTreeState.Fallen;
    }

    private bool LinkOverlaps(Player player) =>
        NativeLinkObjectContact.TouchingNotDeadOrGrabbing(_movementMemory, player, CollisionBounds, CollisionZ);

    private void Collect()
    {
        if (_inventory is null)
        {
            FinishCollection();
            return;
        }

        bool firstOfType = !_inventory.HasTreasure(_type.TreasureId);
        if (firstOfType)
        {
            State = SeedOnTreeState.AwaitingIntroText;
            _messageRequested(
                _type.IntroTextId,
                _type.IntroMessage,
                Position);
        }
        _inventory.GiveTreasure(
            _type.TreasureId,
            _database.TreasureParameter);
        _soundRequested(_database.CollectionSound);
        // state4/substate1 keeps the native seed until the introductory
        // text closes; only the delete visit retires its visible part.
        if (!firstOfType)
            FinishCollection();
    }

    private void FinishCollection()
    {
        if (Finished)
            return;
        Visible = false;
        State = SeedOnTreeState.Finished;
        _controller.NotifyChildCollected();
    }

    public override void _Draw()
    {
        if (!Visible)
            return;
        DrawTexture(
            _texture,
            _textureOffset +
                new Vector2(0, _zFixed >> 8) +
                TransitionDrawOffset);
        if (GetGroundTerrainEffect(((ITerrainShadowSource)this).TerrainShadowZHigh) is { } terrain)
            DrawTexture(terrain.Texture, terrain.Offset + SourceOamDrawOffset);
    }
}

internal enum SeedOnTreeState
{
    Perched,
    Fallen,
    AwaitingCollection,
    AwaitingIntroText,
    Finished
}

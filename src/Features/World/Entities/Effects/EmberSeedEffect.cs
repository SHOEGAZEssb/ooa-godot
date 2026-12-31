
namespace Oracles;

/// <summary>
/// Satchel child for Ember ($20), Scent ($21), Gale ($23) and Mystery ($24) seeds. The first update only
/// initializes.
/// </summary>
public partial class EmberSeedEffect : TransitionOffsetNode2D, ITerrainShadowSource
{

    private SeedRecord _record;
    private OracleRoomData _room = null!;
    private BreakableTileDatabase _breakables = null!;
    private Action<int> _playSound = null!;
    private Action<Vector2, HazardType> _enteredHazard = null!;
    private Action<Vector2, ObjectFellInHoleKind> _objectFellInHole = null!;
    private Action _roomTileChanged = null!;
    private Func<long> _animationTick = null!;
    private Func<int, int?> _decideBreakableDrop = null!;
    private Func<Vector2I, int?>? _linkedRoomNeighbor;
    private OracleSaveData? _saveData;
    private int _group;
    private AnimationFrameDefinition[] _frames = null!;
    private AnimationFrameDefinition[] _flyingFrames = null!;
    private AnimationFrameDefinition[] _effectFrames = null!;
    private Texture2D[] _flyingTextures = null!;
    private Texture2D[] _effectTextures = null!;
    private Texture2D[] _collisionEffectTextures = null!;
    private Vector2 _precisePosition;
    private OracleRuntimeState _movementMemory = null!;
    private EmberState _state;
    private int _zFixed;
    private int _speedZ;
    private int _flameCounter;
    private int _frameIndex;
    private int _frameCounter;
    private int _loopStart;
    private int _effectLoopStart;
    private int _mysteryEffect;
    private Func<int>? _mysteryEffectSource;
    private bool _collisionEnabled;
    private bool _scentPublished;
    private ISeedBurnTarget? _burnTarget;
    private SeedLaunchKind _launchKind;
    private ItemTilePassage? _slingshotPassage;
    private Func<Vector2, Vector2>? _toScreen;
    private int _slingshotAngle;
    private int _angle;
    private int _bouncesRemaining;
    private SeedShooterRecord _shooter;
    // collisionEffect2a stores the PART index in Item.knockbackCounter.
    // Separation never clears it; func_50f4's unchanged-angle path does.
    private ISeedBounceTarget? _lastBounceTarget;
    private bool _skipShooterTerrainCollision;
    private bool _collisionUpdatePending;
    private bool _retainedHitSignal;
    private SeedHitResult _pendingNativeCollision;
    internal bool HasPendingNativeCollision => _pendingNativeCollision != SeedHitResult.None;
    private ItemCliffDatabase? _itemCliffs;
    private byte _shooterElevation;
    private int _lastShooterTilePosition;
    private byte _lastShooterTile;

    public bool Finished => _state == EmberState.Finished;
    internal EmberState State => _state;
    internal bool IsBurningEnemy => _state == EmberState.Burning && _burnTarget is not null;
    internal int ElapsedFrames { get; private set; }
    internal int ZFixed => _zFixed;
    internal int SpeedZ => _speedZ;
    internal int FlameCounter => _flameCounter;
    internal int AnimationFrame => _frameIndex;
    internal int NativeAnimationCounter => _frameCounter;
    internal int NativeAnimationParameter => _frames[_frameIndex].Parameter;
    internal Vector2 PrecisePosition => _precisePosition;
    internal bool CollisionEnabled =>
        _collisionEnabled && !Finished && _state != EmberState.Initializing;
    internal int CollisionZ => _zFixed >> 8;
    internal SeedLaunchKind LaunchKind => _launchKind;
    internal int Angle => _angle;
    internal int NativeAngle => _launchKind == SeedLaunchKind.Slingshot ? _slingshotAngle : _angle < 0 ? 0xff : _angle * 4;
    internal int BouncesRemaining => _bouncesRemaining;
    internal byte ShooterElevation => _shooterElevation;
    internal int SeedItem => _record.SeedItem;
    internal int? NativePlanarSpeed => _state == EmberState.Flying && NativeAngle != 0xff
        ? _launchKind == SeedLaunchKind.Shooter ? _shooter.SpeedRaw :
            _launchKind == SeedLaunchKind.Slingshot ? ObjectSpeed.Speed300 : _record.SpeedRaw
        : null;
    internal int NativeState => _state switch
    {
        EmberState.Initializing => 0,
        EmberState.Flying => 1,
        EmberState.Scent => 2,
        EmberState.Gale => _galeLanded ? 2 : 3,
        _ => 3
    };
    internal int NativeRenderOamFlags => _state switch
    {
        EmberState.Gale => _galePalette,
        EmberState.Burning or EmberState.Mystery or EmberState.Scent => _record.FlameOamFlags,
        EmberState.Dissipating => _record.CollisionEffectOamFlags,
        _ => _record.Palette // both imported itemData tables use bank zero
    };
    private bool _nativeScrollVisibilityCleared;
    private bool NativeTerrainEffectsEnabled => !_nativeScrollVisibilityCleared &&
        _state is EmberState.Flying or EmberState.Dissipating;
    internal override void ClearNativeScrollVisibility()
    {
        base.ClearNativeScrollVisibility();
        // Native draw rejection for outgoing enabled$02 clears the entire
        // visible byte, not just the sprite's bit7. Later flicker toggles
        // only bit7 until a handler explicitly selects a new draw mode.
        _nativeScrollVisibilityCleared = true;
    }
    int? ITerrainShadowSource.TerrainShadowZHigh => NativeTerrainEffectsEnabled ? _zFixed >> 8 : null;
    internal int NativeRenderVisibleFlags => (Visible ? 0x80 : 0) |
        (_nativeScrollVisibilityCleared ? 0 :
            (NativeTerrainEffectsEnabled ? 0x40 : 0) | ObjectDrawPriority.ToVisibleBucket(ZIndex));
    internal SeedRecord Record => _record;
    internal int CollisionType => (_record.Collision & ObjectCollisionFlags.TypeMask) +
        (_record.SeedItem == ItemId.MysterySeed ? 1 + _mysteryEffect : 0);
    internal Vector2? ScentTarget =>
        _state == EmberState.Scent && _scentPublished
            ? _precisePosition
            : null;
    internal int MysteryEffect => _mysteryEffect;
    internal ulong FlameTextureHashForValidation(int frame) =>
        OracleGraphicsCache.PixelHash(_effectTextures[frame].GetImage());
    internal ulong FlyingTextureHashForValidation(int frame) =>
        OracleGraphicsCache.PixelHash(_flyingTextures[frame].GetImage());
    internal Rect2 CollisionBounds => new(
        Position - new Vector2(_record.CollisionRadiusX, _record.CollisionRadiusY),
        new Vector2(_record.CollisionRadiusX * 2, _record.CollisionRadiusY * 2));

    internal void Initialize(
        OracleRuntimeState memory,
        SeedRecord record,
        OracleRoomData room,
        BreakableTileDatabase breakables,
        Vector2 linkPosition,
        Vector2I direction,
        Action<int> playSound,
        Action<Vector2, HazardType> enteredHazard,
        Action roomTileChanged,
        Func<long> animationTick,
        Func<int, int?> decideBreakableDrop,
        OracleSaveData? saveData,
        int group,
        Func<Vector2I, int?>? linkedRoomNeighbor = null,
        int mysteryEffect = 0,
        Action<Vector2, ObjectFellInHoleKind>? objectFellInHole = null,
        SeedLaunchKind launchKind = SeedLaunchKind.Satchel,
        int angle = ObjectAngle.Up,
        int linkZFixed = 0,
        Func<int>? mysteryEffectSource = null, Func<Vector2, Vector2>? toScreen = null)
    {
        _movementMemory = memory;
        if (record.AssetRoot != breakables.AssetRoot || room.AssetRoot != record.AssetRoot)
            throw new ArgumentException("Seed child requires its selected room, terrain and native seed record.");
        AssetRoot = breakables.AssetRoot;
        _record = record;
        _room = room;
        _breakables = breakables;
        _playSound = playSound;
        _enteredHazard = enteredHazard;
        _objectFellInHole = objectFellInHole ?? ((_, _) => { });
        _roomTileChanged = roomTileChanged;
        _animationTick = animationTick;
        _decideBreakableDrop = decideBreakableDrop;
        _linkedRoomNeighbor = linkedRoomNeighbor;
        _saveData = saveData;
        _group = group;
        _launchKind = launchKind;
        if (launchKind == SeedLaunchKind.Slingshot)
        {
            _slingshotAngle = angle;
            _slingshotPassage = new(AssetRoot);
            _toScreen = toScreen ?? throw new ArgumentNullException(nameof(toScreen));
        }
        _angle = launchKind == SeedLaunchKind.Shooter ? angle : DirectionAngle(direction) / 4;
        // seeds.s state 0 overrides a Satchel Gale's angle with $ff, which
        // objectApplySpeed treats as stationary independently of speed.
        if (launchKind == SeedLaunchKind.Satchel && record.SeedItem == ItemId.GaleSeed)
            _angle = -1;
        _shooter = launchKind == SeedLaunchKind.Shooter ? SeedShooterRecord.Load(AssetRoot) : default;
        _itemCliffs = launchKind == SeedLaunchKind.Shooter ? new ItemCliffDatabase(AssetRoot) : null;
        _shooterElevation = 0;
        _lastShooterTilePosition = 0;
        _lastShooterTile = 0;
        if (launchKind == SeedLaunchKind.Shooter && angle is < 0 or > 7)
            throw new ArgumentOutOfRangeException(nameof(angle));
        // Ages initializes Item.var34 even for Satchel; Seasons leaves it zero.
        _bouncesRemaining = record.InitialBounces;
        if (record.SeedItem == ItemId.MysterySeed && mysteryEffect is < 0 or > 3)
            throw new ArgumentOutOfRangeException(nameof(mysteryEffect));
        _mysteryEffectSource = record.SeedItem == ItemId.MysterySeed ? mysteryEffectSource : null;
        _mysteryEffect = record.SeedItem == ItemId.MysterySeed && mysteryEffectSource is null ? mysteryEffect : -1;
        _precisePosition = linkPosition +
            (launchKind == SeedLaunchKind.Shooter
                ? _shooter.Offsets[angle]
                : record.Offset(direction));
        Position = OracleObjectMath.ToPixelPosition(_precisePosition);
        _zFixed = ((launchKind == SeedLaunchKind.Shooter ? -2 : record.InitialZ) << 8) + linkZFixed;
        // seeds.s state 0 sets speedZ to $ffe0 before dispatching either launch.
        _speedZ = record.SpeedZ;
        _collisionEnabled = true;

        LoadSeedGraphics(record);
        Visible = false;
        QueueRedraw();
    }

    private void LoadSeedGraphics(SeedRecord record)
    {
        _record = record;
        AnimationDefinition animation =
            OracleGraphicsCache.GetAnimationDefinition(record.Animation);
        AnimationDefinition effectAnimation =
            OracleGraphicsCache.GetAnimationDefinition(record.EffectAnimation);
        _flyingFrames = animation.Frames;
        _effectFrames = effectAnimation.Frames;
        _frames = _flyingFrames;
        _loopStart = animation.LoopStart;
        _effectLoopStart = effectAnimation.LoopStart;
        if (_flyingFrames.Length == 0 || _effectFrames.Length == 0)
            throw new InvalidOperationException(
                $"{record.Source} imported an empty active-seed animation.");
        _frameCounter = _frames[0].Duration;
        _frameIndex = 0;

        Image flyingSource = OracleGraphicsCache.LoadImage(
            AssetRoot + $"gfx/{record.Sprite}.png");
        Image flameSource = OracleGraphicsCache.LoadImage(
            AssetRoot + $"gfx/{record.FlameSprite}.png");
        _flyingTextures = OracleGraphicsCache.BuildAnimationTextures(
            flyingSource, _flyingFrames, record.TileBase, record.Palette);
        _effectTextures = OracleGraphicsCache.BuildAnimationTextures(
            flameSource, _effectFrames, record.FlameTileBase, record.FlamePalette);
        _collisionEffectTextures = OracleGraphicsCache.BuildAnimationTextures(
            flameSource,
            _flyingFrames,
            record.CollisionEffectTileBase,
            record.CollisionEffectPalette);
        if (record.SeedItem == ItemId.GaleSeed)
            InitializeGaleTextures(flameSource);
    }

    internal void UpdateFrame(ICollection<RoomEntitySpawn> spawns) =>
        UpdateFrame(ElapsedFrames + 1, spawns);

    internal void UpdateFrame(
        int globalFrameCounter,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished)
            return;
        ElapsedFrames++;
        if (HasPendingNativeCollision)
        {
            SeedHitResult response = _pendingNativeCollision;
            _pendingNativeCollision = SeedHitResult.None;
            if (_state == EmberState.Burning && _burnTarget is null && response == SeedHitResult.Activate)
            {
                // emberSeedBurn consumes the already-published Item.var2a
                // after its counter and animation advance, not instead of them.
                _retainedHitSignal = true;
                _collisionEnabled = false;
                UpdateBurning(spawns);
                return;
            }
            ActivateCollision(response, null, null, spawns, beforeItemUpdate: false);
            return;
        }
        // the pre-movement collision already executed state1's itemAnimate
        // and transition. State3 begins on the next item dispatch.
        if (_collisionUpdatePending) { _collisionUpdatePending = false; return; }
        if (_state == EmberState.Gale)
        {
            UpdateGale();
            return;
        }
        if (_state == EmberState.Initializing)
        {
            // seeds.s draws RNG in state 0, after earlier physical item slots.
            if (_mysteryEffectSource is { } nextRandom)
            {
                _mysteryEffect = nextRandom() & 3;
                _mysteryEffectSource = null;
            }
            _state = EmberState.Flying;
            _nativeScrollVisibilityCleared = false;
            ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex; // seeds.s: objectSetVisiblec1.
            Visible = true;
            QueueRedraw();
            return;
        }
        if (_state == EmberState.Burning)
        {
            UpdateBurning(spawns);
            return;
        }
        if (_state == EmberState.Mystery)
        {
            UpdateDissipating();
            return;
        }
        if (_state == EmberState.Dissipating)
        {
            UpdateDissipating();
            return;
        }
        if (_state == EmberState.Scent)
        {
            UpdateScent(globalFrameCounter);
            return;
        }

        if (_launchKind == SeedLaunchKind.Slingshot)
        {
            // slingshotCheckCanPassSolidTile runs before objectCheckWithinScreenBoundary.
            if (!_skipShooterTerrainCollision && WithinRoomBoundary(Position) && _room.IsSolid(Position) &&
                !_slingshotPassage!.CanPass(_room, Position, NativeAngle))
            {
                ActivateShooterSeed(spawns);
                return;
            }
            _skipShooterTerrainCollision = false;
            Vector2 screen = _toScreen!(Position);
            const int margin = 7, extent = 2 * margin + 1;
            if (unchecked((byte)((int)screen.X + margin)) >= OracleRoomData.ViewportWidth + extent ||
                unchecked((byte)((int)screen.Y + margin)) >= OracleRoomData.ViewportHeight + extent)
            {
                Finish();
                return;
            }
            Position = NativeObjectMovement.ApplySpeed(_movementMemory, ref _precisePosition, ObjectSpeed.Speed300, NativeAngle);
            QueueRedraw();
            return;
        }
        if (_launchKind == SeedLaunchKind.Shooter)
        {
            UpdateShooter(spawns);
            return;
        }

        if (!WithinRoomBoundary(_precisePosition))
        {
            Finish();
            return;
        }

        Position = NativeObjectMovement.ApplySpeed(
            _movementMemory,
            ref _precisePosition,
            _record.SpeedRaw,
            NativeAngle);
        if (_skipShooterTerrainCollision)
        {
            // seedItemState1 jumps directly to @updatePosition after a
            // reflector collision, bypassing satchel gravity for this update.
            _skipShooterTerrainCollision = false;
            QueueRedraw();
            return;
        }
        bool landed = OracleObjectMath.UpdateSpeedZ(
            ref _zFixed, ref _speedZ, _record.Gravity);
        if (!landed)
        {
            QueueRedraw();
            return;
        }

        HazardType hazard = _room.GetTerrainInfo(Position).Hazard;
        if (hazard != HazardType.None)
        {
            if (hazard is HazardType.Water or HazardType.Lava)
                _enteredHazard(Position, hazard);
            else if (hazard == HazardType.Hole)
                _objectFellInHole(Position, SeedHoleKind());
            Finish();
            return;
        }

        _playSound(_record.LandingSound);
        AdvanceAnimation();
        switch (_record.SeedItem)
        {
            case ItemId.EmberSeed:
                BeginBurning();
                break;
            case ItemId.ScentSeed:
                BeginScent();
                break;
            case ItemId.PegasusSeed:
                Finish();
                break;
            case ItemId.GaleSeed:
                TryBreakTile(spawns);
                BeginGale(landed: true);
                break;
            case ItemId.MysterySeed:
                BeginMystery();
                break;
            default:
                throw new InvalidOperationException(
                    $"Unsupported active seed ITEM ${_record.SeedItem:x2} landed.");
        }
    }

    internal void QueueNativeCollision(SeedCollisionResponse response)
    {
        _pendingNativeCollision = response.Effect;
        if (response.DisableCollision) _collisionEnabled = false;
    }

    internal void OnCollision(
        SeedHitResult result,
        ISeedBurnTarget? burnTarget = null,
        ISeedBounceTarget? bounceTarget = null,
        ICollection<RoomEntitySpawn>? spawns = null,
        bool beforeItemUpdate = false)
    {
        if (!CollisionEnabled || result == SeedHitResult.None)
            return;
        ActivateCollision(result, burnTarget, bounceTarget, spawns, beforeItemUpdate);
    }

    private void ActivateCollision(SeedHitResult result, ISeedBurnTarget? burnTarget,
        ISeedBounceTarget? bounceTarget, ICollection<RoomEntitySpawn>? spawns, bool beforeItemUpdate)
    {
        bool wall = result == SeedHitResult.Bounce;
        if (wall)
        {
            if (bounceTarget is null)
                throw new ArgumentNullException(nameof(bounceTarget));
            if (ReferenceEquals(_lastBounceTarget, bounceTarget)) return;
            if (_state != EmberState.Flying)
            {
                _lastBounceTarget = bounceTarget;
                // only seedItemState1 dispatches func_50f4. A live Ember
                // flame consumes the contact after counter/animation; other
                // effect states keep their ordinary animation dispatch.
                if (_state == EmberState.Burning && _burnTarget is null)
                    _retainedHitSignal = true;
                return;
            }
            // vanilla func_50f4 has no subid gate: Satchel seeds reflect too.
            BounceFrom(bounceTarget, spawns);
            _collisionUpdatePending = beforeItemUpdate && _record.SeedItem != ItemId.GaleSeed && _state != EmberState.Flying;
            return;
        }
        // commonCode1.s:itemUpdateDamageToApply leaves Item.var2a intact.
        // A contacted Ember flame keeps seeing that signal after state1's
        // activation, and deletes on its animation parameter $80 update.
        _retainedHitSignal = true;
        _collisionEnabled = false;
        if (result == SeedHitResult.Consume)
        {
            Finish();
            return;
        }
        if (result == SeedHitResult.ActivateRandomSeed)
        {
            if (_record.SeedItem != ItemId.MysterySeed || _state != EmberState.Flying)
                throw new InvalidOperationException("seeds.s @mysteryCollidedWithEnemy requires a flying ITEM24.");
            // the first @seedCollidedWithEnemy animates Mystery, then changes
            // Item.id and reloads attributes/animation. Its recursive dispatch
            // animates the selected seed once before entering that effect.
            AdvanceAnimation();
            if (!new SeedSatchelDatabase(AssetRoot).TryGet(0x20 + _mysteryEffect, out SeedRecord selected))
                throw new InvalidOperationException($"Missing Mystery-selected ITEM ${0x20 + _mysteryEffect:x2}.");
            LoadSeedGraphics(selected);
            result = SeedHitResult.Activate;
        }
        _collisionUpdatePending = beforeItemUpdate && _state == EmberState.Flying && _record.SeedItem != ItemId.GaleSeed;
        if (_record.SeedItem == ItemId.GaleSeed)
        {
            AdvanceAnimation();
            if (wall) TryBreakTile(spawns ?? throw new InvalidOperationException("Gale reflector activation requires the item-phase spawn collector."));
            BeginGale(landed: false, wall: wall);
            _galeCollisionPending = beforeItemUpdate;
            return;
        }
        if (_record.SeedItem == ItemId.MysterySeed)
        {
            if (_state == EmberState.Flying)
                AdvanceAnimation();
            BeginMystery();
            return;
        }
        if (_record.SeedItem is ItemId.ScentSeed or ItemId.PegasusSeed)
        {
            if (_state == EmberState.Flying)
                AdvanceAnimation();
            BeginDissipating();
            return;
        }
        if (burnTarget is not null)
        {
            bool wasFlying = _state == EmberState.Flying;
            if (wasFlying)
            {
                // seedItemState1 performs one itemAnimate call before
                // COLLISIONEFFECT_BURN.
                AdvanceAnimation();
            }
            BeginEnemyBurn(burnTarget, playSound: wasFlying);
            return;
        }
        if (_state == EmberState.Flying)
        {
            // seedItemState1 branches to @seedCollidedWithEnemy before its
            // movement and performs this one itemAnimate call there.
            AdvanceAnimation();
            BeginBurning();
            return;
        }
        // emberSeedBurn already animated before itemUpdateDamageToApply. Its
        // parameter-$80 frame deletes the contacted flame immediately.
        if ((_frames[_frameIndex].Parameter & 0x80) != 0)
            Finish();
    }

    public override void _Draw()
    {
        if (Finished || !Visible)
            return;
        Texture2D texture = _state switch
        {
            EmberState.Gale => _galeTextures[_galePalette & 3][_frameIndex],
            EmberState.Burning or EmberState.Mystery or EmberState.Scent =>
                _effectTextures[_frameIndex],
            EmberState.Dissipating => _collisionEffectTextures[_frameIndex],
            _ => _flyingTextures[_frameIndex]
        };
        DrawTexture(texture,
            new Vector2(-16, -16 + (_zFixed >> 8)) + TransitionDrawOffset);
    }

    private void BeginBurning()
    {
        _nativeScrollVisibilityCleared = false;
        ZIndex = ObjectDrawPriority.BehindLinkZIndex; // @emberStandard: visible82.
        _state = EmberState.Burning;
        _flameCounter = _record.FlameCounter;
        _playSound(_record.FlameSound);
        QueueRedraw();
    }

    private void BeginMystery()
    {
        _nativeScrollVisibilityCleared = false;
        ZIndex = ObjectDrawPriority.BehindLinkZIndex; // @mysteryStandard: visible82.
        _state = EmberState.Mystery;
        _collisionEnabled = false;
        _playSound(_record.FlameSound);
        QueueRedraw();
    }

    private void BeginScent()
    {
        _state = EmberState.Scent;
        // @scentLanded calls objectSetVisible83. Source priority 3 is the
        // fixed low-priority group, below normal Link and priority-2 enemies.
        _nativeScrollVisibilityCleared = false;
        ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex;
        _scentPublished = false;
        _collisionEnabled = false;
        _flameCounter = _record.FlameCounter;
        _frames = _effectFrames;
        _loopStart = _effectLoopStart;
        _frameIndex = 0;
        _frameCounter = _frames[0].Duration;
        _playSound(_record.FlameSound);
        QueueRedraw();
    }

    private void BeginDissipating()
    {
        _state = EmberState.Dissipating;
        _collisionEnabled = false;
        _flameCounter = _record.CollisionEffectCounter;
        _playSound(_record.CollisionEffectSound);
        QueueRedraw();
    }

    private void UpdateDissipating()
    {
        AdvanceAnimation();
        if ((_frames[_frameIndex].Parameter & 0x80) != 0)
        {
            Finish();
            return;
        }
        QueueRedraw();
    }

    private void UpdateScent(int globalFrameCounter)
    {
        // scentSeedSmell decrements its $96 counter only on even global
        // updates. The zero update deletes before publishing
        // wScentSeedActive, so enemies stop following it immediately.
        if ((globalFrameCounter & 1) == 0)
        {
            _flameCounter--;
            if (_flameCounter == 0)
            {
                Finish();
                return;
            }
        }

        if (_flameCounter < 0x1e)
            Visible = !Visible;

        AdvanceAnimation();
        HazardType hazard = _room.GetTerrainInfo(Position).Hazard;
        if (hazard != HazardType.None)
        {
            if (hazard is HazardType.Water or HazardType.Lava)
                _enteredHazard(Position, hazard);
            else if (hazard == HazardType.Hole)
                _objectFellInHole(Position, ObjectFellInHoleKind.ScentSeed);
            Finish();
            return;
        }
        _scentPublished = true;
        QueueRedraw();
    }

    private void BeginEnemyBurn(ISeedBurnTarget target, bool playSound)
    {
        _nativeScrollVisibilityCleared = false;
        ZIndex = ObjectDrawPriority.FixedHighPriorityZIndex; // PART_BURNING_ENEMY: visible80.
        _burnTarget = target;
        _state = EmberState.Burning;
        // PART_BURNING_ENEMY $12 initializes counter1 to 59. Its final
        // update restores the post-hit health and releases the target.
        _flameCounter = 59;
        _zFixed = 0;
        FollowBurnTarget();
        if (playSound)
            _playSound(_record.FlameSound);
        QueueRedraw();
    }

    private void UpdateBurning(ICollection<RoomEntitySpawn> spawns)
    {
        if (_burnTarget is not null)
        {
            if (!_burnTarget.IsSeedBurning)
            {
                Finish();
                return;
            }
            FollowBurnTarget();
        }
        _flameCounter--;
        if (_flameCounter == 0)
        {
            if (_burnTarget is null)
                TryBreakTile(spawns);
            else
                _burnTarget.CompleteSeedBurn(spawns);
            Finish();
            return;
        }
        AdvanceAnimation();
        if (_burnTarget is null && _retainedHitSignal)
        {
            _collisionEnabled = false;
            if ((_frames[_frameIndex].Parameter & 0x80) != 0)
            {
                Finish();
                return;
            }
        }
        if (_zFixed != 0)
        {
            OracleObjectMath.UpdateSpeedZ(
                ref _zFixed, ref _speedZ, _record.Gravity);
            QueueRedraw();
            return;
        }
        if ((_frames[_frameIndex].Parameter & 0x40) != 0 &&
            _room.GetTerrainInfo(Position).Hazard is
                HazardType.Water or HazardType.Lava)
        {
            Finish();
            return;
        }
        QueueRedraw();
    }

    private void FollowBurnTarget()
    {
        if (_burnTarget is null)
            return;
        _precisePosition = _burnTarget.SeedBurnPosition;
        Position = OracleObjectMath.ToPixelPosition(_precisePosition);
    }

    private void TryBreakTile(ICollection<RoomEntitySpawn> spawns)
    {
        if (_breakables.TryBreak(
                _room,
                _record.SeedItem == ItemId.GaleSeed ? 0x0d : BreakableTileDatabase.SourceEmberSeed,
                Position,
                _saveData,
                _group,
                _animationTick,
                _linkedRoomNeighbor,
                out BreakableTileBreak result) !=
            BreakableTileBreakStatus.Broken)
        {
            return;
        }
        result.ApplyCommonEffects(
            _playSound,
            _decideBreakableDrop,
            spawns,
            _movementMemory);
        _roomTileChanged();
    }

    private void UpdateShooter(ICollection<RoomEntitySpawn> spawns)
    {
        if (!WithinRoomBoundary(_precisePosition))
        {
            Finish();
            return;
        }

        if (_skipShooterTerrainCollision)
        {
            _skipShooterTerrainCollision = false;
            MoveShooterSeed();
            QueueRedraw();
            return;
        }

        // seedItemUpdateBouncing inspects the seed's current tile and
        // direction-edge probes before objectApplySpeed. The seed entered this
        // tile on the previous update, so itemUpdateDamageToApply gets the
        // first chance to hit an orb, switch, or seed reflector above.
        byte tile = _room.GetMetatile(_precisePosition);
        if (_shooter.DoesNotBounce(_room, tile))
        {
            ActivateShooterSeed(spawns);
            return;
        }

        bool diagonal = (_angle & 1) != 0;
        bool hitX = false;
        bool hitY = false;
        if (diagonal)
        {
            int probeX = _angle is 1 or 3 ? 3 : -4;
            int probeY = _angle is 3 or 5 ? 3 : -4;
            hitY = ShooterDiagonalTileBlocks(
                _precisePosition + new Vector2(0, probeY));
            hitX = ShooterDiagonalTileBlocks(
                _precisePosition + new Vector2(probeX, 0));
            // diagonal probes predict elevation without changing it. The
            // source then commits only the current tile and ignores its Z flag.
            CanPassCurrentShooterTile();
        }
        else
        {
            // the cardinal branch calls objectCheckTileCollision_allowHoles,
            // which tests the object's current Y/X rather than an edge probe.
            bool hit = _room.IsSolid(_precisePosition) && !CanPassCurrentShooterTile();
            hitX = hit;
            hitY = hit;
        }
        if (!hitX && !hitY)
        {
            MoveShooterSeed();
            QueueRedraw();
            return;
        }

        _bouncesRemaining--;
        if (_bouncesRemaining == 0)
        {
            ActivateShooterSeed(spawns);
            return;
        }
        if (hitX && hitY)
            _angle = (_angle + 4) & 7;
        else if (hitX)
            _angle = (8 - _angle) & 7;
        else
            _angle = (4 - _angle) & 7;
        // seedItemUpdateBouncing returns with Z set after choosing the new
        // angle, then seedItemState1 immediately reaches objectApplySpeed.
        // Moving on this same update takes the seed back out of the collided
        // tile; leaving it there consumes the remaining bounces in place.
        MoveShooterSeed();
        QueueRedraw();
    }

    private void MoveShooterSeed() => Position =
        NativeObjectMovement.ApplySpeed(
            _movementMemory, ref _precisePosition, _shooter.SpeedRaw, NativeAngle);

    private void BounceFrom(ISeedBounceTarget target, ICollection<RoomEntitySpawn>? spawns)
    {
        if (ReferenceEquals(_lastBounceTarget, target))
            return;
        _lastBounceTarget = target;

        int reflectedAngle =
            ((target.SeedBounceOrientation & 0x03) * 2 - _angle) & 0x07;
        if (reflectedAngle == _angle)
        {
            // func_50f4 clears knockbackCounter when the reflector returns
            // the seed's existing direction, allowing normal movement.
            _lastBounceTarget = null;
            _skipShooterTerrainCollision = true;
            return;
        }

        _bouncesRemaining--;
        if (_bouncesRemaining == 0)
        {
            ActivateShooterSeed(spawns);
            return;
        }

        _angle = reflectedAngle;
        _skipShooterTerrainCollision = true;
    }

    private void ActivateShooterSeed(ICollection<RoomEntitySpawn>? spawns = null)
    {
        // the wall path retains Ember's collisionType; each other seed's
        // activation handler clears it. Enemy collisions clear it separately.
        // @seedCollidedWithWall performs exactly one itemAnimate call. The
        // moving shooter path itself never animates the seed.
        AdvanceAnimation();
        switch (_record.SeedItem)
        {
            case ItemId.EmberSeed:
                BeginBurning();
                break;
            case ItemId.ScentSeed:
            case ItemId.PegasusSeed:
                BeginDissipating();
                break;
            case ItemId.GaleSeed:
                TryBreakTile(spawns ?? throw new InvalidOperationException("Gale wall activation requires the item-phase spawn collector."));
                BeginGale(landed: false, wall: true);
                break;
            case ItemId.MysterySeed:
                BeginMystery();
                break;
            default:
                Finish();
                break;
        }
    }

    private bool ShooterDiagonalTileBlocks(Vector2 point)
    {
        if (!_room.IsSolid(point) || _shooter.DoesNotBounce(_room, _room.GetMetatile(point)))
            return false;
        return !TryShooterTileDelta(point, out byte delta) ||
            delta != 0 && ((_shooterElevation + delta) & 0x80) != 0;
    }

    private bool TryShooterTileDelta(Vector2 point, out byte delta)
    {
        delta = 0;
        return _shooter.CanPassSolidTile(_room, point) ||
            _itemCliffs!.TryGetDelta(_room.ActiveCollisions,
                _room.GetMetatile(point), _angle, out delta);
    }

    private bool CanPassCurrentShooterTile()
    {
        int packed = _room.GetPackedPosition(_precisePosition);
        byte tile = _room.GetMetatile(_precisePosition);
        if (packed == _lastShooterTilePosition && tile == _lastShooterTile)
            return true;
        _lastShooterTilePosition = packed;
        _lastShooterTile = tile;
        if (TryShooterTileDelta(_precisePosition, out byte delta))
        {
            if (delta == 0)
                return true;
            // itemCheckCanPassSolidTile writes var3e before testing its sign;
            // even a rejected uphill crossing retains the wrapped negative byte.
            _shooterElevation = unchecked((byte)(_shooterElevation + delta));
            if ((_shooterElevation & 0x80) == 0)
                return true;
        }
        _lastShooterTilePosition = 0xff;
        _lastShooterTile = 0xff;
        return false;
    }

    private void AdvanceAnimation()
    {
        _frameCounter--;
        if (_frameCounter > 0)
            return;
        _frameIndex++;
        if (_frameIndex >= _frames.Length)
            _frameIndex = Math.Clamp(_loopStart, 0, _frames.Length - 1);
        _frameCounter = _frames[_frameIndex].Duration;
    }

    private ObjectFellInHoleKind SeedHoleKind() => _record.SeedItem switch
    {
        ItemId.EmberSeed => ObjectFellInHoleKind.EmberSeed,
        ItemId.ScentSeed => ObjectFellInHoleKind.ScentSeed,
        ItemId.GaleSeed => ObjectFellInHoleKind.GaleSeed,
        ItemId.MysterySeed => ObjectFellInHoleKind.MysterySeed,
        _ => throw new InvalidOperationException(
            $"Unsupported hole reaction for ITEM ${_record.SeedItem:x2}.")
    };

    private bool WithinRoomBoundary(Vector2 point) =>
        point.X >= 0 && point.X < _room.Width &&
        point.Y >= 0 && point.Y < _room.Height;

    private static int DirectionAngle(Vector2I direction) => direction == Vector2I.Up
        ? 0x00 : direction == Vector2I.Right ? 0x08
        : direction == Vector2I.Down ? 0x10
        : direction == Vector2I.Left ? 0x18
        : throw new ArgumentOutOfRangeException(nameof(direction));

    private void Finish()
    {
        _state = EmberState.Finished;
        _scentPublished = false;
        _collisionEnabled = false;
        Visible = false;
    }
}

internal enum EmberState
{
    Initializing,
    Flying,
    Burning,
    Mystery,
    Scent,
    Dissipating,
    Gale,
    Finished
}

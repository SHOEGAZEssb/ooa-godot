
namespace Oracles;

/// <summary>
/// ITEM_BOMB ($03) child actor. Fuse animation, weight-0 throwing, bounce,
/// hazard deletion, explosion collision, and nine ordered tile probes all
/// advance on the original 60 Hz room-entity update.
/// </summary>
public partial class BombEffect : TransitionOffsetNode2D, ITerrainShadowSource
{
    private BraceletGrabGeometry? _grabGeometry;
    private BraceletGrabGeometry GrabGeometry => _grabGeometry ??= new(AssetRoot);
    // bombs.s: visiblec1 until InitializeExplosion selects visible80.
    int? ITerrainShadowSource.TerrainShadowZHigh =>
        _state is BombState.Exploding or BombState.Finished ? null : _zFixed >> 8;

    private BombRecord _record = null!;
    private OracleRoomData _room = null!;
    private BreakableTileDatabase _breakables = null!;
    private InventoryState _inventory = null!;
    private OracleSaveData? _saveData;
    private Action<int> _playSound = null!;
    private Action<Vector2, HazardType, ObjectFellInHoleKind> _enteredHazard =
        null!;
    private Action _roomTileChanged = null!;
    private Func<long> _animationTick = null!;
    private Func<int, int?> _decideBreakableDrop = null!;
    private Func<Vector2I, int?>? _linkedRoomNeighbor;
    private Player? _heldBy;
    private Vector2I _heldOffset;
    private Action<BombEffect>? _heldExplosion;
    private AnimationFrameDefinition[] _fuseFrames = null!;
    private AnimationFrameDefinition[] _explosionFrames = null!;
    private Texture2D[] _fuseTextures = null!;
    private Texture2D[] _explosionTextures = null!;
    private protected Vector2 _precisePosition;
    private Vector2I _throwDirection;
    private BombState _state;
    private int _group;
    private protected int _zFixed;
    private protected int _speedZ;
    private int _sideScrollYFixed;
    private bool _sideScrollMerged;
    private bool _sideScrollGroundCollisionLastUpdate;
    private protected int _speedRaw;
    private protected OracleRuntimeState MovementMemory => _inventory.RuntimeState;
    private int _frameIndex;
    private int _frameCounter;
    private int _breakProbe;
    private int _damage;
    private bool _setupPending;
    private bool _deleteRequested; // Item.var2f bit 5, consumed on the next item update.
    private Action<byte, byte>? _writeNativeEnabled;
    private bool _linkHit;

    internal void BindNativeEnabled(Action<byte, byte> write)
    {
        _writeNativeEnabled = write;
        // itemCreateChild publishes $01 and the parent's immediate
        // makeLinkPickupObjectH sets bit 1 before the child dispatch.
        write(0xff, 3);
    }

    internal void ReleaseNativeEnabled()
    {
        _writeNativeEnabled?.Invoke(0xff, 0);
        _writeNativeEnabled = null;
    }
    // itemInitializeBombExplosion sets bit 7 of the actual imported
    // item collision type. itemUpdateExplosion clears the entire byte.
    private int _explosionCollisionType;
    private int _explosionRadius;

    public bool Finished => _state == BombState.Finished;
    internal BombState State => _state;
    internal bool SetupPending => _setupPending;
    // itemData $03 supplies bank-zero fuse graphics; the explosion
    // renderer uses the imported actual full attribute from bombs.s.
    internal int NativeRenderOamFlags => State == BombState.Exploding ? _record.ExplosionOamFlags : _record.Palette;
    internal int NativeRenderVisibleFlags => 0x80 |
        (((ITerrainShadowSource)this).TerrainShadowZHigh is not null ? 0x40 : 0) |
        ObjectDrawPriority.ToVisibleBucket(ZIndex);
    internal int ZFixed => _zFixed;
    internal int SpeedZ => _speedZ;
    internal int SpeedRaw => _speedRaw;
    internal Vector2I ThrowDirection => _throwDirection;
    internal int AnimationFrame => _frameIndex;
    internal int AnimationCounter => _frameCounter;
    // ITEM$03 has one subtype: allocation of the ordinary bomb is distinct
    // from the Bombchu actor and from the parent slot.
    internal int NativeSubId => 0;
    internal int? NativeState => _setupPending ? null : _state switch
    {
        BombState.Held or BombState.Thrown => 2,
        BombState.Grounded or BombState.MaplePulling => 1,
        BombState.Exploding => 0xff,
        _ => null
    };
    internal int NativeAnimationCounter => _setupPending ? 0 : _frameCounter;
    internal int NativeAnimationParameter => _setupPending ? 0 :
        (_state == BombState.Exploding ? _explosionFrames : _fuseFrames)[_frameIndex].Parameter;

    internal int BreakProbe => _breakProbe;
    internal int ElapsedFrames { get; private set; }
    internal Vector2 PrecisePosition => _precisePosition;
    internal void HideAndRequestDeletion()
    {
        Visible = false;
        _deleteRequested = true;
    }
    internal bool TryEatThrownBomb(Vector2 mouth)
    {
        if (_state != BombState.Thrown || _deleteRequested || ExplosionCollisionEnabled) return false;
        Vector2 delta = Position.Floor() - mouth.Floor();
        if ((byte)((int)delta.Y + 12) >= 25 || (byte)((int)delta.X + 8) >= 17) return false;
        _deleteRequested = true;
        return true;
    }
    internal bool CanBePickedUp =>
        !Finished && !_setupPending &&
        _state is BombState.Thrown or BombState.Grounded &&
        !ExplosionCollisionEnabled;
    internal bool CanMaplePull =>
        !Finished &&
        _state is BombState.Grounded or BombState.MaplePulling;
    internal bool ExplosionCollisionEnabled =>
        _state == BombState.Exploding &&
        (_explosionCollisionType & 0x80) != 0;
    internal int? NativeExplosionCollisionType => _state == BombState.Exploding ? _explosionCollisionType : null;
    // The same geometry is consumed by the ordinary pickup collision and
    // the live explosion overlap. Uninitialized and held objects cannot
    // be picked up, so their geometry is not claimed here.
    internal (int Y, int X)? NativeCollisionRadii => _state == BombState.Exploding
        ? (_explosionRadius, _explosionRadius)
        : CanBePickedUp ? (_record.RadiusY, _record.RadiusX) : null;
    internal int? NativeDamage => _state == BombState.Exploding ? unchecked((byte)-_damage) : null;
    internal int? NativeThrownAngle => _state != BombState.Thrown ? null :
        _throwDirection == Vector2I.Zero ? 0xff : DirectionAngle(_throwDirection);
    internal int ExplosionRadius =>
        _state == BombState.Exploding
            ? _explosionRadius
            : 0;
    internal int Damage => _damage;
    internal int CollisionZ => _zFixed >> 8;
    internal Player? HeldPlayer => _heldBy;
    internal Rect2 ExplosionBounds
    {
        get
        {
            int radius = ExplosionRadius;
            return new Rect2(
                Position - new Vector2(radius, radius),
                new Vector2(radius * 2, radius * 2));
        }
    }

    internal void Initialize(
        BombRecord record,
        OracleRoomData room,
        BreakableTileDatabase breakables,
        Player player,
        int group,
        Action<BombEffect> heldExplosion,
        Action<int> playSound,
        Action<Vector2, HazardType, ObjectFellInHoleKind> enteredHazard,
        Action roomTileChanged,
        Func<long> animationTick,
        Func<int, int?> decideBreakableDrop,
        OracleSaveData? saveData,
        Func<Vector2I, int?>? linkedRoomNeighbor)
    {
        if (record.AssetRoot != room.AssetRoot || room.AssetRoot != breakables.AssetRoot || player.Inventory.AssetRoot != room.AssetRoot)
            throw new InvalidOperationException("Bomb construction requires one selected room, item record and breakable-tile pack.");
        AssetRoot = room.AssetRoot;
        _record = record;
        _room = room;
        _breakables = breakables;
        _inventory = player.Inventory;
        _heldBy = player;
        _group = group;
        _heldExplosion = heldExplosion;
        _playSound = playSound;
        _enteredHazard = enteredHazard;
        _roomTileChanged = roomTileChanged;
        _animationTick = animationTick;
        _decideBreakableDrop = decideBreakableDrop;
        _saveData = saveData;
        _linkedRoomNeighbor = linkedRoomNeighbor;

        _fuseFrames = OracleGraphicsCache.GetAnimationDefinition(
            record.FuseAnimation).Frames;
        _explosionFrames = OracleGraphicsCache.GetAnimationDefinition(
            record.ExplosionAnimation).Frames;
        Image fuseSource = OracleGraphicsCache.LoadImage(
            AssetRoot + $"gfx/{record.Sprite}.png");
        Image explosionSource = OracleGraphicsCache.LoadImage(
            AssetRoot + $"gfx/{record.ExplosionSprite}.png");
        _fuseTextures = OracleGraphicsCache.BuildAnimationTextures(
            fuseSource, _fuseFrames, record.TileBase, record.Palette);
        _explosionTextures = OracleGraphicsCache.BuildAnimationTextures(
            explosionSource,
            _explosionFrames,
            record.ExplosionTileBase,
            record.ExplosionPalette);
        // itemCreateChildWithID copies all eight direction/angle/XYZ bytes,
        // including the fractional position later carried through a throw.
        _precisePosition = player.PrecisePosition;
        Position = OracleObjectMath.ToPixelPosition(_precisePosition);
        ResetFuseAnimation();
        _state = BombState.Held;
        _setupPending = true;
        Visible = false;
        QueueRedraw();
    }

    internal void BeginHeld(
        Player player,
        Action<BombEffect> heldExplosion)
    {
        if (!CanBePickedUp)
            throw new InvalidOperationException(
                "Only a live unexploded Bomb can be picked up.");
        _heldBy = player;
        _heldExplosion = heldExplosion;
        _throwDirection = Vector2I.Zero;
        _speedRaw = ObjectSpeed.Speed0;
        _speedZ = 0;
        _sideScrollMerged = false;
        _sideScrollGroundCollisionLastUpdate = false;
        _state = BombState.Held;
        _writeNativeEnabled?.Invoke(2, 2); // makeLinkPickupObjectH
        QueueRedraw();
    }

    internal void SetHeldOffset(Player player, Vector2I offset)
    {
        if (_state != BombState.Held || !ReferenceEquals(_heldBy, player))
            return;
        _heldOffset = offset;
        CopyHeldPosition(player, offset);
        Position = OracleObjectMath.ToPixelPosition(_precisePosition);
        QueueRedraw();
    }

    internal void UpdateHeldPosition(Player player)
    {
        // updateGrabbedObjectPosition runs after Link's animation visit.
        // Holding uses the live carry-frame bob; lifting retains its stage.
        SetHeldOffset(player, player.IsCarryingObject
            ? CarriedObjectMotion.HeldOffset(player)
            : _heldOffset);
    }

    // makeLinkPickupObjectH sets enabled bit 1; setObjectsEnabledTo2 only
    // marks enabled=$01, so a held ITEM$03 survives scroll cleanup. Its next
    // eligible update uses the newly loaded room buffers without resetting fuse.
    internal void SetRoom(int group, OracleRoomData room)
    {
        _group = group;
        _room = room;
    }

    internal void Throw(
        Player player,
        Vector2I heldOffset,
        Vector2I direction,
        int speedZ,
        int speedRaw)
    {
        if (_state != BombState.Held || !ReferenceEquals(_heldBy, player))
            return;
        CopyHeldPosition(player, heldOffset);
        ThrowFromHeldPosition(player, direction, speedZ, speedRaw);
    }

    internal void ThrowFromHeldPosition(
        Player player,
        Vector2I direction,
        int speedZ,
        int speedRaw)
    {
        if (_state != BombState.Held || !ReferenceEquals(_heldBy, player))
            return;
        _precisePosition += player.FacingVector;
        _speedZ = speedZ;
        _speedRaw = speedRaw;
        _sideScrollMerged = false;
        _sideScrollGroundCollisionLastUpdate = false;
        _throwDirection = direction;
        _heldBy = null;
        _heldExplosion = null;
        _state = BombState.Thrown;
        _writeNativeEnabled?.Invoke(2, 0); // itemBeginThrow
        SyncPosition();
    }

    internal void ReleaseExploding(Player player, Vector2I heldOffset)
    {
        if (_state != BombState.Exploding ||
            !ReferenceEquals(_heldBy, player))
        {
            return;
        }
        CopyHeldPosition(player, heldOffset);
        if (IsSideScrolling())
            MergeZIntoSideScrollY();
        _heldBy = null;
        _heldExplosion = null;
        SyncPosition();
    }

    internal bool OverlapsForPickup(Player player)
    {
        if (!CanBePickedUp)
            return false;
        // tryPickupBombs calls objectHCheckCollisionWithLink: use the shared
        // facing projection and Link.zh-$03, not an unshifted XY overlap.
        return GrabGeometry.Overlaps(
            new Rect2(player.Position - new Vector2(6, 6), new Vector2(12, 12)),
            player.EnemyContactZ, CarriedObjectMotion.DirectionIndex(player.FacingVector),
            new Rect2(Position - new Vector2(_record.RadiusX, _record.RadiusY),
                new Vector2(2 * _record.RadiusX, 2 * _record.RadiusY)),
            _zFixed >> 8, pendingCollision: false);
    }

    internal void Discard() => Finish();

    // ramrock_bombPhase clears Item.angle on body overlap. Gravity and fuse
    // continue; only the thrown bomb's lateral movement stops.
    internal void StopLateralMovement() => _throwDirection = Vector2I.Zero;

    /// <summary>
    /// Head Thwomp marks a bomb as consumed when it crosses the mouth window.
    /// The original item continues only long enough to raise the boss's
    /// pending-bomb bit; it can no longer explode or be picked up.
    /// </summary>
    internal bool ConsumeByBoss()
    {
        if (_state is BombState.Held or BombState.MaplePulling or
            BombState.Finished)
        {
            return false;
        }
        Finish();
        return true;
    }

    /// <summary>
    /// SPECIALOBJECT_MAPLE's vacuum moves a grounded live Bomb one source
    /// pixel per axis, then raises it by $0040 until zh reaches $f8.
    /// </summary>
    internal bool PullTowardMaple(Vector2 maplePosition)
    {
        if (_state == BombState.Grounded)
            _state = BombState.MaplePulling;
        if (_state != BombState.MaplePulling)
            return false;

        ResetFuseAnimation();
        Vector2 target = OracleObjectMath.ToPixelPosition(maplePosition);
        Vector2 current = OracleObjectMath.ToPixelPosition(_precisePosition);
        bool moved = false;
        if (current.Y < target.Y)
        {
            _precisePosition.Y += 1;
            moved = true;
        }
        else if (current.Y > target.Y)
        {
            _precisePosition.Y -= 1;
            moved = true;
        }
        if (current.X < target.X)
        {
            _precisePosition.X += 1;
            moved = true;
        }
        else if (current.X > target.X)
        {
            _precisePosition.X -= 1;
            moved = true;
        }
        if (!moved)
        {
            _zFixed -= 0x40;
            if ((_zFixed >> 8) == -8)
            {
                // mapleState7 sets Item.var2f bit5; itemCode03 performs
                // itemDelete on its later visit. Link still sees occupancy.
                _deleteRequested = true;
                return true;
            }
        }
        SyncPosition();
        return false;
    }

    internal void UpdateFrame(
        Player player,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished)
            return;
        if (_deleteRequested) { Finish(); return; }
        ElapsedFrames++;
        if (_setupPending)
        {
            _setupPending = false;
            Visible = true;
            QueueRedraw();
            // heldState0 initializes, then falls through to heldState1's
            // Peace Ring/fuse update in this same child pass.
            UpdateHeld();
            return;
        }

        switch (_state)
        {
            case BombState.Held:
                UpdateHeld();
                break;
            case BombState.Thrown:
                UpdateThrown(spawns);
                break;
            case BombState.Grounded:
                UpdateGrounded(spawns);
                break;
            case BombState.MaplePulling:
                ResetFuseAnimation();
                QueueRedraw();
                break;
            case BombState.Exploding:
                UpdateExplosion(player, spawns);
                break;
            default:
                throw new InvalidOperationException(
                    $"Unsupported Bomb state {_state}.");
        }
    }

    public override void _Draw()
    {
        if (Finished || !Visible)
            return;
        Texture2D texture = _state == BombState.Exploding
            ? _explosionTextures[_frameIndex]
            : _fuseTextures[_frameIndex];
        DrawTexture(
            texture,
            new Vector2(-16, -16 + (_zFixed >> 8)) +
                TransitionDrawOffset);
    }

    private void UpdateHeld()
    {
        if (_heldBy is null)
        {
            throw new InvalidOperationException(
                "A held Bomb lost its Link owner.");
        }
        if (!RingEffects.BombsExplode(_heldBy.Inventory))
        {
            ResetFuseAnimation();
            Visible = true;
            QueueRedraw();
            return;
        }
        if (!AdvanceFuse())
            return;

        Action<BombEffect>? release = _heldExplosion;
        release?.Invoke(this);
    }

    private void UpdateThrown(ICollection<RoomEntitySpawn> spawns)
    {
        if (IsSideScrolling())
            MergeZIntoSideScrollY();

        if (_throwDirection != Vector2I.Zero)
        {
            Vector2 edge = _precisePosition +
                _record.EdgeOffset(_throwDirection);
            if (_room.NativeThrowTileCollision(edge, MovementMemory) &&
                !_record.CanPassSolidTile(_room, edge))
            {
                _throwDirection = Vector2I.Zero;
                // itemUpdateThrowingLaterally falls through to objectApplySpeed
                // with angle $ff on this update; later $ff updates return early.
                NativeObjectMovement.Velocity(MovementMemory, _speedRaw, 0xff);
            }
            else if (!IsSideScrolling() || _throwDirection.X != 0)
            {
                Position = NativeObjectMovement.ApplySpeed(
                    MovementMemory,
                    ref _precisePosition,
                    _speedRaw,
                    DirectionAngle(_throwDirection));
            }
        }

        // bombs.s checks the room boundary after lateral movement, before
        // gravity/hazards. A fast throw can leave the room on this update.
        if (!WithinThrowBoundary(_precisePosition))
        {
            Finish();
            return;
        }

        bool landed = IsSideScrolling()
            ? UpdateSideScrollThrowingVertically(spawns)
            : OracleObjectMath.UpdateSpeedZ(
                ref _zFixed, ref _speedZ, _record.Gravity);
        if (Finished)
            return;
        if (!landed)
        {
            SyncPosition();
            AdvanceFuse();
            return;
        }

        SyncPosition();
        if (TryEnterHazard(spawns))
            return;

        _playSound(_record.LandingSound);
        int rebound = (-_speedZ) >> 1;
        if (rebound > -0x80)
        {
            _speedZ = 0;
            _speedRaw = ObjectSpeed.Speed0;
            _throwDirection = Vector2I.Zero;
            _state = BombState.Grounded;
        }
        else
        {
            _speedZ = rebound;
            _speedRaw = _record.ReducedBounceSpeed(_speedRaw);
            // itemBounce changes speed, not angle. Even SPEED_000 must
            // execute objectApplySpeed on later airborne updates.
        }
        AdvanceFuse();
    }

    private void MergeZIntoSideScrollY()
    {
        if (_sideScrollMerged)
            return;
        int yFixed = Mathf.FloorToInt(_precisePosition.Y * 256.0f);
        int yHigh = (yFixed >> 8) & 0xff;
        int zHigh = unchecked((sbyte)((_zFixed >> 8) & 0xff));
        yHigh = (yHigh + zHigh) & 0xff;
        _sideScrollYFixed = (yHigh << 8) | (yFixed & 0xff);
        _precisePosition.Y = _sideScrollYFixed / 256.0f;
        _zFixed = 0;
        _sideScrollMerged = true;
        SyncPosition();
    }

    private bool UpdateSideScrollThrowingVertically(
        ICollection<RoomEntitySpawn> spawns)
    {
        HazardType hazard = _room.GetTerrainInfo(Position).Hazard;
        if (hazard is HazardType.Water or HazardType.Lava)
        {
            Vector2 position = Position;
            _enteredHazard(position, hazard, ObjectFellInHoleKind.Bomb);
            Finish();
            return false;
        }

        bool rising = _speedZ < 0;
        bool collision = rising
            ? _room.IsSolid(Position)
            : _room.IsSolid(Position + new Vector2(0, 5));
        if (!rising && collision)
        {
            bool alreadyColliding =
                _sideScrollGroundCollisionLastUpdate;
            _sideScrollGroundCollisionLastUpdate = true;
            return alreadyColliding;
        }

        _sideScrollGroundCollisionLastUpdate = false;

        if (!collision)
        {
            _sideScrollYFixed =
                unchecked((ushort)(_sideScrollYFixed + _speedZ));
            _precisePosition.Y = _sideScrollYFixed / 256.0f;
        }
        _speedZ += _record.Gravity;
        int maximum = hazard == HazardType.Water ? 0x0100 : 0x0300;
        if (_speedZ >= maximum)
            _speedZ = maximum;
        return false;
    }

    private void UpdateGrounded(ICollection<RoomEntitySpawn> spawns)
    {
        if (!WithinThrowBoundary(_precisePosition))
        {
            Finish();
            return;
        }

        if (IsSideScrolling())
        {
            UpdateSideScrollThrowingVertically(spawns);
            if (Finished)
                return;
            SyncPosition();
        }
        else if (TryEnterHazard(spawns))
        {
            return;
        }

        TerrainType terrain =
            _room.GetTerrainInfo(Position + new Vector2(0, 5)).Type;
        Vector2I direction = terrain switch
        {
            TerrainType.UpConveyor => Vector2I.Up,
            TerrainType.RightConveyor => Vector2I.Right,
            TerrainType.DownConveyor => Vector2I.Down,
            TerrainType.LeftConveyor => Vector2I.Left,
            _ => Vector2I.Zero
        };
        if (direction != Vector2I.Zero)
        {
            Vector2 edge = _precisePosition + _record.EdgeOffset(direction);
            if (WithinRoomBoundary(edge) && !_room.IsSolid(edge))
            {
                Position = NativeObjectMovement.ApplySpeed(
                    MovementMemory,
                    ref _precisePosition,
                    _record.ConveyorSpeedRaw,
                    DirectionAngle(direction));
            }
        }
        AdvanceFuse();
    }

    private bool TryEnterHazard(ICollection<RoomEntitySpawn> spawns)
    {
        // objectCheckIsOverHazard probes the object's foot at YH+$05.
        HazardType hazard = _room.GetTerrainInfo(Position + new Vector2(0, 5)).Hazard;
        if (hazard == HazardType.None)
            return false;

        Vector2 position = Position;
        _enteredHazard(position, hazard, ObjectFellInHoleKind.Bomb);
        if (hazard == HazardType.Hole)
            spawns.Add(new FallingDownHoleSpawn(position, ObjectKind: ObjectFellInHoleKind.Bomb));
        Finish();
        return true;
    }

    private bool AdvanceFuse()
    {
        _frameCounter--;
        if (_frameCounter > 0)
        {
            QueueRedraw();
            return false;
        }
        _frameIndex++;
        if (_frameIndex >= _fuseFrames.Length)
        {
            throw new InvalidOperationException(
                $"{_record.Source} fuse animation ended without its explosion marker.");
        }
        _frameCounter = _fuseFrames[_frameIndex].Duration;
        QueueRedraw();
        if (_fuseFrames[_frameIndex].Parameter == 0)
            return false;

        InitializeExplosion();
        return true;
    }

    private protected void InitializeExplosion(int? initialRadius = null)
    {
        ZIndex = ObjectDrawPriority.FixedHighPriorityZIndex; // bombs.s: objectSetVisible80.
        _state = BombState.Exploding;
        _writeNativeEnabled?.Invoke(2, 0); // itemInitializeBombExplosion
        _frameIndex = 0;
        _frameCounter = _explosionFrames[0].Duration;
        _breakProbe = 8;
        _damage = RingEffects.BombDamage(
            _record.BaseDamage,
            _inventory);
        _explosionCollisionType = _record.Collision | 0x80;
        _explosionRadius = initialRadius ?? _record.RadiusY;
        _linkHit = false;
        _playSound(_record.ExplosionSound);
        Visible = true;
        QueueRedraw();
    }

    private protected void UpdateExplosion(
        Player player,
        ICollection<RoomEntitySpawn> spawns)
    {
        int parameter = _explosionFrames[_frameIndex].Parameter;
        if ((parameter & 0x80) != 0)
        {
            Finish();
            return;
        }
        if ((parameter & 0x40) != 0)
            _explosionCollisionType = 0;

        int radius = parameter & 0x1f;
        _explosionRadius = radius;
        if (ExplosionCollisionEnabled && !_linkHit &&
            // explosionCheckAndApplyLinkCollision compares Item.zh to the
            // live w1Link.zh, even while Link jumps over the blast.
            ZOverlaps(_zFixed >> 8, player.ObjectZHigh, radius) &&
            RoomEntityManager.ObjectCollisionXYOverlaps(
                ExplosionBounds, new Rect2(player.Position - new Vector2(6, 6), new Vector2(12, 12))) &&
            player.ApplyEnemyContactDamage(
                // Item.damage is raw signed-byte damage; Link stores two
                // raw points per quarter-heart and uses $10/$0c counters.
                Position, _damage / 2, RingDamageSource.OwnBomb,
                invincibilityFrames: 0x10, knockbackFrames: 0x0c))
        {
            _linkHit = true;
        }

        if (_breakProbe >= 0)
        {
            TryBreakTile(_record.BreakProbes[_breakProbe], spawns);
            _breakProbe--;
        }
        AdvanceExplosionAnimation();
    }

    private void TryBreakTile(
        BombBreakProbe probe,
        ICollection<RoomEntitySpawn> spawns)
    {
        Vector2I offset = probe.Offset;
        if (IsSideScrolling())
        {
            offset.Y += _zFixed >> 8;
        }
        else
        {
            int adjustedZ = unchecked((byte)((_zFixed >> 8) - 2));
            int threshold = unchecked((byte)probe.NecessaryZ);
            if (adjustedZ < threshold)
                return;
        }

        Vector2 point = Position + offset;
        if (!WithinRoomBoundary(point))
            return;
        if (_breakables.TryBreak(
                _room,
                BreakableTileDatabase.SourceBomb,
                point,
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
            _playSound, _decideBreakableDrop, spawns, MovementMemory);
        if (BreakableTileEffectSpawn.Create(
                _room, result.TileCenter, result.Record.Effect) is { } effect)
        {
            spawns.Add(effect);
        }
        _roomTileChanged();
    }

    private void AdvanceExplosionAnimation()
    {
        _frameCounter--;
        if (_frameCounter > 0)
        {
            QueueRedraw();
            return;
        }
        _frameIndex++;
        if (_frameIndex >= _explosionFrames.Length)
        {
            throw new InvalidOperationException(
                $"{_record.Source} explosion animation ended without parameter $ff.");
        }
        _frameCounter = _explosionFrames[_frameIndex].Duration;
        QueueRedraw();
    }

    private void ResetFuseAnimation()
    {
        _frameIndex = 0;
        _frameCounter = _fuseFrames?[0].Duration ?? 0x50;
        QueueRedraw();
    }

    private void Finish()
    {
        _state = BombState.Finished;
        ReleaseNativeEnabled(); // itemDelete clears the physical byte.
        _heldBy = null;
        _heldExplosion = null;
        Visible = false;
        QueueRedraw();
    }

    private protected void SyncPosition()
    {
        Position = OracleObjectMath.ToPixelPosition(_precisePosition);
        QueueRedraw();
    }

    private protected void ActivateIndependentItem()
    {
        _setupPending = false;
        _heldBy = null;
        _heldExplosion = null;
        _state = BombState.Grounded;
        Visible = true;
        SyncPosition();
    }

    private void CopyHeldPosition(Player player, Vector2I offset)
    {
        // updateGrabbedObjectPosition overwrites only YH/XH/ZH. Re-picking
        // a moving bomb retains all three low position bytes.
        _precisePosition = new(
            Mathf.Floor(player.PrecisePosition.X) + offset.X + (_precisePosition.X - Mathf.Floor(_precisePosition.X)),
            Mathf.Floor(player.PrecisePosition.Y) + (_precisePosition.Y - Mathf.Floor(_precisePosition.Y)));
        _zFixed = ((player.EnemyContactZ + offset.Y) << 8) | (_zFixed & 0xff);
    }

    private bool WithinRoomBoundary(Vector2 point) =>
        point.X >= 0 && point.X < _room.Width &&
        point.Y >= 0 && point.Y < _room.Height;

    private bool WithinThrowBoundary(Vector2 point)
    {
        if (!IsSideScrolling())
            return WithinRoomBoundary(point);

        int yHigh = Mathf.FloorToInt(point.Y) & 0xff;
        if (unchecked((byte)(yHigh - 0x08)) >= 0xf0)
            return true;
        return WithinRoomBoundary(point);
    }

    private bool IsSideScrolling() => (_room.TilesetFlags & (int)TilesetFlags.Sidescroll) != 0;

    private static bool ZOverlaps(
        int sourceZ,
        int targetZ,
        int radius)
    {
        int doubled = radius * 2;
        return unchecked((byte)(targetZ - sourceZ + radius)) < doubled;
    }

    private static int DirectionAngle(Vector2I direction) =>
        direction == Vector2I.Up ? 0x00
        : direction == Vector2I.Right ? 0x08
        : direction == Vector2I.Down ? 0x10
        : direction == Vector2I.Left ? 0x18
        : throw new ArgumentOutOfRangeException(nameof(direction));

}

internal enum BombState
{
    Held,
    Thrown,
    Grounded,
    MaplePulling,
    Exploding,
    Finished
}


namespace Oracles;

/// <summary>
/// PART_ITEM_DROP ($01) bounces in Z, or moves directly in Y in side view. Shovel drops retain angle and
/// SPEED_a0 until landing. Fairies use shared RNG and enter state 2 at the $fa height crossing. Expiry
/// counts 240 alternate frames.
/// </summary>
public partial class ItemDropEffect : TransitionOffsetNode2D, ITerrainShadowSource
{
    // partCode01 state3 switches from visiblec1 to visible80 when attached.
    int? ITerrainShadowSource.TerrainShadowZHigh =>
        _state == DropState.Attached ? null : _zFixed >> 8;

    private const int TilesetFlagSideScroll = 0x20;
    private const int InitialSpeedZ = -0x160;
    private const int DugUpSpeed = 0x19;
    private const int Gravity = 0x20;
    private const int StopBounceSpeed = 0x100;
    private const int FairyMinimumZHigh = -6;
    private const int FairyCollisionDelay = 5;
    private const int LifetimeTicks = 240;
    private const int FlickerTicks = 60;
    private const int CollisionRadius = 4;
    private const int ZCollisionRadius = 7;
    private const int SwordZ = -2;
    private const int SideScrollDeleteY = 0xb0;
    private static readonly int[] FairySpeeds = [0x0a, 0x14, 0x1e, 0x28];
    private static readonly Vector2[] FairyProbeOffsets =
    [
        new(0, -5),
        new(4, -5),
        new(4, 0),
        new(4, 4),
        new(0, 4),
        new(-5, 4),
        new(-5, 0),
        new(-5, -5)
    ];

    private OracleRoomData _room = null!;
    private Texture2D _texture = null!;
    private Texture2D _flippedTexture = null!;
    private OracleRandom? _random;
    private DropState _state;
    private int _zFixed;
    private int _speedZ;
    private ushort _sideScrollYFixed;
    private bool _sideScrollWater;
    private HazardType _pendingHazardEffect;
    private int _counter;
    private int _partSlot;
    internal void SetPartSlot(int slot) => _partSlot = slot;
    private bool _collisionEnabled;
    private Vector2 _precisePosition;
    private OracleRuntimeState _movementMemory = null!;
    private int _angle;
    private int _speed;
    private OracleObjectPosition _fairyPosition;
    private int _fairyMovementCounter;
    private int _fairyCollisionDelay;
    private bool _flipX;
    private Action<int> _soundRequested = static _ => { };
    private int _collectionSound;
    private bool _weaponCollectionPending;
    private bool _healthCleared;
    private Func<ItemDropCarrier?>? _carrier;
    private bool _attachmentPending;
    private int? _carrierId;
    internal bool CanAttachToItem => !Finished && _collisionEnabled && !_healthCleared &&
        !_weaponCollectionPending && !_attachmentPending && InvincibilityCounter == 0;
    internal int InvincibilityCounter { get; set; }
    internal int? RelatedItemAddress { get; private set; }
    internal int? NativeAttachedItemId => _carrierId is >= 0 and <= 0xff ? _carrierId : null;
    internal void AttachToItem(Func<ItemDropCarrier?> carrier, int? nativePage = null)
    {
        if (nativePage is int page && page is < 0xd7 or > 0xdb)
            throw new ArgumentOutOfRangeException(nameof(nativePage));
        // collisionEffect24 writes the live item's physical page before the
        // next PART visit consumes JUST_HIT. The pointer remains the same
        // even if the carrier is deleted or replaced.
        RelatedItemAddress = nativePage << 8;
        _carrier = carrier;
        _attachmentPending = true;
    }
    internal void ClearHealthAndCollision()
    {
        _healthCleared = true;
        _collisionEnabled = false;
    }
    private Func<bool>? _maplePresent;
    private Action<int, int, Vector2>? _spawnEnemy;
    private int _var03;
    private int _renderPalette;
    private ItemDropDatabase _drops = null!;
    internal Action? OreFiftyCollected { get; set; }

    public int SubId { get; private set; }
    public bool Finished { get; private set; }
    public bool Collected { get; private set; }
    internal HazardType FinishedHazard { get; private set; }
    internal DropState State => _state;
    // itemDrop_initGfx writes the imported subtype's bank-zero palette;
    // the same fairy horizontal flip used by its actual texture is bit5.
    internal int NativeRenderOamFlags => _renderPalette | (SubId == ItemDropDatabase.Fairy && _flipX ? 0x20 : 0);
    internal int NativeRenderVisibleFlags => 0x80 |
        (((ITerrainShadowSource)this).TerrainShadowZHigh is not null ? 0x40 : 0) |
        ObjectDrawPriority.ToVisibleBucket(ZIndex);
    internal int ZFixed => _zFixed;
    internal int SpeedZ => _speedZ;
    internal int Counter => _counter;
    // partCommon_standardUpdate publishes health at state zero; effect $23
    // clears it before the next visit collects the item. Boomerang contact
    // instead publishes JUST_HIT and is consumed by the attachment handler.
    internal int NativeHealth => _state == DropState.Initializing || _healthCleared || _weaponCollectionPending ? 0 : 1;
    internal bool NativeHitPending => _attachmentPending;
    internal int NativeVar03 => _var03;
    internal bool CollisionEnabled => _collisionEnabled;
    internal int ElapsedFrames { get; private set; }
    internal Vector2 PrecisePosition => _precisePosition;
    internal int Angle => _angle;
    internal int Speed => _speed;
    internal int FairyMovementCounter => _fairyMovementCounter;
    internal int FairyCollisionDelayCounter => _fairyCollisionDelay;
    internal bool FlipX => _flipX;
    internal bool SideScrolling => IsSideScrolling();
    internal Texture2D CurrentTexture => _flipX ? _flippedTexture : _texture;
    internal Rect2 CollisionBounds => new(
        Position - new Vector2(CollisionRadius, CollisionRadius),
        new Vector2(CollisionRadius * 2, CollisionRadius * 2));

    internal void Initialize(
        OracleRuntimeState memory,
        int subId,
        Vector2 position,
        OracleRoomData room,
        ItemDropDatabaseVisualRecord visual,
        int angle = ObjectAngle.Up,
        bool dugUp = false,
        Action<int>? soundRequested = null,
        int collectionSound = SoundId.MusNone,
        ItemDropDatabase? itemDrops = null,
        OracleRandom? random = null,
        Func<bool>? maplePresent = null,
        Action<int, int, Vector2>? spawnEnemy = null,
        int zHigh = 0)
    {
        _movementMemory = memory;
        AssetRoot = room.AssetRoot;
        _drops = itemDrops ?? ItemDropDatabase.For(AssetRoot);
        if (angle is < 0 or >= 0x20)
            throw new ArgumentOutOfRangeException(nameof(angle));
        if (subId == ItemDropDatabase.Fairy &&
            (itemDrops is null || random is null))
        {
            throw new InvalidOperationException(
                "ITEM_DROP_FAIRY requires its imported velocities and the shared global RNG.");
        }
        SubId = subId;
        _renderPalette = visual.Palette;
        _precisePosition = position;
        _zFixed = (sbyte)(byte)zHigh * 0x100;
        Position = OracleObjectMath.ToPixelPosition(position);
        _sideScrollYFixed = unchecked(
            (ushort)Mathf.FloorToInt(position.Y * 256.0f));
        _room = room;
        _random = random;
        _maplePresent = maplePresent;
        _spawnEnemy = spawnEnemy;
        // decideItemDropForBrokenTile is the only Ages producer of $0f:
        // drop tables $89/$8a set var03=$02, then the shovel increments it.
        _var03 = (subId == ItemDropDatabase.OneHundredRupeesOrEnemy ? 2 : 0) + (dugUp ? 1 : 0);
        _angle = angle;
        _speed = 0;
        _fairyPosition =
            OracleObjectMovement.Shared.PositionFromPixels(position);
        _soundRequested = soundRequested ?? (static _ => { });
        _collectionSound = collectionSound;
        _speedZ = 0;
        _state = DropState.Initializing;
        Visible = false;
        _texture = BuildTexture(visual);
        _flippedTexture = subId == ItemDropDatabase.Fairy
            ? BuildTexture(visual, flipX: true)
            : _texture;
        QueueRedraw();
    }

    /// <summary>
    /// Copies only the carrier's Y/X high bytes and a zero Z high byte, as
    /// objectCopyPosition does for PART_HEAD_THWOMP_BOMB_DROPPER $40. The
    /// item's own low coordinate bytes continue to advance independently.
    /// </summary>
    internal void CopyHeadThwompBombDropperPosition(
        OracleObjectPosition carrierPosition)
    {
        OracleObjectPosition itemPosition =
            OracleObjectMovement.Shared.PositionFromPixels(_precisePosition);
        itemPosition = new OracleObjectPosition(
            (ushort)((carrierPosition.YFixed & 0xff00) |
                (itemPosition.YFixed & 0x00ff)),
            (ushort)((carrierPosition.XFixed & 0xff00) |
                (itemPosition.XFixed & 0x00ff)));
        _precisePosition = itemPosition.PrecisePosition;
        _sideScrollYFixed = itemPosition.YFixed;
        Position = itemPosition.PixelPosition;
        _zFixed = unchecked((byte)_zFixed);
        QueueRedraw();
    }

    internal void UpdateFrame(Player player, int globalFrameCounter)
    {
        if (Finished)
            return;

        ElapsedFrames++;
        // partCommon_standardUpdate advances signed invincibility toward zero
        // before dispatch. Angler Fish bubbles seed PART$01 with $f0.
        if (_state != DropState.Initializing && InvincibilityCounter != 0)
            InvincibilityCounter = (InvincibilityCounter + (InvincibilityCounter >= 0x80 ? 1 : -1)) & 255;
        if (_state == DropState.Initializing) _healthCleared = false;
        if (_healthCleared)
        {
            // partCode01: PARTSTATUS_DEAD enters @linkCollectedItem without
            // overlap, height or collision-enable checks.
            Collect(player);
            return;
        }
        if (_weaponCollectionPending)
        {
            Collect(player);
            return;
        }
        if (_attachmentPending)
        {
            _attachmentPending = false;
            _state = DropState.Attached;
        }
        if (_state == DropState.Initializing)
        {
            // partCode01@state0 checks Maple before consuming any RNG. The
            // enemy branch uses this same byte, then deletes the part even
            // when digging is forbidden or every enemy slot is occupied.
            if (_maplePresent?.Invoke() == true)
            {
                FinishWithoutCollection();
                return;
            }
            if (SubId == ItemDropDatabase.OneHundredRupeesOrEnemy)
            {
                if (_random is null || _spawnEnemy is null)
                    throw new InvalidOperationException("PART_ITEM_DROP:$0f requires the shared RNG and itemDrop_spawnEnemy owner.");
                int roll = _random.Next().Value;
                if (roll < 0xe0)
                {
                    _spawnEnemy(roll, _var03, OracleObjectMath.ToPixelPosition(Position));
                    FinishWithoutCollection();
                    return;
                }
                if (OracleAssetPack.GameFor(AssetRoot) == OracleGame.Seasons && _room.TilesetFlags == 0x81)
                {
                    FinishWithoutCollection(); // itemDrop.s deletes the rare rupee result in outdoor Subrosia.
                    return;
                }
            }
            // partCode01 state0 writes speedZ only when this PART is first
            // dispatched, after objectReplaceWithID has cleared its bytes.
            _speedZ = InitialSpeedZ;
            Visible = true; // itemDrop_initGfx -> objectSetVisiblec1
            ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex;
            if (IsSideScrolling())
            {
                // state 0 increments Part.state twice in a side-scrolling
                // tileset, enables collision, and starts counter1 immediately.
                // zh is retained; objectUpdateSpeedZ_sidescroll will apply
                // speedZ to the object's Y word beginning next update.
                _state = DropState.Grounded;
                _collisionEnabled = true;
                _counter = LifetimeTicks;
                _sideScrollWater = _room.GetTerrainInfo(
                    Position + new Vector2(0, 5)).Hazard == HazardType.Water;
            }
            else
            {
                _state = DropState.Bouncing;
            }
            if ((_var03 & 1) != 0 && SubId != ItemDropDatabase.Fairy) _speed = DugUpSpeed;
            if (SubId == ItemDropDatabase.Fairy)
            {
                // itemDrop_initSpeed@fairy converts only the inherited Z
                // high byte into Y high, then clears Z high. Low bytes survive.
                var source = OracleObjectMovement.Shared.PositionFromPixels(_precisePosition);
                _fairyPosition = new OracleObjectPosition(
                    unchecked((ushort)(((source.YFixed + (_zFixed & 0xff00)) & 0xff00) | (source.YFixed & 0xff))),
                    source.XFixed);
                _zFixed &= 0xff;
                _precisePosition = _fairyPosition.PrecisePosition;
                _sideScrollYFixed = _fairyPosition.YFixed;
                Position = _fairyPosition.PixelPosition;
                ChooseRandomFairyMovement();
            }
            return;
        }

        if (_collisionEnabled && _state != DropState.Attached && OverlapsLink(player))
        {
            Collect(player);
            return;
        }

        if (_state == DropState.Attached)
        {
            ItemDropCarrier? carrier = _carrier!();
            if (_carrierId is null)
            {
                _carrierId = carrier?.ItemId ?? -1;
                ZIndex = ObjectDrawPriority.FixedHighPriorityZIndex; // state3: visible80.
                _zFixed = unchecked((byte)_zFixed);
                Visible = true;
            }
            // state3 checks Link before carrier liveness and before copying
            // position. Unlike the normal pickup check, this ignores Z.
            if (player.NativeActiveLinkOverlaps(CollisionBounds))
                Collect(player);
            else if (carrier is { } live && live.ItemId == _carrierId)
            {
                _precisePosition = new(
                    unchecked((byte)(int)live.Position.X) + _precisePosition.X - Mathf.Floor(_precisePosition.X),
                    unchecked((byte)(int)live.Position.Y) + _precisePosition.Y - Mathf.Floor(_precisePosition.Y));
                Position = OracleObjectMath.ToPixelPosition(_precisePosition);
                _sideScrollYFixed = unchecked((ushort)Mathf.FloorToInt(_precisePosition.Y * 256));
                _zFixed = (unchecked((sbyte)(byte)live.ZHigh) << 8) | (_zFixed & 0xff);
                QueueRedraw();
            }
            else FinishWithoutCollection();
            return;
        }

        if (_state == DropState.Bouncing)
        {
            UpdateBounce();
            // objectCheckIsOnHazard ignores an object while zh is negative.
            // On the first ground-height update, the hazard replaces the drop
            // instead of allowing another bounce.
            if (!TryPullOre(player) && _zFixed == 0)
            {
                HazardType hazard = _room.GetTerrainInfo(
                    Position + new Vector2(0, 5)).Hazard;
                if (hazard != HazardType.None)
                {
                    FinishedHazard = hazard;
                    FinishWithoutCollection();
                }
            }
            UpdateConveyor();
            QueueRedraw();
            return;
        }

        if (IsSideScrolling() && SubId != ItemDropDatabase.Fairy)
        {
            UpdateSideScrollVerticalMotion();
            if (Finished)
                return;
        }

        // itemDrop_countdownToDisappear decrements only when
        // (wFrameCounter XOR the object's slot page) is odd. Native PART
        // pages start at even $d0, so the allocated slot retains this phase.
        if (((globalFrameCounter ^ _partSlot) & 1) != 0)
        {
            if (SubId == ItemDropDatabase.Fairy && _fairyCollisionDelay > 0)
            {
                _fairyCollisionDelay--;
                if (_fairyCollisionDelay == 0)
                    _collisionEnabled = true;
            }
            if (SubId != ItemDropDatabase.Fairy || _fairyCollisionDelay == 0)
            {
                _counter--;
                if (_counter <= 0)
                {
                    FinishWithoutCollection();
                    return;
                }
                if (_counter < FlickerTicks)
                    Visible = !Visible;
            }
        }

        if (IsSideScrolling() && SubId != ItemDropDatabase.Fairy)
        {
            UpdateSideScrollHazard();
            if (Finished)
                return;
        }

        if (SubId == ItemDropDatabase.Fairy)
        {
            UpdateFairyMovement();
            QueueRedraw();
        }
        else
        {
            if (!TryPullOre(player) && !IsSideScrolling() && (_zFixed >> 8) >= 0)
            {
                HazardType hazard = _room.GetTerrainInfo(Position + new Vector2(0, 5)).Hazard;
                if (hazard != HazardType.None)
                {
                    FinishedHazard = hazard;
                    FinishWithoutCollection();
                }
            }
            UpdateConveyor();
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        if (Finished)
            return;
        int zPixel = _zFixed >> 8;
        DrawTexture(
            CurrentTexture,
            new Vector2(-16, -16 + zPixel) + TransitionDrawOffset);
    }

    private void UpdateBounce()
    {
        if (SubId == ItemDropDatabase.Fairy)
            UpdateFairyBounceMovement();
        else
            UpdateHorizontalSpeed();
        if (!OracleObjectMath.UpdateSpeedZ(ref _zFixed, ref _speedZ, Gravity))
        {
            if (SubId == ItemDropDatabase.Fairy)
            {
                if ((_zFixed >> 8) < FairyMinimumZHigh)
                {
                    _zFixed = FairyMinimumZHigh * 0x100 | (_zFixed & 0xff);
                    _fairyCollisionDelay = FairyCollisionDelay;
                    // itemDrop_checkHitGround preserves the carry from
                    // cp $fa. Crossing that height therefore takes the fairy
                    // straight to state 2 without completing the ordinary
                    // fall-and-bounce path. speedZ is retained but no longer
                    // updated in state 2.
                    _state = DropState.Grounded;
                    ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex; // @doneBouncing: visiblec3.
                    _counter = LifetimeTicks;
                    _collisionEnabled = false;
                }
            }
            else if (_speedZ >= 0)
            {
                _collisionEnabled = true;
            }
            return;
        }

        if (_speedZ < StopBounceSpeed)
        {
            // objectNegateAndHalveSpeedZ returns carry without storing a
            // replacement when the bounce would be below SPEED_100.
            // PART$01 state2/state3 retain that final downward speed byte.
            _state = DropState.Grounded;
            ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex; // @doneBouncing: visiblec3.
            _counter = LifetimeTicks;
            _collisionEnabled = SubId != ItemDropDatabase.Fairy;
            return;
        }

        _speedZ = -_speedZ / 2;
    }

    /// <summary>
    /// Port of objectUpdateSpeedZ_sidescroll plus the item-drop-specific
    /// water clamp and y=$b0 deletion check. Positive speed probes y+6 at
    /// x-4 and x+3 before movement; landing leaves both Y and speedZ intact.
    /// </summary>
    private void UpdateSideScrollVerticalMotion()
    {
        OracleObjectPosition position =
            OracleObjectMovement.Shared.PositionFromPixels(_precisePosition);
        position = new OracleObjectPosition(
            _sideScrollYFixed, position.XFixed);
        if (OracleObjectMovement.Shared.UpdateSpeedZSidescroll(
                ref position, ref _speedZ, Gravity, _room.IsSolid))
        {
            DeleteIfBelowSideScrollRoom();
            return;
        }

        _sideScrollYFixed = position.YFixed;
        _precisePosition.Y = _sideScrollYFixed / 256.0f;
        Position = OracleObjectMath.ToPixelPosition(_precisePosition);

        if (_sideScrollWater)
        {
            sbyte speedHigh = unchecked((sbyte)(_speedZ >> 8));
            if (speedHigh >= 1)
                _speedZ = 0x100;
            else if (speedHigh <= -2)
                _speedZ = -0x100;
        }

        DeleteIfBelowSideScrollRoom();
        QueueRedraw();
    }

    private void DeleteIfBelowSideScrollRoom()
    {
        if ((_sideScrollYFixed >> 8) < SideScrollDeleteY)
            return;
        FinishWithoutCollection();
    }

    private void UpdateSideScrollHazard()
    {
        HazardType hazard = _room.GetTerrainInfo(
            Position + new Vector2(0, 5)).Hazard;
        if (hazard == HazardType.Water)
        {
            if (!_sideScrollWater)
            {
                _sideScrollWater = true;
                _pendingHazardEffect = HazardType.Water;
            }
            return;
        }

        if (hazard == HazardType.None && _sideScrollWater)
        {
            _sideScrollWater = false;
            _pendingHazardEffect = HazardType.Water;
        }

        if (hazard == HazardType.None)
            return;
        FinishedHazard = hazard;
        FinishWithoutCollection();
    }

    private void UpdateConveyor()
    {
        // PART$01 @label_11_010: conveyor lookup follows hazard handling
        // and rejects negative zh; mode identities come from the selected pack.
        if (Finished || (_zFixed >> 8) < 0) return;
        int angle = _drops.ConveyorAngle(_room.ActiveCollisions,_room.GetMetatile(Position + new Vector2(0,5)));
        if (angle < 0) return;
        // itemDrop_applySpeed checks only the forward probe; unlike bomb
        // conveyors it uses the PART offsets (-5/+4), allowing holes.
        Vector2 front = Position + FairyProbeOffsets[angle / 4];
        if (IsOutsideRoom(front) || IsSolidExceptHole(front)) return;
        Position = NativeObjectMovement.ApplySpeed(_movementMemory, ref _precisePosition, 0x14, angle);
    }

    private bool TryPullOre(Player player)
    {
        if (SubId is < ItemDropDatabase.OneOreChunk or > ItemDropDatabase.FiftyOreChunks ||
            OracleAssetPack.GameFor(AssetRoot) != OracleGame.Seasons ||
            _movementMemory is null || _movementMemory.ReadField("wMagnetGloveState") == 0) return false;
        Vector2 target = player.ActiveLinkObjectPosition;
        int angle = OracleObjectMovement.Shared.RelativeAngle(Position,target);
        int distance = Math.Max(Math.Abs(unchecked((byte)(int)target.Y) - unchecked((byte)(int)Position.Y)),
            Math.Abs(unchecked((byte)(int)target.X) - unchecked((byte)(int)Position.X)));
        int index = (distance >> 4) & 15;
        if ((index & 8) != 0) index = 7;
        int speed = _drops.MagnetPullSpeed(index);
        Vector2 front = Position + FairyProbeOffsets[((angle + 2) & 0x1c) / 4];
        // itemDrop_applySpeed retains carry even when its forward probe blocks.
        if (IsOutsideRoom(front) || IsSolidExceptHole(front)) return true;
        Position = NativeObjectMovement.ApplySpeed(_movementMemory,ref _precisePosition,speed,angle);
        return true;
    }

    private void UpdateHorizontalSpeed()
    {
        Vector2 direction = OracleObjectMath.StrictCardinalVector(_angle);
        // partCommon_anglePositionOffsets probes five pixels toward up/left
        // and four toward right/down before objectCheckTileCollision_allowHoles
        // checks the current high-byte position.
        Vector2 frontOffset = new(
            direction.X < 0 ? -5 : direction.X > 0 ? 4 : 0,
            direction.Y < 0 ? -5 : direction.Y > 0 ? 4 : 0);
        Vector2 front = OracleObjectMath.ToPixelPosition(_precisePosition) + frontOffset;
        Vector2 current = OracleObjectMath.ToPixelPosition(_precisePosition);
        if (IsBlocked(front) || IsBlocked(current))
        {
            return;
        }

        Position = NativeObjectMovement.ApplySpeed(
            _movementMemory, ref _precisePosition, _speed, _angle);
    }

    private void UpdateFairyBounceMovement()
    {
        Vector2 current = Position;
        Vector2 front = current + FairyFrontOffset();
        if (IsOutsideRoom(front) || IsOutsideRoom(current) ||
            IsSolidExceptHole(front) || IsSolidExceptHole(current))
        {
            return;
        }

        ApplyFairyVelocity();
    }

    private void UpdateFairyMovement()
    {
        _fairyMovementCounter--;
        if (_fairyMovementCounter == 0)
        {
            ChooseRandomFairyMovement();
            return;
        }

        // the $ff boundary result falls through into chooseRandomFairyMovement;
        // ordinary solid collisions still jump to objectApplySpeed in state 2.
        if (_room.ReadNativeCollisionAtPoint(Position + FairyFrontOffset(), _movementMemory) == 0xff)
            ChooseRandomFairyMovement();
        else ApplyFairyVelocity();
    }

    private void ChooseRandomFairyMovement()
    {
        OracleRandom random = _random!;
        _fairyMovementCounter = (random.Next().Value & 0x3e) + 0x08;
        _speed = FairySpeeds[random.Next().Value & 0x03];
        _angle = random.Next().Value & 0x1e;
        if ((_angle & 0x0f) != 0)
            _flipX = (_angle & 0x10) == 0;
        QueueRedraw();
    }

    private void ApplyFairyVelocity()
    {
        var velocity = NativeObjectMovement.Velocity(_movementMemory, _speed, _angle);
        _fairyPosition = _fairyPosition.Add(velocity.YFixed, velocity.XFixed);
        _precisePosition = _fairyPosition.PrecisePosition;
        Position = _fairyPosition.PixelPosition;
    }

    private Vector2 FairyFrontOffset()
    {
        int octant = ((_angle + 2) & 0x1c) >> 2;
        return FairyProbeOffsets[octant];
    }

    private bool IsSolidExceptHole(Vector2 point) =>
        _room.IsSolid(point) &&
        _room.GetTerrainInfo(point).Hazard != HazardType.Hole;

    private bool IsOutsideRoom(Vector2 point) =>
        point.X < 0 || point.X >= _room.Width ||
        point.Y < 0 || point.Y >= _room.Height;

    private bool IsBlocked(Vector2 point) =>
        IsOutsideRoom(point) ||
        _room.IsSolid(point);

    private bool OverlapsLink(Player player)
    {
        // objectCheckCollidedWithLink compares high bytes, including the
        // negative XY boundary and Link's signed Z instead of absolute Z.
        return player.NativeActiveLinkOverlaps(CollisionBounds, _zFixed >> 8);
    }

    internal bool TryCollectWithSword(Rect2 hitbox) =>
        TryQueueWeaponCollection(SwordZ, RoomEntityManager.ObjectCollisionXYOverlaps(CollisionBounds, hitbox));

    internal bool TryCollectWithCartWeapon(Rect2 bounds, int z) =>
        TryQueueWeaponCollection(z, RoomEntityManager.ObjectCollisionXYOverlaps(CollisionBounds, bounds));

    private bool TryQueueWeaponCollection(int z, bool overlaps)
    {
        if (Finished || _healthCleared || _weaponCollectionPending || !_collisionEnabled ||
            InvincibilityCounter != 0 || !overlaps ||
            !RoomEntityManager.ObjectCollisionZOverlaps(_zFixed >> 8, z, ZCollisionRadius))
        {
            return false;
        }

        // collisionEffect23 clears the part's health without reporting contact to the item.
        // partCode01 observes the cleared health and grants the drop on its next visit.
        _weaponCollectionPending = true;
        return true;
    }

    internal HazardType TakePendingHazardEffect()
    {
        HazardType result = _pendingHazardEffect;
        _pendingHazardEffect = HazardType.None;
        return result;
    }

    private void Collect(Player player)
    {
        if (player.IsDying)
        {
            FinishWithoutCollection(); // @linkCollectedItem checks wLinkDeathTrigger first.
            return;
        }
        ItemDropRule rule = _drops.Rule(SubId);
        if (rule.Treasure == 0) { FinishWithoutCollection(); return; }
        bool doubled = player.Inventory.IsRingActive(RingId.GoldJoy) ||
            rule.JoyRing != 0 && player.Inventory.ActiveRing == rule.JoyRing;
        player.Inventory.GiveTreasure(rule.Treasure,doubled ? rule.DoubledParameter : rule.Parameter);
        if (SubId == ItemDropDatabase.FiftyOreChunks)
            (OreFiftyCollected ?? throw new InvalidOperationException("PART_ITEM_DROP:$0e collection requires its room-flag owner."))();

        if (_collectionSound != SoundId.MusNone)
            _soundRequested(_collectionSound);
        Collected = true;
        Finished = true;
        Visible = false;
    }

    private void FinishWithoutCollection()
    {
        Finished = true;
        Visible = false;
    }

    private bool IsSideScrolling() =>
        (_room.TilesetFlags & TilesetFlagSideScroll) != 0;

    private Texture2D BuildTexture(
        ItemDropDatabaseVisualRecord visual,
        bool flipX = false)
    {
        Image source = OracleGraphicsCache.LoadImage(
            AssetRoot + "gfx/spr_common_items.png");

        AnimationFrameDefinition[] frames =
            OracleGraphicsCache.GetAnimationDefinition(visual.Animation).Frames;
        if (frames.Length == 0)
            throw new InvalidOperationException(
                $"PART_ITEM_DROP ${visual.SubId:x2} has malformed animation data.");
        string encodedOam = frames[0].EncodedOam;
        if (flipX)
            encodedOam = ToggleOamHorizontalFlip(encodedOam, visual.SubId);
        return OracleOamCompositor.BuildOamTexture(
            source, encodedOam, visual.TileBase, visual.Palette);
    }

    private static string ToggleOamHorizontalFlip(string encodedOam, int subId)
    {
        int loopMarker = encodedOam.LastIndexOf('~');
        if (loopMarker >= 0)
            encodedOam = encodedOam[..loopMarker];

        string[] blocks = encodedOam.Split(
            ';', StringSplitOptions.RemoveEmptyEntries);
        for (int blockIndex = 0; blockIndex < blocks.Length; blockIndex++)
        {
            string[] fields = blocks[blockIndex].Split(',');
            if (fields.Length != 4 ||
                !int.TryParse(fields[3], out int flags) ||
                flags is < byte.MinValue or > byte.MaxValue)
            {
                throw new InvalidOperationException(
                    $"PART_ITEM_DROP ${subId:x2} has malformed OAM data '{blocks[blockIndex]}'.");
            }

            fields[3] = (flags ^ 0x20).ToString();
            blocks[blockIndex] = string.Join(',', fields);
        }
        return string.Join(';', blocks);
    }
}

internal enum DropState
{
    Initializing,
    Bouncing,
    Grounded,
    Attached
}

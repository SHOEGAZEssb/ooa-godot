
namespace Oracles;

/// <summary>
/// ITEM_BRACELET ($16) parent and its lifted-metatile child. The controller
/// retains the original grab, pull, lift, carry, throw, and impact boundaries
/// while room/entity systems own the tile mutation, drops, combat, and effects.
/// </summary>
public sealed class BraceletController
{
    private string AssetRoot => _rooms.AssetRoot;

    internal event Action<BraceletTileLifted>? TileLifted;

    private static readonly Vector2I[] WallOffsets =
    [
        new(0, -5), new(7, 0), new(0, 7), new(-8, 0)
    ];

    private readonly Node _worldRoot;
    private readonly RoomSession _rooms;
    private readonly BreakableTileDatabase _breakables;
    private readonly RoomView _roomView;
    private readonly RoomEntityManager _entities;
    private readonly CombatController _combat;
    private readonly OracleSaveData _saveData;
    private readonly Action<int> _playSound;
    private readonly Func<long> _animationTick;
    private readonly BraceletDatabaseRecord _record;

    private BraceletState _state;
    private int _counter;
    private bool _nativeThrowAnimation;
    private int _targetPackedPosition = -1;
    private byte _targetTile;
    private BreakableTileRecord _targetRecord;
    private BraceletLiftedObject? _object;
    private IBraceletPullInteractableRoomEntity? _pullInteraction;
    private bool _leverParentReady;
    private int _breakEffect;

    internal BraceletState State => _state;
    // bombsBraceletParent.s shares state 2 for both tile/entity lifts,
    // with an explicit one-visit transition to state 5 for lever pulling.
    internal int? NativeParentState => _state switch
    {
        BraceletState.SeekingWall => 0,
        BraceletState.GrabbingWall => 1,
        BraceletState.Lifting or BraceletState.LiftingEntity => 2,
        BraceletState.Holding or BraceletState.HoldingEntity => 3,
        BraceletState.Throwing => 4,
        BraceletState.PullingInteraction => _leverParentReady ? 5 : 2,
        _ => null
    };
    internal bool NativeLiftAnimationActive => _state is BraceletState.Lifting or BraceletState.LiftingEntity;
    internal bool NativeThrowAnimationActive => _state == BraceletState.Throwing && _nativeThrowAnimation &&
        _rooms.RuntimeState.ReadWramByte(0xd201) == TreasureId.Bracelet;
    internal bool NativeLeverAnimationActive => _state == BraceletState.PullingInteraction &&
        _rooms.RuntimeState.ReadWramByte(0xd201) == TreasureId.Bracelet;
    internal bool NativeWallAnimationActive => _state == BraceletState.GrabbingWall &&
        _rooms.RuntimeState.ReadWramByte(0xd201) == TreasureId.Bracelet;
    internal bool NativeWallPullTerminal => NativeWallAnimationActive &&
        (_rooms.RuntimeState.ReadWramByte(0xd221) & 0x80) != 0;
    internal BraceletLiftedObject? LiftedObject => _object;
    internal byte LiftedTileId => _targetTile;
    internal int NativeThrowGravity => _record.Gravity;
    // The parent consumes the retained source tile to select the throw path;
    // the child retains its real debris selector until release/impact.
    internal int? NativeParentLiftedTile => NativeHeldTile ? _targetTile : null;
    internal int? NativeChildBreakEffect => _object is not null && _targetTile != _record.BouncingTile
        ? _breakEffect : null;
    internal bool HoldingTile => _state == BraceletState.Holding;
    internal bool NativeHeldTile => _state is BraceletState.Lifting or BraceletState.Holding &&
        _object is { Thrown: false, NativeDropPending: false };

    public BraceletController(
        Node worldRoot,
        RoomSession rooms,
        BreakableTileDatabase breakables,
        RoomView roomView,
        RoomEntityManager entities,
        CombatController combat,
        OracleSaveData saveData,
        Action<int> playSound,
        Func<long> animationTick)
    {
        if (rooms.AssetRoot != entities.AssetRoot || rooms.AssetRoot != breakables.AssetRoot ||
            !ReferenceEquals(rooms.RuntimeState, entities.RuntimeState) || !ReferenceEquals(rooms.SaveData, saveData) ||
            !combat.UsesOwners(rooms, entities))
            throw new ArgumentException("Bracelet input requires the selected room, entity, combat and save owners.");
        _worldRoot = worldRoot;
        _rooms = rooms;
        _breakables = breakables;
        _roomView = roomView;
        _entities = entities;
        _combat = combat;
        _saveData = saveData;
        _playSound = playSound;
        _animationTick = animationTick;
        _record = BraceletDatabase.For(AssetRoot).Data;
    }

    /// <summary>
    /// Admits the equipped held input even away from walls. True means the Bracelet
    /// immobilizes Link this update.
    /// </summary>
    public bool TryUse(Player player, bool primaryButton)
    {
        if (_state != BraceletState.Idle || !CanSeekGrab(player))
            return false;

        ParentItemAnimationState.Begin(_rooms.RuntimeState, 2, TreasureId.Bracelet, 0);
        ParentItemButtons.Set(_rooms.RuntimeState, 2, primaryButton ? 1 : 2);
        _state = BraceletState.SeekingWall;
        _counter = 0;
        return SeekGrab(player, primaryButton);
    }

    private bool CanSeekGrab(Player player) =>
        !_entities.ReservedBraceletChildActive &&
        (!_record.StumpBlocked || player.World.GetActiveTerrain(player.Position).Terrain.Type != TerrainType.Stump) &&
        (player.IsCarryingObject || player.IsOnGroundForBracelet);

    // parentItemCode_bracelet state0 repeats the object and wall probes
    // on every held visit. The grabbable buffer comes from the preceding
    // object pass, including actors which only became grabbable afterward.
    private bool SeekGrab(Player player, bool primaryButton)
    {
        // state0 skips both grab probes while another item's use byte is set.
        if (player.NativeItemUseActive)
        {
            PublishSeekingDirection(player);
            return false;
        }
        bool wasCarrying = player.IsCarryingObject;
        if (_entities.TryUseBracelet(
                player,
                Vector2I.Zero,
                out IBraceletPullInteractableRoomEntity? pullInteraction))
        {
            if (pullInteraction is not null)
            {
                _pullInteraction = pullInteraction;
                _leverParentReady = false;
                // linkState01@notInAir restores collisionType bit 7 after
                // checkUseItems, including the lever's $c2/$83 grab states.
                // The lever has no lifted child requiring collision suppression.
                player.SetBraceletLiftCollisionsDisabled(false);
                _state = BraceletState.PullingInteraction;
                ParentItemAnimationState.Begin(_rooms.RuntimeState, 2, TreasureId.Bracelet, 0x0f);
                BraceletLiftSequence.Begin(_rooms.RuntimeState, AssetRoot);
                ParentItemAnimationState.SetTurningLocked(_rooms.RuntimeState, 2, TreasureId.Bracelet, true);
                _playSound(_record.PickupSound);
                return true;
            }
            if (wasCarrying && !player.IsCarryingObject)
            {
                _nativeThrowAnimation = BraceletLiftSequence.BeginThrow(_rooms.RuntimeState, AssetRoot, TreasureId.Bracelet);
                _counter = 0;
                ParentItemAnimationState.SetTurningLocked(_rooms.RuntimeState, 2, TreasureId.Bracelet, true);
                _state = BraceletState.Throwing;
            }
            if (!wasCarrying && player.IsCarryingObject)
                BeginEntityLift(player, primaryButton);
            return true;
        }
        if (player.IsCarryingObject)
            return false;

        // State0 with no grab only writes wBraceletGrabbingNothing. Link
        // still reaches movement/standing animation on this allocation update.
        return TryBeginWallGrab(player);
    }

    /// <summary>
    /// Advances one original Bracelet parent/child update. Returns true only
    /// while the parent has Link movement disabled.
    /// </summary>
    public bool Update(
        Player player,
        Vector2 movementInput,
        bool primaryHeld,
        bool secondaryHeld,
        bool itemButtonJustPressed)
    {
        bool assignedButtonHeld = ParentItemButtons.IsHeld(_rooms.RuntimeState, 2, primaryHeld, secondaryHeld);
        switch (_state)
        {
            case BraceletState.HoldingEntity:
                if (!player.IsCarryingObject)
                {
                    ResetParent(player);
                    return false;
                }
                goto case BraceletState.Idle;

            case BraceletState.Idle:
                // non-tile Bracelet objects (for example Pumpkin Head's
                // exposed head) own their carried state. State 3 of the
                // original parent checks either newly pressed item button to
                // release such an object, regardless of which button started
                // the lift.
                if (player.IsCarryingObject && itemButtonJustPressed &&
                    _entities.TryUseBracelet(
                        player,
                        player.SelectCarriedObjectReleaseDirection(
                            movementInput)))
                {
                    player.SetBraceletEntityLiftFrame(null);
                    _nativeThrowAnimation = BraceletLiftSequence.BeginThrow(_rooms.RuntimeState, AssetRoot, TreasureId.Bracelet);
                    player.SetBraceletActionPose(
                        BraceletActionPose.Throw, publishParentGraphic: !_nativeThrowAnimation);
                    _playSound(_record.ThrowSound);
                    _counter = 0;
                    ParentItemAnimationState.SetTurningLocked(_rooms.RuntimeState, 2, TreasureId.Bracelet, true);
                    _state = BraceletState.Throwing;
                    return true;
                }
                return false;

            case BraceletState.SeekingWall:
                if (!assignedButtonHeld || !CanSeekGrab(player))
                {
                    ResetParent(player);
                    return false;
                }
                return SeekGrab(player, ParentItemButtons.Read(_rooms.RuntimeState, 2) == 1);

            case BraceletState.GrabbingWall:
                return UpdateWallGrab(
                    player, movementInput, assignedButtonHeld);

            case BraceletState.PullingInteraction:
                bool canHoldLever = !player.TopDownSwimming && !player.SideScrollSwimming &&
                    (!_leverParentReady || assignedButtonHeld && player.KnockbackFrames == 0);
                Vector2 leverInput = Vector2.Zero;
                // state 2 first changes to state 5 and loads LIFT_2. State 5
                // advances its 1/40/20 animation only with the counter-direction
                // held; the interaction consumes animParameter after this phase.
                if (!_leverParentReady)
                {
                    // State2 advances LIFT_4 once before selecting LIFT_2.
                    LinkNativeAnimationDatabase.For(AssetRoot).Animate(_rooms.RuntimeState, page: 0xd2);
                    LinkNativeAnimationDatabase.For(AssetRoot).Set(_rooms.RuntimeState, 0x13, page: 0xd2);
                    _leverParentReady = true;
                }
                else if (movementInput.Dot(-(Vector2)player.FacingVector) <= 0.5f)
                    LinkNativeAnimationDatabase.For(AssetRoot).Set(_rooms.RuntimeState, 0x13, page: 0xd2);
                else
                {
                    LinkNativeAnimationDatabase.For(AssetRoot).Animate(_rooms.RuntimeState, page: 0xd2);
                    // The interaction checks the live parent parameter,
                    // rather than maintaining a second pull-phase clock.
                    if (_rooms.RuntimeState.ReadWramByte(0xd221) != 0) leverInput = movementInput;
                }
                if (_pullInteraction is not null &&
                    _pullInteraction.UpdateBraceletPull(
                        player, leverInput, canHoldLever))
                {
                    return true;
                }
                _pullInteraction = null;
                ResetParent(player);
                return false;

            case BraceletState.Lifting:
                UpdateLift(player);
                return _state == BraceletState.Lifting;

            case BraceletState.LiftingEntity:
                UpdateEntityLift(player);
                return _state == BraceletState.LiftingEntity;

            case BraceletState.Holding:
                if (itemButtonJustPressed || player.NativeContactSignal)
                {
                    Throw(player, movementInput);
                    return true;
                }
                return false;

            case BraceletState.Throwing:
                // The live native parent owns its terminal animation. A
                // legacy unbound presentation path keeps its existing timing
                // and is not published as a native cursor.
                if (NativeThrowAnimationActive
                    ? BraceletLiftSequence.AdvanceThrow(_rooms.RuntimeState, AssetRoot)
                    : ++_counter > _record.ThrowFrames)
                {
                    ParentItemAnimationState.Clear(_rooms.RuntimeState, 2, TreasureId.Bracelet);
                    player.ClearBraceletActionPose();
                    _state = _object is null
                        ? BraceletState.Idle
                        : BraceletState.Projectile;
                    return false;
                }
                return true;

            case BraceletState.Projectile:
                return false;

            default:
                throw new InvalidOperationException(
                    $"Unsupported Bracelet state {_state}.");
        }
    }

    internal void QueueScriptDrop(Player player)
    {
        if (_object is not { Thrown: false, NativeDropPending: false } ||
            _state is not (BraceletState.Lifting or BraceletState.Holding))
        {
            Interrupt(player, discard: false);
            return;
        }

        // dropLinkHeldItem marks the live state-$02 child with substate 3.
        // The script clears the parent and grab control; the child stays at
        // its published position until its next ITEM dispatch.
        _object.QueueNativeDrop(_worldRoot, player.PrecisePosition);
        ParentItemAnimationState.Clear(_rooms.RuntimeState, 2, TreasureId.Bracelet);
        player.SetBraceletLiftCollisionsDisabled(false);
        player.ClearBraceletActionPose();
        player.SetBraceletEntityLiftFrame(null);
        player.EndCarriedObjectPose();
        _state = BraceletState.Projectile;
    }

    internal void Interrupt(Player player, bool discard)
    {
        ParentItemAnimationState.Clear(_rooms.RuntimeState, 2, TreasureId.Bracelet);
        if (_state == BraceletState.Idle)
            return;

        if (_pullInteraction is not null)
        {
            _pullInteraction.CancelBraceletPull(player);
            _pullInteraction = null;
            ResetParent(player);
            return;
        }

        player.SetBraceletLiftCollisionsDisabled(false);
        player.ClearBraceletActionPose();
        player.SetBraceletEntityLiftFrame(null);
        player.EndCarriedObjectPose(interrupted: _state == BraceletState.LiftingEntity);
        if (_object is null)
        {
            ResetParent(player);
            return;
        }

        if (discard)
        {
            DeleteObject();
            _state = BraceletState.Idle;
            return;
        }

        // bombsBraceletParent state3 unlinks the child before throwing.
        // dropLinkHeldItem only releases a held state2 object; an airborne
        // ITEM $16 keeps its world position, angle and velocity in state3.
        if (_object.Thrown || _object.NativeDropPending)
        {
            _state = BraceletState.Projectile;
            return;
        }

        Vector2I heldOffset = new(
            Mathf.RoundToInt(_object.Position.X),
            Mathf.RoundToInt(_object.Position.Y));
        ReleaseObject(
            player,
            heldOffset,
            Vector2I.Zero,
            speedZ: 0,
            speedRaw: ObjectSpeed.Speed0);
        _state = BraceletState.Projectile;
    }

    internal void ClearParent(Player player)
    {
        ParentItemAnimationState.Clear(_rooms.RuntimeState, 2, TreasureId.Bracelet);
        if (_state is BraceletState.Throwing or BraceletState.Projectile)
        {
            player.ClearBraceletActionPose();
            _state = _object is null ? BraceletState.Idle : BraceletState.Projectile;
            return;
        }
        Interrupt(player, discard: false);
    }

    private void PublishSeekingDirection(Player player) =>
        _rooms.RuntimeState.SetField("wBraceletGrabbingNothing", (byte)(0x80 | OracleObjectMath.StrictCardinalDirectionIndex(player.FacingVector)));

    private bool TryBeginWallGrab(Player player)
    {
        OracleRoomData room = _rooms.CurrentRoom;
        Vector2 point = WallPoint(player);
        if (!HasPublishedWall(player))
        {
            PublishSeekingDirection(player);
            return false;
        }

        _targetPackedPosition = room.GetPackedPosition(point);
        _targetTile = room.GetMetatile(point);
        _breakables.TryGet(
            room.ActiveCollisions, _targetTile, out _targetRecord);
        _counter = 0;
        _state = BraceletState.GrabbingWall;
        _rooms.RuntimeState.SetField("wLinkGrabState", 0x41);
        ParentItemAnimationState.Begin(_rooms.RuntimeState, 2, TreasureId.Bracelet,
            LinkItemDatabase.For(AssetRoot).ParentAnimationPriority(TreasureId.Bracelet));
        LinkNativeAnimationDatabase.For(AssetRoot).Set(_rooms.RuntimeState, 0x14, page: 0xd2);
        ParentItemAnimationState.SetTurningLocked(_rooms.RuntimeState, 2, TreasureId.Bracelet, true);
        player.SetBraceletActionPose(BraceletActionPose.Pull, publishParentGraphic: false);
        return true;
    }

    private bool UpdateWallGrab(
        Player player,
        Vector2 movementInput,
        bool assignedButtonHeld)
    {
        if (!assignedButtonHeld || !StillFacingTarget(player))
        {
            ResetParent(player);
            return false;
        }

        Vector2 opposite = -(Vector2)player.FacingVector;
        if (movementInput.Dot(opposite) <= 0.5f)
        {
            // The source reloads LINK_ANIM_MODE_LIFT_3 on every
            // non-opposite visit, resetting the actual animation cursor.
            LinkNativeAnimationDatabase.For(AssetRoot).Set(_rooms.RuntimeState, 0x14, page: 0xd2);
            player.SetBraceletActionPose(BraceletActionPose.Pull, publishParentGraphic: false);
            return true;
        }

        LinkNativeAnimationDatabase.For(AssetRoot).Animate(_rooms.RuntimeState, page: 0xd2);
        player.SetBraceletActionPose(BraceletActionPose.PullStrain, publishParentGraphic: false);
        if (NativeWallPullTerminal)
            TryLiftTarget(player); // a failed attempt keeps advancing the original terminal frame.
        return true;
    }

    private bool TryLiftTarget(Player player)
    {
        OracleRoomData room = _rooms.CurrentRoom;
        if (!_targetRecord.AllowsSource(BreakableTileDatabase.SourceBracelet))
            return false;

        Vector2 tileCenter = PackedPositionCenter(_targetPackedPosition);
        Texture2D texture = room.BuildMimickedMetatileTexture(tileCenter);
        if (_breakables.TryBreak(
                room,
                BreakableTileDatabase.SourceBracelet,
                tileCenter,
                _saveData,
                _rooms.ActiveGroup,
                _animationTick,
                LinkedRoomNeighbor,
                out BreakableTileBreak result) !=
            BreakableTileBreakStatus.Broken)
        {
            return false;
        }
        result.ApplyCommonEffects(_playSound, _entities.SpawnBreakableDrop);

        // bombsBraceletParent writes enabled=$03 while the physical
        // reserved metatile child is held; itemBeginThrow clears bit 1.
        _rooms.RuntimeState.SetWramByte(0xdc00, 3);
        _object = new BraceletLiftedObject
        {
            Name = $"LiftedTile_{_targetTile:x2}"
        };
        _object.Initialize(texture);
        _object.BindTerrainShadow(room, () => _entities.FrameCounter,
            position => _entities.WorldToScreen(position));
        _object.BindMovementMemory(_entities.RuntimeState);
        player.AddChild(_object);
        _object.SetHeldOffset(GetLiftOffset(player, 0));
        _breakEffect = _targetRecord.Effect;
        _counter = 0;
        _state = BraceletState.Lifting;
        ParentItemAnimationState.Begin(_rooms.RuntimeState, 2, TreasureId.Bracelet, 0x0f);
        BraceletLiftSequence.Begin(_rooms.RuntimeState, AssetRoot);
        ParentItemAnimationState.SetTurningLocked(_rooms.RuntimeState, 2, TreasureId.Bracelet, true);
        player.SetBraceletLiftCollisionsDisabled(true);
        _playSound(_record.PickupSound);
        _roomView.QueueRedraw();
        TileLifted?.Invoke(new BraceletTileLifted(
            _rooms.ActiveGroup,
            room.Id,
            _targetPackedPosition,
            _targetTile,
            result.Replacement,
            tileCenter));
        return true;
    }

    private int? LinkedRoomNeighbor(Vector2I direction) =>
        _rooms.TryGetNeighbor(direction, out int neighbor) ? neighbor : null;

    private void UpdateLift(Player player)
    {
        if (_object is null)
        {
            ResetParent(player);
            return;
        }

        if (!BraceletLiftSequence.Advance(
                player,
                _rooms.RuntimeState,
                AssetRoot,
                stage => _object.SetHeldOffset(
                    GetLiftOffset(player, stage))))
        {
            return;
        }

        player.SetBraceletLiftCollisionsDisabled(false);
        ParentItemAnimationState.SetTurningLocked(_rooms.RuntimeState, 2, TreasureId.Bracelet, false);
        player.BeginCarriedObjectPose();
        _state = BraceletState.Holding;
        _counter = 0;

    }

    private void BeginEntityLift(Player player, bool primaryButton)
    {
        ParentItemAnimationState.Begin(_rooms.RuntimeState, 2, TreasureId.Bracelet, 0x0f);
        ParentItemAnimationState.SetTurningLocked(_rooms.RuntimeState, 2, TreasureId.Bracelet, true);
        ParentItemButtons.Set(_rooms.RuntimeState, 2, primaryButton ? 1 : 2);
        BraceletLiftSequence.Begin(_rooms.RuntimeState, AssetRoot);
        player.SetBraceletActionPose(BraceletActionPose.PullStrain, publishParentGraphic: false);
        player.SetBraceletEntityLiftFrame(0);
        _counter = 0;
        _state = BraceletState.LiftingEntity;
        player.SetBraceletLiftCollisionsDisabled(true);
        _playSound(_record.PickupSound);
    }

    private void UpdateEntityLift(Player player)
    {
        // bombsBraceletParent.s state2 checks wLinkGrabState before advancing
        // the lift animation. An expiring native object can clear that owner
        // during the later enemy/part pass of the preceding update.
        if (!player.IsCarryingObject)
        {
            ResetParent(player);
            return;
        }
        if (!BraceletLiftSequence.Advance(
                player,
                _rooms.RuntimeState,
                AssetRoot,
                stage => player.SetBraceletEntityLiftFrame(stage)))
        {
            return;
        }

        player.SetBraceletEntityLiftFrame(null);
        player.SetBraceletLiftCollisionsDisabled(false);
        ParentItemAnimationState.SetTurningLocked(_rooms.RuntimeState, 2, TreasureId.Bracelet, false);
        player.BeginCarriedObjectPose();
        _counter = 0;
        _state = BraceletState.HoldingEntity;
    }

    internal void UpdateHeldPosition(Player player)
    {
        if (_state == BraceletState.Holding)
            _object?.SetHeldOffset(CarriedObjectMotion.HeldOffset(player));
        if (_state is BraceletState.Lifting or BraceletState.Holding)
            _object?.PublishHeldPosition(player.PrecisePosition);
    }

    private void Throw(Player player, Vector2 movementInput)
    {
        if (_object is null)
        {
            ResetParent(player);
            return;
        }

        Vector2I heldOffset = CarriedObjectMotion.HeldOffset(player);
        Vector2I direction =
            player.SelectCarriedObjectReleaseDirection(movementInput);
        bool dropped = direction == Vector2I.Zero;
        ReleaseObject(
            player,
            heldOffset,
            direction,
            dropped ? 0 : _record.InitialSpeedZ,
            dropped
                ? ObjectSpeed.Speed0
                : RingEffects.UsesStrongThrow(player.Inventory)
                    ? _record.TossSpeedRaw
                    : _record.SpeedRaw);
        player.EndCarriedObjectPose();
        _nativeThrowAnimation = BraceletLiftSequence.BeginThrow(_rooms.RuntimeState, AssetRoot, TreasureId.Bracelet);
        player.SetBraceletActionPose(BraceletActionPose.Throw, publishParentGraphic: !_nativeThrowAnimation);
        _playSound(_record.ThrowSound);
        _counter = 0;
        ParentItemAnimationState.SetTurningLocked(_rooms.RuntimeState, 2, TreasureId.Bracelet, true);
        _state = BraceletState.Throwing;
    }

    private void ReleaseObject(
        Player player,
        Vector2I heldOffset,
        Vector2I direction,
        int speedZ,
        int speedRaw)
    {
        if (_object is null)
            return;

        Vector2 groundPosition =
            player.Position + new Vector2(heldOffset.X, 0) +
            player.FacingVector;
        _object.Release(
            _worldRoot,
            groundPosition,
            heldOffset.Y << 8,
            speedZ,
            direction,
            speedRaw);
    }

    internal void FinishScreenTransition()
    {
        // The reserved item-$dc child is not an entity-manager allocation,
        // but bank1.clearItemsWithEnabled2 retires it with outgoing items.
        if ((_rooms.RuntimeState.ReadWramByte(0xdc00) & 3) != 2) return;
        DeleteObject();
        FinishProjectileState();
    }

    internal void AdvanceProjectile(Player player)
    {
        if (_object is { NativeDropPending: true })
            _object.BeginPendingNativeDrop(player.FacingVector);
        if (_object is null || !_object.Thrown)
            return;

        // The parent release (or script drop) queues the physical throw.
        // Only this ITEM visit runs itemBeginThrow and clears the held bit.
        int enabled = _rooms.RuntimeState.ReadWramByte(0xdc00);
        if ((enabled & 2) != 0)
            _rooms.RuntimeState.SetWramByte(0xdc00, (byte)(enabled & ~2));

        OracleRoomData room = _rooms.CurrentRoom;
        Vector2 ground = _object.GroundPosition;
        if (!room.WithinNativeObjectBoundary(ground))
        {
            DeleteObject();
            FinishProjectileState();
            return;
        }

        // native tile collision reads YH/XH, ignoring the item's low bytes.
        Vector2 front = OracleObjectMath.ToPixelPosition(ground) + CarriedObjectMotion.ThrowCollisionOffset(
            _object.ThrowDirection);
        if (_object.ThrowDirection != Vector2I.Zero &&
            room.NativeThrowTileCollision(front, _rooms.RuntimeState) &&
            !_object.CanPassSolidTile(room, front))
        {
            if (_targetTile == _record.BouncingTile)
                _object.StopLateral();
            else
            {
                BreakObject(ground);
                return;
            }
        }

        _object.AdvanceLateral();
        if (_object.AdvanceVertical(_record.Gravity))
        {
            if (_targetTile == _record.BouncingTile)
            {
                Vector2 position = _object.GroundPosition;
                HazardType hazard = room.GetTerrainInfo(position + new Vector2(0, 5)).Hazard;
                if (hazard != HazardType.None)
                {
                    _entities.SpawnItemHazardEffect(position, hazard, ObjectFellInHoleKind.BraceletObject);
                    DeleteObject();
                    FinishProjectileState();
                    return;
                }
                _playSound(SoundId.SndBombLand);
                if (!_object.Bounce(BombDatabase.For(AssetRoot).Data))
                    return;
                BreakObject(position);
                return;
            }
            BreakObject(_object.GroundPosition);
            return;
        }

        // ITEM_BRACELET collision type $16 selects the target's collision-table
        // effect after the item update. Its Y/X values remain the ground-space
        // coordinates while zh is compared independently with a strict
        // seven-pixel range.
        _entities.ApplyThrownObjectHit(
            _object.CollisionBounds(
                _record.RadiusX, _record.RadiusY),
            _object.ZFixed >> 8,
            _record.CollisionZRadius,
            _record.Damage);
    }

    private void BreakObject(Vector2 position)
    {
        // itemMakeInteractionForBreakableTile copies only YH/XH. Debris
        // interactions start with zero fractional position bytes.
        position = OracleObjectMath.ToPixelPosition(position);
        if (_targetTile == _record.BouncingTile)
        {
            if (_entities.InteractionSlotAvailable)
                _entities.Spawn<StationaryDebrisEffect>(new PuzzlePuffSpawn(position, SoundId.SndPoof, ZHigh: _object!.ZFixed >> 8));
            DeleteObject();
            FinishProjectileState();
            return;
        }
        // objectReplaceWithAnimationIfOnHazard precedes the stored breakable
        // interaction on both lateral collision and ground contact.
        // objectCheckIsOnHazard returns before the YH+$05 probe while
        // zh is negative. An airborne wall impact creates ordinary debris.
        HazardType hazard = _object!.ZFixed < 0 ? HazardType.None :
            _rooms.CurrentRoom.GetTerrainInfo(position + new Vector2(0, 5)).Hazard;
        if (hazard != HazardType.None)
        {
            _entities.SpawnItemHazardEffect(
                position,
                hazard,
                ObjectFellInHoleKind.BraceletObject);
            DeleteObject();
            FinishProjectileState();
            return;
        }

        _combat.SpawnBreakEffect(position, _breakEffect);
        DeleteObject();
        FinishProjectileState();
    }

    // clearItems removes the reserved physical slot without a collision,
    // drop, break effect or change to a still-running throw animation.
    internal void ClearPhysicalChild()
    {
        DeleteObject();
        if (_state == BraceletState.Projectile)
            _state = BraceletState.Idle;
    }

    private void DeleteObject()
    {
        if (_object is null)
            return;
        Node? parent = _object.GetParent();
        parent?.RemoveChild(_object);
        _object.QueueFree();
        _object = null;
        _rooms.RuntimeState.SetWramByte(0xdc00, 0);
    }

    private void FinishProjectileState()
    {
        if (_state != BraceletState.Throwing)
            _state = BraceletState.Idle;
    }

    private void ResetParent(Player player)
    {
        if (_state == BraceletState.GrabbingWall) _rooms.RuntimeState.SetField("wLinkGrabState", 0);
        ParentItemAnimationState.Clear(_rooms.RuntimeState, 2, TreasureId.Bracelet);
        player.SetBraceletLiftCollisionsDisabled(false);
        player.ClearBraceletActionPose();
        player.SetBraceletEntityLiftFrame(null);
        _counter = 0;
        _targetPackedPosition = -1;
        _targetTile = 0;
        _targetRecord = default;
        _pullInteraction = null;
        _state = BraceletState.Idle;
    }

    // checkUseItems runs before the next Link movement probes. Read the
    // previous native adjacent-wall publication, not fresh geometry.
    private bool HasPublishedWall(Player player) =>
        RoomCollision.HasFullWall(_rooms.RuntimeState.ReadWramByte(0xd033), player.FacingVector);

    private bool StillFacingTarget(Player player)
    {
        OracleRoomData room = _rooms.CurrentRoom;
        Vector2 point = WallPoint(player);
        return HasPublishedWall(player) &&
            room.GetPackedPosition(point) == _targetPackedPosition &&
            room.GetMetatile(point) == _targetTile;
    }

    private static Vector2 WallPoint(Player player)
    {
        int direction = OracleObjectMath.StrictCardinalDirectionIndex(
            player.FacingVector);
        return player.Position + WallOffsets[direction];
    }

    private Vector2I GetLiftOffset(Player player, int frame) =>
        BraceletWeightDatabase.For(AssetRoot).LiftOffset(
            player.BraceletObjectWeight, frame,
            OracleObjectMath.StrictCardinalDirectionIndex(player.FacingVector));

    private static Vector2 PackedPositionCenter(int packedPosition) =>
        new(
            (packedPosition & 0x0f) * OracleRoomData.MetatileSize + 8,
            (packedPosition >> 4) * OracleRoomData.MetatileSize + 8);

}

internal readonly record struct BraceletTileLifted(
    int Group,
    int Room,
    int PackedPosition,
    byte SourceTile,
    byte ReplacementTile,
    Vector2 Position);

internal enum BraceletState
{
    Idle,
    SeekingWall,
    GrabbingWall,
    PullingInteraction,
    Lifting,
    LiftingEntity,
    HoldingEntity,
    Holding,
    Throwing,
    Projectile
}

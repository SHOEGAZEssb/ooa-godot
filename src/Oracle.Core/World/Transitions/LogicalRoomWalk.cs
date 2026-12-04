namespace Oracle.Core;

/// <summary>The ground data needed to admit a logical room without creating a room-specific actor.</summary>
public sealed record LogicalRoomGround(LayoutAddress Address, TilesetFields Tileset, RoomCollision Collision, RoomTerrain Terrain)
{
    public bool Large => Address.Group >= 4;
    public bool Outdoors => (Tileset.Flags & 1) != 0;
    public bool SideView => (Tileset.Flags & 0x20) != 0;
    public byte DungeonIndex { get; init; } = 0xff;
}

/// <summary>Ordinary ground movement and same-tileset scrolls between admitted rooms.</summary>
public sealed class LogicalRoomWalk(GroundWalking walking, OverworldEdges edges, WarpCatalog warps,
    Func<LayoutAddress, LogicalRoomGround?> admit, LogicalRoomGround initial, WalkingPosition start)
{
    private sealed record Transition(ScreenEdge Direction, LogicalRoomGround Destination, WalkingPosition Start,
        DoorVisit? Doors);
    private sealed record DoorVisit(RoomTileState Tiles, SmallKeyDoors? Keys, EnemyGateShutters? Gates,
        TriggerShutters? TriggerGates, bool PartialCount);
    private bool _partialEnemyCount;
    private WalkingPosition _checkpoint = start;
    private sealed record SideEntry(LogicalRoomGround Source, LogicalRoomGround Destination, SideViewStairLink Link);
    private SideEntry? _sideEntry;
    private SideViewVisit? _sideVisit;
    private Func<LayoutAddress, LogicalRoomGround?>? _admitSideView;
    private Func<LogicalRoomGround, SideViewRewardAdmission?>? _admitSideViewReward;
    private readonly RupeeWallet _wallet = new();
    private byte? _enteredSideStair;
    private readonly SideViewDescent _sideDescent = new();

    private sealed record EdgeDeparture(LogicalRoomGround Destination, DirectRoomLanding Landing, WalkingPosition Start);
    private EdgeDeparture? _edgeDeparture;
    private int _edgeDepartureTick;
    private Transition? _transition;
    private RoomDoorway? _doorway;
    private LogicalRoomGround? _doorwayTarget;
    private Func<LogicalRoomGround, RoomWarpTiles?>? _warpGround;
    private WarpSurfaces? _warpSurfaces;
    private byte? _enteredWarpTile;
    private int _scrollTick;
    private DungeonLayoutCatalog? _dungeons;
    private readonly Dictionary<byte, DungeonUnlocks> _doorMemory = [];
    private Func<LogicalRoomGround, DungeonDoorSetup?>? _doorSetup;
    private byte _dungeonVramOriginY;
    private int _frame;
    private Func<LogicalRoomGround, ScreenEdge?, byte, RoomEnemyActors>? _admitEnemies;
    private readonly RoomEnemyMemory _enemyMemory = new();
    private BodyContact _enemyBody;
    private byte _previousButtons;
    private LinkSwordArtwork? _swordArtwork;
    private Func<LogicalRoomGround, SwordTerrainCuts?>? _terrainCuts;
    private Action<byte, WalkingPosition>? _rollTerrainDrop;
    private Func<EnemyLootSource, byte?>? _rollEnemyLoot;
    private readonly RoomGroundDrops _groundDrops = new();
    private int _allowedGroundDrops;
    private RoomTileState _tiles = new(initial.Collision);
    private Func<LogicalRoomGround, FloorBlockAdmission?>? _admitFloorBlocks;
    private FloorBlockSet? _floorBlocks;
    private FloorBlockTrigger? _floorTrigger;
    private bool _hasNativeFloorTrigger;
    private Func<LogicalRoomGround, RoomTileState, RoomRewardScripts>? _admitRewards;
    private RoomRewardScripts? _rewards;
    private Func<LogicalRoomGround, RoomTileState, RoomFloorSwitches?>? _admitFloorSwitches;
    private Func<LogicalRoomGround, RoomChestAdmission?>? _admitChest;
    private Func<LogicalRoomGround, GroundTreasurePlacement?>? _admitTreasure;
    private readonly HashSet<LayoutAddress> _openedChests = [];
    private readonly Dictionary<LayoutAddress, byte> _roomFlags = [];
    private bool _aHeld;
    private int _floorEntranceFacing;
    private byte _queuedClash;
    private byte _queuedClashAngle;

    public LogicalRoomGround Room { get; private set; } = initial;
    public WalkingPosition Position { get; private set; } = start;
    public byte PoseAngle { get; private set; } = 0xff;
    public byte AdjacentWalls { get; private set; }
    public ScreenEdge? Scrolling => _transition?.Direction;
    public LayoutAddress? Destination => _transition?.Destination.Address ?? _doorwayTarget?.Address ?? _edgeDeparture?.Destination.Address;
    public bool DoorwayActive => _doorway is not null || _edgeDeparture is not null;
    public bool EnteringSideView => _sideEntry is not null && _sideVisit is null;
    public bool InSideView => _sideVisit is not null;
    public bool LeavingSideView => _sideVisit?.Departing == true;
    public RoomRewardSession? SideViewReward => _sideVisit?.Reward;
    public int Rupees => _wallet.Balance;
    public SmallRoomScrollFrame ScrollFrame { get; private set; }
    public DungeonScrollFrame? LargeScrollFrame { get; private set; }

    public LinkVitality Vitality { get; } = new();
    public ItemInventory Inventory { get; } = new();
    public DungeonInventory DungeonItems { get; } = new();
    public TreasureChest? Chest { get; private set; }
    public GroundTreasure? RoomTreasure { get; private set; }
    public int HeartPieces { get; private set; }
    public SmallKeyDoors? KeyDoors { get; private set; }
    public EnemyGateShutters? EnemyGates { get; private set; }
    public TriggerShutters? TriggerGates { get; private set; }
    public RoomFloorSwitches? FloorSwitches { get; private set; }
    public byte CollectedRoomFlags => _openedChests.Contains(Room.Address) ? (byte)0x20 : (byte)0;
    public byte RoomFlags => RoomFlagsAt(Room.Address);
    public byte RoomFlagsAt(LayoutAddress address) => (byte)(_roomFlags.GetValueOrDefault(address) |
        (_openedChests.Contains(address) ? 0x20 : 0));
    public LinkSwordSwing Sword { get; } = new();
    public int Facing { get; private set; } = 2;
    public int Frame => _frame;
    public OrdinaryPit? Pit { get; private set; }
    public bool ControlsLocked { get; private set; }
    public bool OnStairs { get; private set; }
    public int CompletedCrossings { get; private set; }
    public byte AngleFor(DPad buttons) => walking.AngleFor(buttons);
    public byte DefeatedSlots => _enemyMemory.DefeatedSlots(Room.Address.Index);
    public RoomEnemyActors? Enemies { get; private set; }
    public LinkRestrictions Restrictions => Enemies?.Restrictions ?? LinkRestrictions.None;
    public MovingFloorBlock? MovingBlock => _floorBlocks?.Moving;
    public bool HasFloorTrigger => _floorTrigger is not null;
    public FloorBlockTriggerTarget? FloorTriggerTarget => _floorTrigger?.Target;
    public int? RoomEnemyCount => (_partialEnemyCount || _hasNativeFloorTrigger) && _floorTrigger is null ? null
        : Enemies?.EnemyCount + (_floorTrigger?.EnemyCount ?? 0);
    public ReadOnlySpan<byte> Collisions => _tiles.Collisions;
    public int TileRevision => _tiles.Revision;
    public IReadOnlyList<GrassDebris> TileDebris => _tiles.CutGrass;
    /// <summary>The supported native item parts still active in the room.</summary>
    public IEnumerable<GroundItemDrop> GroundDrops => _groundDrops.Active;
    public IReadOnlyDictionary<int, byte> ChangedTiles => _tiles.ChangedTiles;
    public IReadOnlyDictionary<int, byte>? DestinationTileChanges => _transition?.Doors?.Tiles.ChangedTiles;
    public IReadOnlyList<RoomRewardCue> RewardCues { get; private set; } = [];
    public IEnumerable<RoomPuff> RewardPuffs => _rewards?.Puffs ?? [];
    public bool RoomScriptChestVisible => _rewards?.HasRevealedChest == true;
    public bool PersistentRevealVisible => _rewards?.PersistentTileVisible(RoomFlags) == true;

    /// <summary>Enable ordinary connected dungeon floors from the ROM's map layout.</summary>
    public void EnableDungeonFloors(DungeonLayoutCatalog floors)
    {
        if (floors.Game != warps.Game)
            throw new ArgumentException("The dungeon floors belong to a different game.", nameof(floors));
        _dungeons = floors;
    }

    /// <summary>Use the room layout's native key doors and ordinary entry shutters.</summary>
    public void EnableDungeonDoors(Func<LogicalRoomGround, DungeonDoorSetup?> setup, ScreenEdge? incoming = null)
    {
        _doorSetup = setup;
        BindDoors(PrepareDoors(Room, _tiles, incoming, Position));
        EnterFloorBlocks();
    }

    private void BindDoors(DoorVisit visit)
        => (_tiles, KeyDoors, EnemyGates, TriggerGates, _partialEnemyCount) =
            (visit.Tiles, visit.Keys, visit.Gates, visit.TriggerGates, visit.PartialCount);

    private DoorVisit PrepareDoors(LogicalRoomGround room, RoomTileState tiles, ScreenEdge? travel, WalkingPosition landing)
    {
        if (room.Outdoors || !room.Large || room.DungeonIndex == 0xff || _doorSetup?.Invoke(room) is not { } setup)
            return new(tiles, null, null, null, false);

        SmallKeyDoors? doors = null;
        if (setup.KeyDoors.Count != 0)
        {
            if (!_doorMemory.TryGetValue(room.DungeonIndex, out var memory))
            {
                memory = new((index, direction) => _dungeons?.Neighbor(
                    new(room.Address.Group, index), room.DungeonIndex, direction)?.Index);
                _doorMemory.Add(room.DungeonIndex, memory);
            }
            doors = new(tiles, room.Address.Index, room.DungeonIndex, setup.KeyDoors, memory, DungeonItems.Keys);
        }
        if (travel is { } incoming)
            EntryShutterPlacement.OpenOnArrival(tiles, setup.EntryShutters, incoming, landing);
        var gates = setup.EnemyGates is { Count: > 0 } placements
            ? new EnemyGateShutters(tiles, placements, travel, landing) : null;
        var triggers = setup.TriggerGates is { Count: > 0 } triggerPlacements ? new TriggerShutters(tiles, triggerPlacements) : null;
        return new(tiles, doors, gates, triggers, setup.EnemyCountIsPartial);
    }

    /// <summary>Admit ordinary floor blocks without replacing Link's movement or pit state.</summary>
    public void EnableFloorBlocks(Func<LogicalRoomGround, FloorBlockAdmission?> factory)
    {
        _admitFloorBlocks = factory;
        EnterFloorBlocks();
    }

    private void EnterFloorBlocks()
    {
        _floorBlocks = null;
        _floorTrigger = null;
        _hasNativeFloorTrigger = false;
        if (!Room.Large || Room.Outdoors || _admitFloorBlocks?.Invoke(Room) is not { Rules.Count: > 0 } setup)
            return;
        var trigger = setup.Trigger;
        var held = setup.HeldTiles;
        _hasNativeFloorTrigger = held is { Count: > 0 } || trigger is not null;
        if (trigger is { } recipe &&
            (!setup.Rules.Any(rule => rule.Source == recipe.Placement.Tile) ||
                recipe.Target == FloorBlockTriggerTarget.EnemyShutter && EnemyGates is null ||
                recipe.Target == FloorBlockTriggerTarget.RoomScript && _admitRewards is null))
            trigger = null;
        if (trigger is { } actual && held is not null)
            held = held.Where(tile => tile != actual.Placement.Tile).ToHashSet();
        _floorBlocks = new(_tiles, Room.Terrain, setup.Rules, held);
        if (trigger is { } bound)
            _floorTrigger = new(bound, _floorBlocks, _tiles);
    }

    /// <summary>Enable supported native tile warps wherever the room catalogs can admit their destination.</summary>
    public void EnableTileDoorways(WarpSurfaces surfaces, Func<LogicalRoomGround, RoomWarpTiles?> lookup)
    {
        if (surfaces.Game != warps.Game)
            throw new ArgumentException("The tile warp data belongs to a different game.", nameof(surfaces));
        (_warpSurfaces, _warpGround) = (surfaces, lookup);
        _enteredWarpTile = (byte)RoomTerrain.TileAt(Position, yOffset: 4);
    }

    /// <summary>Admit correctly composed side-view rooms for supported reciprocal stair warps.</summary>
    public void EnableSideViewStairs(Func<LayoutAddress, LogicalRoomGround?> admission)
        => _admitSideView = admission;

    /// <summary>Attach the imported ground treasure and its text to side-view room admission.</summary>
    public void EnableSideViewRewards(Func<LogicalRoomGround, SideViewRewardAdmission?> admission)
        => _admitSideViewReward = admission;

    /// <summary>Bind the native floor parts independently of their door and script consumers.</summary>
    public void EnableFloorSwitches(Func<LogicalRoomGround, RoomTileState, RoomFloorSwitches?> factory)
    {
        _admitFloorSwitches = factory;
        FloorSwitches = factory(Room, _tiles);
    }

    /// <summary>Bind the rewards supplied by each room's imported native scripts.</summary>
    public void EnableRewards(Func<LogicalRoomGround, RoomTileState, RoomRewardScripts> factory)
    {
        _admitRewards = factory;
        EnterRewards();
        EnterFloorBlocks();
    }

    private void EnterRewards()
    {
        _rewards = _admitRewards?.Invoke(Room, _tiles);
        _rewards?.Restore(RoomFlags);
    }

    /// <summary>Resolve ordinary chest placements without giving unknown treasures a fallback.</summary>
    public void EnableChests(Func<LogicalRoomGround, RoomChestAdmission?> factory)
    {
        _admitChest = factory;
        EnterChest();
    }

    private void EnterChest()
    {
        Chest = null;
        if (_admitChest?.Invoke(Room) is not { } entry ||
            (!entry.Placement.CanAwardDungeonMap && !entry.Placement.CanAwardDungeonKey))
            return;

        Chest = new(_tiles, entry.Placement, placement => DungeonItems.TryGrant(entry.Dungeon, placement), entry.BaseMetatile);
        if (_openedChests.Contains(Room.Address))
            Chest.RestoreOpenTile();
    }

    /// <summary>Admit supported fixed-position ground treasures from the room's object stream.</summary>
    public void EnableGroundTreasures(Func<LogicalRoomGround, GroundTreasurePlacement?> factory)
    {
        _admitTreasure = factory;
        EnterGroundTreasure();
    }

    private void EnterGroundTreasure() => RoomTreasure = _admitTreasure?.Invoke(Room) is { Kind: 0x2b, Subtype: 0 } pickup
        ? new(pickup.Position, RoomFlags, () => HeartPieces++)
        : null;

    /// <summary>Attach the room's supported enemies and the native body-contact profile.</summary>
    public void EnableEnemies(Func<LogicalRoomGround, ScreenEdge?, byte, RoomEnemyActors> factory, BodyContact body,
        ScreenEdge? incoming = null)
    {
        (_admitEnemies, _enemyBody) = (factory, body);
        EnterEnemies(incoming);
    }

    private void EnterEnemies(ScreenEdge? incoming)
    {
        if (_admitEnemies is { } factory)
            Enemies = factory(Room, incoming, _enemyMemory.Enter(Room.Address.Index));
    }

    /// <summary>Enable native ground pits, recoil recovery and stairs for an admitted room.</summary>
    public void EnableGroundEffects(int initialFacing = 2)
    {
        if ((uint)initialFacing > 3)
            throw new ArgumentOutOfRangeException(nameof(initialFacing));
        Pit = new OrdinaryPit(Position);
        _floorEntranceFacing = Facing = initialFacing;
    }

    public EnemyContact? ApplyEnemyContact(DarknutPatrol darknut, SwordImpact outgoing = SwordImpact.None)
    {
        if (Scrolling is not null || DoorwayActive || Pit?.ControlsLocked == true || !Vitality.CanBeHit ||
            darknut.ContactWith(Position, outgoing) is not { } hit)
            return null;
        return Vitality.QueueHit(hit) ? hit.Source : null;
    }

    public SwordImpact ResolveSword(LinkSwordArtwork artwork, DarknutPatrol darknut)
    {
        if (!Sword.Active || Scrolling is not null || DoorwayActive || Pit?.ControlsLocked == true)
            return SwordImpact.None;
        var impact = darknut.ReceiveSword(artwork.BladeAt(Position, Facing, Sword.Phase), Position,
            out var recoilTicks, out var recoilAngle);
        if (recoilTicks != 0)
        {
            _queuedClash = recoilTicks;
            _queuedClashAngle = recoilAngle;
        }
        return impact;
    }

    public void UpdateWeapon()
    {
        if (_queuedClash == 0)
            return;
        Vitality.ApplyWeaponRecoil(_queuedClashAngle, _queuedClash);
        _queuedClash = 0;
    }

    /// <summary>Resolve ordinary sword terrain rules from the currently admitted outdoor room.</summary>
    public void EnableSwordTerrain(Func<LogicalRoomGround, SwordTerrainCuts?> factory) => _terrainCuts = factory;

    /// <summary>Allow this verified native item kind to use a stationary part on dry outdoor ground.</summary>
    public void EnableGroundItemDrop(byte kind)
    {
        if (!GroundItemDrop.Supports(kind))
            throw new ArgumentOutOfRangeException(nameof(kind));
        _allowedGroundDrops |= 1 << kind;
    }

    /// <summary>Use the shared room RNG for eligible enemy and terrain drop rolls.</summary>
    public void EnableItemDropRules(ItemDropRules rules, OracleRandom random)
    {
        _rollEnemyLoot = source =>
        {
            var result = rules.RollEnemy(source.Enemy, random, IsDropEligible);
            return result is { } kind && CanShowDrop(kind, source.Position) ? kind : null;
        };

        _rollTerrainDrop = (selector, position) =>
        {
            // Basic drops are eligible; inventory- and region-specific items are not connected here.
            var result = rules.RollTerrain(selector, random, IsDropEligible);
            if (result is { } kind)
                TryAllocateGroundDrop(new(kind, position));
        };
    }



    public void EnableSword(LinkSwordArtwork artwork, int initialFacing = 2)
    {
        if ((uint)initialFacing > 3)
            throw new ArgumentOutOfRangeException(nameof(initialFacing));
        (_swordArtwork, Facing) = (artwork, initialFacing);
    }

    public void Tick(DPad buttons, ItemButtons items = ItemButtons.None, bool itemTextClosed = false)
        => TickCore(buttons, items, itemTextClosed, directSword: null);

    /// <summary>Advance a fixture that supplies the equipped weapon input directly.</summary>
    public void Tick(DPad buttons, bool swordHeld)
        => TickCore(buttons, ItemButtons.None, itemTextClosed: false, directSword: swordHeld);

    private void TickCore(DPad buttons, ItemButtons items, bool itemTextClosed, bool? directSword)
    {
        RewardCues = [];
        var requestedAngle = PoseAngle = AngleFor(buttons);
        var held = (byte)((byte)buttons | (byte)items | (directSword == true ? 1 : 0));
        var pressed = (byte)(held & ~_previousButtons);
        var newButtons = pressed != 0;
        _previousButtons = held;
        ControlsLocked = _transition is not null || DoorwayActive || EnteringSideView || LeavingSideView ||
            SideViewReward?.Text.IsOpen == true || RoomTreasure?.TextRequested == true || !InSideView && Pit?.ControlsLocked == true;
        OnStairs = false;
        var frame = _frame++;
        _tiles.TickDebris();
        var aHeld = (items & ItemButtons.A) != 0;
        var aPressed = aHeld && !_aHeld;
        _aHeld = aHeld;
        if (_sideEntry is not null)
        {
            TickSideView(buttons, (pressed & 3) != 0, (pressed & 0xf0) != 0);
            return;
        }

        // The text host reports closure after advancing the original textbox.
        if (Chest is { BlocksControl: true } activeChest)
        {
            PoseAngle = 0xff;
            activeChest.Tick();
            if (itemTextClosed)
                activeChest.CloseText();
            return;
        }

        if (RoomTreasure is { TextRequested: true } pickup)
        {
            PoseAngle = 0xff;
            if (itemTextClosed)
                pickup.CloseText();
            return;
        }

        if (_doorway is { } doorway)
        {
            var loaded = doorway.Loaded;
            Position = doorway.Tick(Position);
            PoseAngle = doorway.Loaded && doorway.BlocksControl ? (byte)0 : (byte)0xff;
            if (!loaded && doorway.Loaded)
            {
                Enter(_doorwayTarget!, ScreenEdge.Up);
                // Kind 3 position $ff initializes outside the room; the
                // original saved entered-position is the disabled sentinel.
                _enteredWarpTile = null;
                Facing = 0;
            }
            if (doorway.Loaded)
                Enemies?.Tick(frame, Position);
            if (!doorway.BlocksControl)
            {
                _doorway = null;
                _doorwayTarget = null;
                RememberFloorEntrance();
            }
            return;
        }

        if (_edgeDeparture is { } departure)
        {
            if (++_edgeDepartureTick <= VerticalWarpWalk.SourceUpdates)
            {
                Position = VerticalWarpWalk.SourcePosition(departure.Start, _edgeDepartureTick, angle: 16);
                PoseAngle = _edgeDepartureTick is > 1 and < VerticalWarpWalk.SourceUpdates ? (byte)16 : (byte)0xff;
                Facing = 2;
            }
            else
            {
                Position = departure.Landing.LandAt(Position);
                Facing = departure.Landing.Facing;
                PoseAngle = 0xff;
                Enter(departure.Destination, ScreenEdge.Down);
                _enteredWarpTile = departure.Landing.Tile;
                _edgeDeparture = null;
                RememberFloorEntrance();
            }
            return;
        }

        Vitality.BeginTick(applyQueuedDamage: !ControlsLocked);
        var swordAvailable = !ControlsLocked && Vitality.Health > 0 && (Restrictions & LinkRestrictions.Sword) == 0;
        var priorSwordPhase = Sword.Phase;
        var started = directSword is bool swordHeld
            ? Sword.Tick(swordHeld, swordAvailable && (Vitality.Knockback == 0 || Sword.Active))
            : Sword.Tick(Inventory.IsHeld(InventoryItem.Sword, items),
                swordAvailable && _swordArtwork is not null && Inventory.Level(InventoryItem.Sword) == 1, Vitality.Knockback == 0);
        if (started)
            Enemies?.OnSwordStarted();
        var mayMove = (Restrictions & LinkRestrictions.Movement) == 0;
        if (started || mayMove && directSword is null && !Sword.Active && _transition is null && Vitality.Knockback == 0)
            Facing = LinkWalkPose.FacingFromAngle(Facing, PoseAngle);
        if (_transition is { } active)
        {
            _scrollTick++;
            if (Room.Large)
            {
                var largeFrame = DungeonScroll.AtTick(active.Start, _scrollTick, active.Direction, _dungeonVramOriginY);
                LargeScrollFrame = largeFrame;
                Position = largeFrame.Position;
                if (largeFrame.IsComplete)
                {
                    _dungeonVramOriginY = largeFrame.VramOriginY;
                    FinishScroll(active, keepVramOrigin: true);
                }
            }
            else
            {
                ScrollFrame = SmallRoomScroll.AtTick(active.Start, _scrollTick, active.Direction);
                Position = ScrollFrame.Position;
                if (ScrollFrame.IsComplete)
                    FinishScroll(active);
            }
            return;
        }

        if (Pit?.ControlsLocked == true)
        {
            Position = Pit.AdvanceRecovery(Position, Vitality);
            TickFloorBlocks(Position);
            TickKeyDoors(Position, 0xff);
            if (Pit.Phase == PitPhase.Recovering)
                Facing = _floorEntranceFacing;
            return;
        }

        LinkTerrain? surface = null;
        if (Pit is { } pit)
        {
            var position = Position;
            surface = pit.SampleFloor(ref position, Room.Terrain);
            Position = position;
            OnStairs = surface == LinkTerrain.Stairs;
            AdjacentWalls = walking.ScanWalls(Position, _tiles.Collisions);
        }

        if (Vitality.Knockback != 0)
        {
            AdjacentWalls = walking.ScanWalls(Position, _tiles.Collisions);
            var recoilStart = Position;
            Position = Vitality.ApplyRoomKnockback(warps.Game, Room.Address.Index, Room.Large, Room.Outdoors,
                walking, Position, AdjacentWalls);
            if (Vitality.Knockback != 0)
                TickFloorBlocks(recoilStart);
            if (Vitality.Knockback != 0)
            {
                ControlsLocked = true;
                if (directSword is null)
                    PoseAngle = 0xff;
                TickKeyDoors(Position, 0xff);
                TickEnemies(frame, newButtons, requestedAngle);
                return;
            }
        }

        if (mayMove && directSword is not null && !Sword.Active)
            Facing = LinkWalkPose.FacingFromAngle(Facing, PoseAngle);
        if (!mayMove || directSword is null && Sword.Active && !started)
            PoseAngle = 0xff;
        if (mayMove && aPressed && !Sword.Active && Vitality.Health > 0 && Chest is { } chest &&
            chest.TryOpen(Position, (byte)Facing, walking.ScanWalls(Position, _tiles.Collisions), aPressed))
        {
            _openedChests.Add(Room.Address);
            chest.Tick(); // Native interaction initialization runs on the opening update.
            PoseAngle = 0xff;
            return;
        }
        if (mayMove && Vitality.Health > 0 && (directSword is null || !Sword.Active) && Pit?.CanSteer != false &&
            (surface is null || (PoseAngle & 0x80) == 0))
            MoveOnGround(surface, Sword.Active ? DPad.None : buttons);
        else
        {
            TickFloorBlocks(Position);
            TickKeyDoors(Position, 0xff);
        }
        if (_transition is null && !DoorwayActive)
        {
            TickEnemies(frame, newButtons, requestedAngle);
            if (Room.Outdoors && Sword.Active && Sword.Phase == SwordTerrainCuts.StrikePhase &&
                priorSwordPhase != Sword.Phase && Vitality.Knockback == 0 && Pit?.ControlsLocked != true)
                _terrainCuts?.Invoke(Room)?.TryCut(_tiles, Position, Facing,
                    _allowedGroundDrops != 0 && (warps.Game == Game.Ages || Room.Address.Group == 0) ? _rollTerrainDrop : null);
            if (RoomTreasure is { } treasure && Pit?.ControlsLocked != true && Vitality.Knockback == 0)
            {
                treasure.Tick(Position);
                if (treasure.TextRequested)
                {
                    ControlsLocked = true;
                    StoreRoomFlags(GroundTreasure.ItemObtained);
                    return;
                }
            }
            TryStartSideViewStair();
        }
    }

    private void TryStartSideViewStair()
    {
        if (Pit?.ControlsLocked == true || Vitality.Knockback != 0 || _admitSideView is not { } admission ||
            _warpSurfaces is not { } surfaces || _warpGround?.Invoke(Room) is not { } ground)
            return;
        if (_enteredSideStair is { } landed)
        {
            if (StairAperture.IsOver(Position, landed))
                return;
            _enteredSideStair = null;
        }
        var tile = (byte)RoomTerrain.TileAt(Position, yOffset: 4);
        if (!StairAperture.Accepts(Position, tile) || _rewards?.PersistentTileAt(tile, RoomFlags) is not { } metatile ||
            SideViewStairLink.Find(warps, surfaces, Room.Address, tile, metatile, ground.CollisionIndex) is not { } link ||
            admission(link.Destination) is not { SideView: true, Large: true } target)
            return;
        _sideEntry = new(Room, target, link);
        _sideDescent.Begin();
    }

    private void TickSideView(DPad buttons, bool confirm, bool directionPressed)
    {
        var entry = _sideEntry!;
        if (_sideVisit is null)
        {
            PoseAngle = 0xff;
            if (!_sideDescent.Advance())
                return;
            Room = entry.Destination;
            _sideVisit = new(walking, Room, entry.Link, _admitSideViewReward?.Invoke(Room), RoomFlags, _wallet);
            _tiles = new(Room.Collision);
            _groundDrops.Reset();
            _rewards = null;
            FloorSwitches = null;
            _floorBlocks = null;
            _floorTrigger = null;
            _hasNativeFloorTrigger = false;
            _partialEnemyCount = false;
            (Enemies, KeyDoors, EnemyGates, TriggerGates, Chest, RoomTreasure) = (null, null, null, null, null, null);
        }
        else if (_sideVisit.Tick(buttons, confirm, directionPressed, _frame) is { } landing)
        {
            _sideEntry = null;
            _sideVisit = null;
            Position = landing.Position;
            Facing = landing.Facing;
            PoseAngle = 0xff;
            AdjacentWalls = 0;
            _enteredSideStair = entry.Link.SourceTile;
            Enter(entry.Source, ScreenEdge.Down);
            RememberFloorEntrance();
            return;
        }

        if (_sideVisit.Reward is { } reward)
            StoreRoomFlags(reward.Walk.Reward.RoomFlags);
        Position = _sideVisit.Position;
        Facing = _sideVisit.Facing;
        PoseAngle = _sideVisit.Angle;
        AdjacentWalls = _sideVisit.Movement.Walls;
    }

    private void FinishScroll(Transition active, bool keepVramOrigin = false)
    {
        _transition = null;
        _enteredWarpTile = null;
        Enter(active.Destination, active.Direction, keepVramOrigin, active.Doors);
        CompletedCrossings++;
        _queuedClash = 0;
        RememberFloorEntrance();
    }

    private void RememberFloorEntrance()
    {
        _floorEntranceFacing = Facing;
        _checkpoint = Position;
        Pit?.RememberEntrance(Position);
    }

    private void Enter(LogicalRoomGround destination, ScreenEdge incoming, bool keepVramOrigin = false, DoorVisit? staged = null)
    {
        if (!keepVramOrigin)
        {
            _dungeonVramOriginY = 0;
            LargeScrollFrame = null;
        }
        Room = destination;
        _groundDrops.Reset();
        BindDoors(staged ?? PrepareDoors(destination, new RoomTileState(destination.Collision), null, Position));
        EnterFloorBlocks();
        FloorSwitches = _admitFloorSwitches?.Invoke(Room, _tiles);
        EnterRewards();
        EnterChest();
        EnterGroundTreasure();
        EnterEnemies(incoming);
    }

    private bool TryStartDoorway()
    {
        if (_warpSurfaces is not { } surfaces || _warpGround?.Invoke(Room) is not { } ground ||
            TileDoorways.Find(Room.Address, ground, _tiles, Position, surfaces, warps, ref _enteredWarpTile) is not { } plan ||
            admit(plan.Address) is not { } target)
            return false;

        _doorwayTarget = target;
        _doorway = new(plan.Placement, suppressed: false);
        _doorway.Begin();
        return true;
    }

    private bool TryStartEdgeDeparture(ScreenEdge direction)
    {
        // Only the ordinary walk-off-bottom source and instant top-down
        // respawn landing are handled here; other native edge modes defer.
        if (direction != ScreenEdge.Down || !Room.Large || _warpSurfaces is not { } surfaces ||
            warps.FindEdge(Room.Address.Group, Room.Address.Index, direction, (byte)(Position.X >> 8)) is not { Transition: 0x43 } request ||
            request.Group != 0 || warps.Resolve(request) is not { Kind: 1 } target ||
            admit(new(request.Group, target.Room)) is not { } proposed ||
            _warpGround?.Invoke(proposed) is not { } destination)
            return false;

        var x = target.Tile & 15;
        var y = target.Tile >> 4;
        if (x >= destination.Layout.Width || y >= destination.Layout.Height ||
            surfaces.ArrivalFacing(destination.CollisionIndex, destination.Layout.TileAt(x, y)) is not { } facing)
            return false;

        _edgeDeparture = new(proposed, new(target.Tile, (byte)facing), Position);
        _edgeDepartureTick = 0;
        return true;
    }

    private static bool IsDropEligible(byte kind) => kind is <= 3 or 0x0f;

    private bool TryAllocateGroundDrop(TileProducedDrop source)
        => CanShowDrop(source.Kind, source.Position) && _groundDrops.TryAllocate(source);

    private bool CanShowDrop(byte kind, WalkingPosition position)
    {
        // Hazards and unsupported item kinds are outside the stationary item-part slice.
        var cell = ((position.Y >> 8) & 0xf0) | (position.X >> 12);
        return (1 << kind & _allowedGroundDrops) != 0 &&
            (uint)cell < _tiles.Collisions.Length && _tiles.Collisions[cell] == 0 &&
            Room.Terrain.Types[cell] == 0;
    }

    private void TickEnemies(int frame, bool pressed, byte angle)
    {
        if (_floorTrigger is { AfterShutters: false } earlyTrigger)
            earlyTrigger.Tick(Enemies?.EnemyCount);
        if (EnemyGates is { } gates)
        {
            // Unknown producers still keep the native gate closed; never treat an incomplete count as cleared.
            var count = RoomEnemyCount ?? 1;
            UpdateCheckpoint(gates.Tick(Position, _checkpoint, count));
        }
        if (TriggerGates is { } triggerGates)
            UpdateCheckpoint(triggerGates.Tick(Position, _checkpoint, FloorSwitches?.ActiveTriggers ?? 0));
        if (_floorTrigger is { AfterShutters: true } lateTrigger)
            lateTrigger.Tick(Enemies?.EnemyCount);
        if (Enemies?.Darknuts.Count > 0)
            UpdateWeapon();
        var enemyLoot = warps.Game == Game.Ages || Room.Address.Group != 1 ? _rollEnemyLoot : null;
        if (_allowedGroundDrops != 0 && (Room.Outdoors || enemyLoot is not null))
        {
            if (Room.Outdoors)
                Enemies?.Tick(frame, Position, _tiles.Collisions, pressed, angle, dropAvailable: _ => true,
                    allocateDrop: TryAllocateGroundDrop);
            else
                Enemies?.Tick(frame, Position, _tiles.Collisions, pressed, angle);
            if (enemyLoot is not null && Enemies is { } activeEnemies)
            {
                // Darknut swords share the native part pool and persist through recoil.
                foreach (var darknut in activeEnemies.Darknuts)
                    if (darknut.State != 0 && !darknut.Removed)
                        _groundDrops.ReserveLinkedPart(darknut);
                foreach (var source in activeEnemies.LootSources())
                    _groundDrops.AddSmoke(source);
                foreach (var darknut in activeEnemies.Darknuts)
                    if (darknut.Removed)
                        _groundDrops.ReleaseLinkedPart(darknut);
            }
            _groundDrops.Tick(frame + 1, Position, Vitality, _wallet, enemyLoot);
        }
        else
            Enemies?.Tick(frame, Position, _tiles.Collisions, pressed, angle);
        Enemies?.RememberDefeats(_enemyMemory, Room.Address.Index);
        // Original interaction updates run after the enemies and before fresh hit events.
        if (_rewards is { } rewards)
        {
            RewardCues = rewards.Tick(RoomEnemyCount, RoomFlags, activeTriggers: FloorSwitches?.ActiveTriggers);
            StoreRoomFlags(rewards.FlagsSetThisTick);
        }
        // Interactions see the previous trigger byte; floor parts update afterward.
        FloorSwitches?.Observe(Position, grounded: Pit?.ControlsLocked != true);
        if (Enemies?.Darknuts is { Count: > 0 } darknuts)
        {
            foreach (var darknut in darknuts)
            {
                var impact = _swordArtwork is { } darknutSword ? ResolveSword(darknutSword, darknut) : SwordImpact.None;
                ApplyEnemyContact(darknut, impact);
            }
        }
        else
        {
            if (Sword.Active && _swordArtwork is { } artwork)
                Enemies?.TrySword(artwork.BladeAt(Position, Facing, Sword.Phase), Position, _enemyBody);
            Enemies?.TryContact(_enemyBody, Vitality, Position);
        }
    }

    private void UpdateCheckpoint(WalkingPosition? next)
    {
        if (next is { } checkpoint && checkpoint != _checkpoint)
        {
            _checkpoint = checkpoint;
            Pit?.RememberEntrance(checkpoint);
        }
    }

    private void StoreRoomFlags(byte flags)
    {
        if (flags != 0)
            _roomFlags[Room.Address] = (byte)(_roomFlags.GetValueOrDefault(Room.Address) | flags);
    }

    private void TickFloorBlocks(WalkingPosition before, DPad input = DPad.None, byte angle = 0xff)
    {
        if (_floorBlocks is { } blocks)
            Position = blocks.Tick(before, Position, input, angle, Facing, AdjacentWalls);
    }

    private void TickKeyDoors(WalkingPosition before, byte angle)
        => KeyDoors?.Tick(before, Position, angle, (byte)Facing, AdjacentWalls, reservedFree: _floorBlocks?.SlotFree != false);

    private void MoveOnGround(LinkTerrain? surface, DPad buttons)
    {
        var before = Position;
        var walls = AdjacentWalls;
        var move = surface is { } floor
            ? walking.MoveFromFloor(Room.Address.Index, Room.Large, Room.Outdoors, _tiles.Collisions,
                Position, PoseAngle, walls, floor, Room.Terrain, allowPits: true)
            : walking.MoveInRoom(Room.Address.Index, Room.Large, Room.Outdoors, _tiles.Collisions,
                Position, PoseAngle, out walls, Room.Terrain);
        Position = move.Position;
        AdjacentWalls = walls;
        TickFloorBlocks(before, buttons, PoseAngle);
        TickKeyDoors(before, PoseAngle);
        if (TryStartDoorway())
            return;
        if (move.Request is not { } direction || TryStartEdgeDeparture(direction))
            return;

        var target = Room.Large ? DungeonNeighbor(direction)
            : Room.Outdoors ? edges.Neighbor(Room.Address, direction, (byte)(Position.X >> 8), warps) : null;
        if (target is not { } address || admit(address) is not { } proposed || proposed.Large != Room.Large ||
            proposed.Outdoors != Room.Outdoors || proposed.Tileset != Room.Tileset || proposed.DungeonIndex != Room.DungeonIndex)
            return;

        var landing = Room.Large
            ? DungeonScroll.AtTick(Position, DungeonScroll.DurationFor(direction), direction, _dungeonVramOriginY).Position
            : SmallRoomScroll.AtTick(Position, SmallRoomScroll.DurationFor(direction), direction).Position;
        var stagedTiles = Room.Large && _doorSetup is not null ? new RoomTileState(proposed.Collision) : null;
        var stagedDoors = stagedTiles is null ? null : PrepareDoors(proposed, stagedTiles, direction, landing);
        var collision = stagedTiles is null ? proposed.Collision.Tiles : stagedTiles.Collisions;
        if (!GroundWalking.IsOrdinaryGround(landing, collision))
            return;
        var x = landing.X >> 8;
        var y = landing.Y >> 8;
        if (walking.BlocksProbe(collision[(y & 0xf0) | (x >> 4)], x, y))
            return;

        _transition = new(direction, proposed, Position, stagedDoors);
        _scrollTick = 0;
        if (Room.Large)
            LargeScrollFrame = DungeonScroll.AtTick(Position, 0, direction, _dungeonVramOriginY);
        else
            ScrollFrame = SmallRoomScroll.AtTick(Position, 0, direction);
    }

    private LayoutAddress? DungeonNeighbor(ScreenEdge direction)
    {
        if (Room.Outdoors || edges.HasSpecialHandler(Room.Address) ||
            warps.FindEdge(Room.Address.Group, Room.Address.Index, direction, (byte)(Position.X >> 8)) is not null ||
            _dungeons?.Neighbor(Room.Address, Room.DungeonIndex, direction) is not { } next ||
            edges.HasSpecialHandler(next))
            return null;
        return next;
    }
}

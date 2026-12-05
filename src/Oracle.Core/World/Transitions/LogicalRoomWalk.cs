namespace Oracle.Core;

/// <summary>The ground data needed to admit a logical room without creating a room-specific actor.</summary>
public sealed record LogicalRoomGround(LayoutAddress Address, TilesetFields Tileset, RoomCollision Collision, RoomTerrain Terrain)
{
    public bool Large => Address.Group >= 4;
    public bool Outdoors => (Tileset.Flags & 1) != 0;
    public bool SideView => (Tileset.Flags & 0x20) != 0;
    public byte DungeonIndex { get; init; } = 0xff;
}

/// <summary>Ordinary ground movement and room scrolls between admitted rooms.</summary>
public sealed partial class LogicalRoomWalk(GroundWalking walking, OverworldEdges edges, WarpCatalog warps,
    Func<LayoutAddress, LogicalRoomGround?> admit, LogicalRoomGround initial, WalkingPosition start)
{
    private sealed record Transition(ScreenEdge Direction, LogicalRoomGround Destination, WalkingPosition Start,
        DungeonDoorVisit? Doors, IReadOnlyList<NpcDialogue> IncomingNpcs, RoomEnemyActors? IncomingEnemies = null,
        RoomScrollTiming? Timing = null);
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

    private sealed record EdgeDeparture(LogicalRoomGround Destination, ScreenEdge Direction,
        WalkingPosition Start, WalkingPosition Landing, byte Facing, byte? SuppressedTile, bool WalkIn);
    private Func<LayoutAddress, IEnumerable<VerticalEdgeWarpPlacement>>? _verticalWarps;

    public void EnableVerticalWarpWalks(Func<LayoutAddress, IEnumerable<VerticalEdgeWarpPlacement>> lookup)
        => _verticalWarps = lookup;
    private EdgeDeparture? _edgeDeparture;
    private int _edgeDepartureTick;
    internal byte EdgeWarpProofPhase => _edgeDeparture is null ? (byte)0
        : _edgeDepartureTick < VerticalWarpWalk.SourceUpdates ? (byte)1 : (byte)2;
    private (LogicalRoomGround Destination, DirectRoomLanding Landing)? _tileWarp;
    private InstantWarpHandoff _tileWarpHandoff;
    private Transition? _transition;
    private RoomDoorway? _doorway;
    private LogicalRoomGround? _doorwayTarget;
    private Func<LogicalRoomGround, RoomMetatileMap?>? _warpGround;
    private WarpSurfaces? _warpSurfaces;
    private byte? _enteredWarpTile;
    private int _scrollTick;
    private RoomScrollTimings? _openingScrollTimings;
    private readonly HashSet<(LayoutAddress Source, LayoutAddress Destination, ScreenEdge Direction)> _openingScrollHistory = [];
    private int _scrollRelease;

    /// <summary>Whether the native room loader still owns input after the camera settles.</summary>
    public bool HasScrollHandoff => _scrollRelease > 0;

    /// <summary>Link's published position, which can trail simulation by one update during a scroll.</summary>
    public WalkingPosition DisplayPosition => HasPublishedScrollFrame ? ScrollFrame.DisplayPosition : Position;

    private bool HasPublishedScrollFrame => _transition?.Timing is { ActorLead: > 0 };

    /// <summary>Use captured setup and release timings until the opening story finishes.</summary>
    public void EnableOpeningScrollTimings(RoomScrollTimings timings)
    {
        _openingScrollTimings = timings;
        _openingScrollHistory.Clear();
    }
    private DungeonLayoutCatalog? _dungeons;
    private readonly Dictionary<byte, DungeonUnlocks> _doorMemory = [];
    private Func<LogicalRoomGround, DungeonDoorSetup?>? _doorSetup;
    private byte _dungeonVramOriginY;
    private int _frame;
    private Func<LogicalRoomGround, EnemyRoomArrival, byte, RoomEnemyActors>? _admitEnemies;
    private readonly RoomEnemyMemory _enemyMemory = new();
    private BodyContact _enemyBody;
    private bool _admitSideViewEnemies;
    private byte _previousButtons;
    private LinkSwordArtwork? _swordArtwork;
    private SwordSpinArtwork? _swordSpin;
    private Func<LogicalRoomGround, SwordTerrainCuts?>? _terrainCuts;
    private readonly RoomLootSession _loot = new();
    private RoomTileState _tiles = new(initial.Collision);
    private readonly CrackedFloor _crackedFloor = new();
    private Func<LogicalRoomGround, FloorBlockAdmission?>? _admitFloorBlocks;
    private FloorBlockSet? _floorBlocks;
    private FloorBlockTrigger? _floorTrigger;
    private bool _hasNativeFloorTrigger;
    private Func<LogicalRoomGround, RoomTileState, RoomRewardScripts>? _admitRewards;
    private RoomRewardScripts? _rewards;
    private Func<LogicalRoomGround, RoomTileState, RoomFloorSwitches?>? _admitFloorSwitches;
    private Func<LogicalRoomGround, RoomChestAdmission?>? _admitChest;
    private Func<LogicalRoomGround, GroundTreasurePlacement?>? _admitTreasure;
    private readonly RoomProgress _progress = new();
    private readonly RoomNpcVisit _npcVisit = new();
    private Func<LayoutAddress, bool>? _retainNpcCues;
    private Func<LogicalRoomGround, IEnumerable<NpcDialogue>>? _admitNpcs;
    private Func<byte, bool>? _npcStoryFlag;
    private readonly RoomTileSequenceVisit _tileSequenceVisit = new();
    private Func<LayoutAddress, TimedTileRecipe?>? _tileSequences;
    private OracleRandom? _tileSequenceRandom;
    private bool _aHeld;
    private int _floorEntranceFacing;
    private readonly RoomWeaponContact _weaponContact = new();

    public LogicalRoomGround Room { get; private set; } = initial;
    public WalkingPosition Position { get; private set; } = start;
    public byte PoseAngle { get; private set; } = 0xff;
    public byte AdjacentWalls { get; private set; }
    public ScreenEdge? Scrolling => _transition?.Direction;
    public LayoutAddress? Destination => _mountedWarp?.Target.Address ?? _depthWarp?.Room.Address ?? _transition?.Destination.Address ?? _doorwayTarget?.Address ?? _tileWarp?.Destination.Address ?? _edgeDeparture?.Destination.Address;
    internal byte? EnteredWarpTile => _enteredWarpTile;
    public bool DoorwayActive => DepthTransition || _doorway is not null || _tileWarp is not null || _edgeDeparture is not null;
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
    public DungeonKeyDoors? KeyDoors { get; private set; }
    public EnemyGateShutters? EnemyGates { get; private set; }
    public TriggerShutters? TriggerGates { get; private set; }
    public RoomFloorSwitches? FloorSwitches { get; private set; }
    public byte CollectedRoomFlags => _progress.ChestFlags(Room.Address);
    public byte RoomFlags => RoomFlagsAt(Room.Address);
    public IReadOnlyList<NpcDialogue> Npcs => _npcVisit.Npcs;
    /// <summary>Destination actors are visible while scrolling, but cannot yet talk or collide.</summary>
    public IReadOnlyList<NpcDialogue> IncomingNpcs => _transition?.IncomingNpcs ?? [];
    /// <summary>The initialized enemy cast on the arriving side, before combat is enabled there.</summary>
    public RoomEnemyActors? IncomingEnemies => _transition?.IncomingEnemies;
    public NativeTextbox? NpcText => _npcVisit.Text;
    public ushort? NpcTextId => _npcVisit.TextId;
    public byte NpcCues => _npcVisit.Cues;
    public int NpcAge => _npcVisit.Age;
    public byte RoomFlagsAt(LayoutAddress address) => _progress.FlagsAt(address);

    public void SeedRoomFlags(byte flags) => SeedRoomFlags(Room.Address, flags);

    public void SeedRoomFlags(LayoutAddress room, byte flags)
    {
        if (_frame != 0)
            throw new InvalidOperationException("Set fixture room flags before ticking the room.");
        _progress.Merge(room, flags);
    }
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
    public LinkRestrictions Restrictions => (Enemies?.Restrictions ?? LinkRestrictions.None) | EncounterRestrictions;
    public byte ConveyorSurface { get; private set; }
    public bool ConveyorMoved { get; private set; }
    public MovingFloorBlock? MovingBlock => _floorBlocks?.Moving;
    public bool HasFloorTrigger => _floorTrigger is not null;
    public FloorBlockTriggerTarget? FloorTriggerTarget => _floorTrigger?.Target;
    public int? RoomEnemyCount => (_partialEnemyCount || _hasNativeFloorTrigger) && _floorTrigger is null ? null
        : Enemies?.EnemyCount + (_floorTrigger?.EnemyCount ?? 0);
    public ReadOnlySpan<byte> Collisions => _tiles.Collisions;
    public int TileRevision => _tiles.Revision;
    public IReadOnlyList<GrassDebris> TileDebris => _tiles.CutGrass;
    /// <summary>The supported native item parts still active in the room.</summary>
    public IEnumerable<GroundItemDrop> GroundDrops => _loot.Active;
    public TimedTileSequence? TileSequence => _tileSequenceVisit.Sequence;
    public (int X, int Y) ScreenShakeOffset => _switchShake.Offset != default ? _switchShake.Offset : _tileSequenceVisit.ShakeOffset;
    public IReadOnlyDictionary<int, byte> ChangedTiles => _tiles.ChangedTiles;
    public byte MetatileAt(int tile, byte original) => _tiles.MetatileOr(tile, original);
    public byte MetatileAt(LayoutAddress address, int tile, byte original) =>
        address == Room.Address ? MetatileAt(tile, original)
        : _transition is { } crossing && crossing.Destination.Address == address && crossing.Doors is { } incoming
            ? incoming.Tiles.MetatileOr(tile, original) : original;
    public IReadOnlyDictionary<int, byte>? DestinationTileChanges => _transition?.Doors?.Tiles.ChangedTiles;
    public IReadOnlyList<RoomRewardCue> RewardCues { get; private set; } = [];
    public IEnumerable<RoomPuff> RewardPuffs => _rewards?.Puffs ?? [];
    public bool RoomScriptChestVisible => _rewards?.HasRevealedChest == true;
    public bool PersistentRevealVisible => _rewards?.PersistentTileVisible(RoomFlags) == true;

    /// <summary>Admit ordinary NPCs by logical address and their imported story requirements.</summary>
    public void EnableNpcs(Func<LogicalRoomGround, IEnumerable<NpcDialogue>> factory, Func<byte, bool>? hasStoryFlag = null, Func<LayoutAddress, bool>? retainCues = null)
    {
        _retainNpcCues = retainCues;
        (_admitNpcs, _npcStoryFlag) = (factory, hasStoryFlag);
        EnterNpcs();
    }

    private bool NpcStoryFlag(byte flag) => HasStoryFlag(flag) || _npcStoryFlag?.Invoke(flag) == true;

    private IReadOnlyList<NpcDialogue> PrepareNpcs(LogicalRoomGround room) =>
        _admitNpcs?.Invoke(room).Where(npc => npc.Placement.IsPresent(room.Address, NpcStoryFlag)).ToArray() ?? [];

    private void EnterNpcs(IReadOnlyList<NpcDialogue>? staged = null) =>
        _npcVisit.Enter(Room.Address, staged ?? PrepareNpcs(Room), NpcStoryFlag, _retainNpcCues?.Invoke(Room.Address) == true);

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

    private void BindDoors(DungeonDoorVisit visit)
        => (_tiles, KeyDoors, EnemyGates, TriggerGates, _partialEnemyCount) =
            (visit.Tiles, visit.Keys, visit.Gates, visit.TriggerGates, visit.PartialCount);

    private DungeonDoorVisit PrepareDoors(LogicalRoomGround room, RoomTileState tiles, ScreenEdge? travel, WalkingPosition landing)
    {
        RestoreCrackedPassages(room, tiles);
        if (room.Outdoors || !room.Large || room.DungeonIndex == 0xff || _doorSetup?.Invoke(room) is not { } setup)
            return new(tiles);

        var memory = setup.KeyDoors.Count == 0 ? null : DoorMemoryFor(room);
        return DungeonDoorVisit.Prepare(tiles, room.Address.Index, room.DungeonIndex, setup, memory,
            DungeonItems.Keys, travel, landing, DungeonItems.HasBossKey);
    }

    private DungeonUnlocks DoorMemoryFor(LogicalRoomGround room)
    {
        if (_doorMemory.TryGetValue(room.DungeonIndex, out var memory))
            return memory;
        var group = room.Address.Group;
        memory = new((index, direction) => _dungeons?.Neighbor(new(group, index), room.DungeonIndex, direction)?.Index,
            index => _progress.FlagsAt(new(group, index)), (index, flags) => _progress.Merge(new(group, index), flags));
        _doorMemory.Add(room.DungeonIndex, memory);
        return memory;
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
        _floorBlocks = new(_tiles, Room.Terrain, setup.Rules, held, setup.OriginalFloor, setup.IsWater, SpawnWaterSplash);
        if (trigger is { } bound)
            _floorTrigger = new(bound, _floorBlocks, _tiles);
    }

    /// <summary>Use imported room sequences and the same random stream as room objects.</summary>
    public void EnableTileSequences(Func<LayoutAddress, TimedTileRecipe?> lookup, OracleRandom random)
    {
        (_tileSequences, _tileSequenceRandom) = (lookup, random);
        RestoreTileSequence();
    }

    /// <summary>Start the imported sequence when a story or room script requests it.</summary>
    public bool TryStartTileSequence()
        => !Room.SideView && _transition is null && !DoorwayActive && !EnteringSideView &&
            CurrentTileRecipe() is { } recipe && _tileSequenceVisit.TryStart(recipe, _tiles);

    private TimedTileRecipe? CurrentTileRecipe()
        => _tileSequences?.Invoke(Room.Address) is { } recipe &&
            recipe.Group == Room.Address.Group && recipe.Room == Room.Address.Index ? recipe : null;

    private void RestoreTileSequence()
        => _tileSequenceVisit.Enter(CurrentTileRecipe(), _progress, () => _tiles);

    /// <summary>Enable supported native tile warps wherever the room catalogs can admit their destination.</summary>
    public void EnableTileDoorways(WarpSurfaces surfaces, Func<LogicalRoomGround, RoomMetatileMap?> lookup)
    {
        if (surfaces.Game != warps.Game)
            throw new ArgumentException("The tile warp data belongs to a different game.", nameof(surfaces));
        (_warpSurfaces, _warpGround) = (surfaces, lookup);
        var tile = (byte)RoomTerrain.TileAt(Position, yOffset: 4);
        _enteredWarpTile = lookup(Room) is { } ground && TileDoorways.SurfaceAt(ground, _tiles, surfaces, tile) != WarpSurface.None
            ? tile : null;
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
        _rewards?.Restore(RoomFlags, Room.Terrain);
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
        if (_admitChest?.Invoke(Room) is not { } entry)
            return;

        if (entry.Placement.GashaSeedCount != 0)
            Chest = _progress.AdmitChest(Room.Address, _tiles, entry.Placement,
                placement => Inventory.AddGashaSeeds(placement.GashaSeedCount), entry.BaseMetatile);
        else if (entry.Placement.MovementUpgrade is { } upgrade && warps.Game == Game.Ages)
            Chest = _progress.AdmitChest(Room.Address, _tiles, entry.Placement,
                _ => GrantMovementTreasure(upgrade), entry.BaseMetatile);
        else if (entry.Placement.QuestReward is { } quest && warps.Game == Game.Seasons)
            Chest = _progress.AdmitChest(Room.Address, _tiles, entry.Placement,
                _ => _quest = _quest.Grant(quest), entry.BaseMetatile);
        else if (entry.Placement.Reward is not null && entry.Dungeon < 16)
            Chest = _progress.AdmitChest(Room.Address, _tiles, entry.Placement,
                placement => DungeonItems.TryGrant(entry.Dungeon, placement), entry.BaseMetatile);
    }

    /// <summary>Admit supported fixed-position ground treasures from the room's object stream.</summary>
    public void EnableGroundTreasures(Func<LogicalRoomGround, GroundTreasurePlacement?> factory)
    {
        _admitTreasure = factory;
        EnterGroundTreasure();
    }

    private void EnterGroundTreasure() => RoomTreasure = _admitTreasure?.Invoke(Room) is { Kind: 0x2b, Subtype: 0 } pickup
        ? new(pickup.Position, RoomFlags, () =>
        {
            _heartPieces.Collect();
            _gashaGrowth.Mature(warps.Game == Game.Ages ? 36 : 100);
        })
        : null;

    /// <summary>Attach the room's supported enemies and the native body-contact profile.</summary>
    public void EnableEnemies(Func<LogicalRoomGround, ScreenEdge?, byte, RoomEnemyActors> factory, BodyContact body,
        ScreenEdge? incoming = null)
        => EnableEnemiesWithArrival((room, arrival, defeated) => factory(room, arrival.Edge, defeated), body,
            incoming is { } direction ? EnemyRoomArrival.FromScroll(direction) : default);

    /// <summary>Bind actors to the native room entrance context, including explicit tile landings.</summary>
    public void EnableEnemiesWithArrival(Func<LogicalRoomGround, EnemyRoomArrival, byte, RoomEnemyActors> factory,
        BodyContact body, EnemyRoomArrival arrival = default, bool admitSideView = false)
    {
        (_admitEnemies, _enemyBody, _admitSideViewEnemies) = (factory, body, admitSideView);
        EnterEnemies(arrival);
    }

    private void EnterEnemies(EnemyRoomArrival arrival, RoomEnemyActors? staged = null)
    {
        if (_admitEnemies is { } factory)
        {
            var defeated = _enemyMemory.Enter(Room.Address.Index);
            Enemies = staged ?? factory(Room, arrival, defeated);
            _loot.BindParts(Enemies);
        }
    }

    /// <summary>Enable native ground pits, recoil recovery and stairs for an admitted room.</summary>
    public void EnableGroundEffects(int initialFacing = 2)
    {
        if ((uint)initialFacing > 3)
            throw new ArgumentOutOfRangeException(nameof(initialFacing));
        Pit = new OrdinaryPit(Position);
        _floorEntranceFacing = Facing = initialFacing;
    }

    private bool DarknutContactAllowed => Scrolling is null && !DoorwayActive && Pit?.ControlsLocked != true;

    public EnemyContact? ApplyEnemyContact(DarknutPatrol darknut, SwordImpact outgoing = SwordImpact.None)
        => DarknutContactAllowed ? RoomWeaponContact.Touch(darknut, Position, Vitality, outgoing) : null;

    public SwordImpact ResolveSword(LinkSwordArtwork artwork, DarknutPatrol darknut)
        => Sword.LocksMovement && DarknutContactAllowed
            ? _weaponContact.Strike(darknut, CurrentSwordBlade(artwork), Position) : SwordImpact.None;

    public void UpdateWeapon() => _weaponContact.Update(Vitality);

    /// <summary>Resolve ordinary sword terrain rules from the currently admitted outdoor room.</summary>
    public void EnableSwordTerrain(Func<LogicalRoomGround, SwordTerrainCuts?> factory) => _terrainCuts = factory;

    /// <summary>Allow this verified native item kind to use a stationary part on dry outdoor ground.</summary>
    public void EnableGroundItemDrop(byte kind) => _loot.Enable(kind);

    /// <summary>Use the shared room RNG for eligible enemy and terrain drop rolls.</summary>
    public void EnableItemDropRules(ItemDropRules rules, OracleRandom random) => _loot.Configure(rules, random);

    public void EnableSword(LinkSwordArtwork artwork, int initialFacing = 2)
    {
        if ((uint)initialFacing > 3)
            throw new ArgumentOutOfRangeException(nameof(initialFacing));
        (_swordArtwork, Facing) = (artwork, initialFacing);
    }

    /// <summary>Install the native ground-only charged sword tables.</summary>
    public void EnableSwordSpin(SwordSpinArtwork spin) => _swordSpin = spin;

    private SwordBlade CurrentSwordBlade(LinkSwordArtwork? tap = null)
        => Sword.SpinningTick >= 0 && _swordSpin is { } spin ? spin.BladeAt(Position, Facing, Sword.SpinningTick).Blade
        : Sword.Active && (tap ?? _swordArtwork) is { } artwork ? artwork.BladeAt(Position, Facing, Sword.Phase) : default;

    public RoomAudio Audio { get; private set; } = new();

    public void EnableAudio(RoomMusicCatalog music, RoomObjectCatalog? freshOpening = null, byte mode = 0)
        => Audio.Enable(music, Room.Address, freshOpening is null ? null : new(freshOpening, mode, RoomFlagsAt));

    public void Tick(DPad buttons, ItemButtons items = ItemButtons.None, bool itemTextClosed = false)
        => TickCore(buttons, items, itemTextClosed, directSword: null);

    /// <summary>Advance a fixture that supplies the equipped weapon input directly.</summary>
    public void Tick(DPad buttons, bool swordHeld)
        => TickCore(buttons, ItemButtons.None, itemTextClosed: false, directSword: swordHeld);

    private void TickCore(DPad buttons, ItemButtons items, bool itemTextClosed, bool? directSword)
    {
        SwordTerrainContact = null;
        Audio.BeginUpdate();
        var crossings = CompletedCrossings;
        var blockWasMoving = MovingBlock is not null;
        TickRoom(buttons, items, itemTextClosed, directSword);
        Audio.EnterRoom(Room.Address);
        if (_transition?.Timing?.MusicCue is { } scrollMusic && scrollMusic.Update == _scrollTick)
            Audio.ApplyOpeningScrollMusic(scrollMusic);
        Audio.AdvanceOpening(Position.X >> 8, HasStoryFlag(GameplayProgress.OpeningStoryComplete));
        if (!blockWasMoving && MovingBlock is not null)
            Audio.Sound(GameplaySound.MoveBlock);
        foreach (var cue in RewardCues)
            if (cue.Effect == RoomSceneEffect.PlaySound)
                Audio.Submit((byte)cue.Value);
        if (CompletedCrossings == crossings)
            TickFollower();
    }

    private void TickRoom(DPad buttons, ItemButtons items, bool itemTextClosed, bool? directSword)
    {
        RewardCues = [];
        RaisedShield = null;
        var swimPressed = items & ~_swimItemsWasHeld;
        _swimItemsWasHeld = items;
        AdvanceSwimSplashes();
        if (HasFlippers && !InSideView && IsSurfaceSwimWater(Position))
            items = ItemButtons.None;
        var previousAngle = PoseAngle;
        var requestedAngle = PoseAngle = AngleFor(buttons);
        var held = (byte)((byte)buttons | (byte)items | (directSword == true ? 1 : 0));
        var pressed = (byte)(held & ~_previousButtons);
        var newButtons = pressed != 0;
        _previousButtons = held;
        if (_scrollRelease > 0)
        {
            _scrollRelease--;
            _frame++;
            ControlsLocked = true;
            PoseAngle = 0xff;
            return;
        }
        ControlsLocked = _transition is not null || DoorwayActive || EnteringSideView || LeavingSideView ||
            SideViewReward?.Text.IsOpen == true || RoomTreasure?.TextRequested == true || ShopBlocksControl || RingCounter?.Active == true || TreasureSource?.Active == true || ActiveMinecart is not null || LavaPhase != LavaFallPhase.None ||
            _npcVisit.HoldsControl || _rewards?.ControlsLocked == true || _gashaPlanting?.HoldsControl == true || GashaHarvestLocks || SignText is not null || OwlText is not null || DungeonTitleBox is not null || KeyDoorHint is not null || !InSideView && Pit?.ControlsLocked == true;
        OnStairs = false;
        ConveyorSurface = 0;
        ConveyorMoved = false;
        var frame = _frame++;
        _tiles.TickDebris();
        var aHeld = (items & ItemButtons.A) != 0;
        var aPressed = aHeld && !_aHeld;
        _aHeld = aHeld;
        if (TickMountedWarp() || TickDepthWarp() || TickGaleTransition())
            return;
        if (GaleSeed?.CarriesLink == true)
        {
            TickGaleSeed(ItemButtons.None);
            return;
        }
        if (_sideEntry is not null || _sideVisit is not null)
        {
            var sideSwordHeld = directSword ?? Inventory.IsHeld(InventoryItem.Sword, items);
            var sideSwordAvailable = directSword is not null || _swordArtwork is not null && Inventory.Level(InventoryItem.Sword) == 1;
            TickSideView(buttons, (pressed & 3) != 0, (pressed & 0xf0) != 0, sideSwordHeld, sideSwordAvailable);
            return;
        }

        var npcFlags = _transition is null ? _npcVisit.Tick(Position, Audio) : (byte)0;
        if (npcFlags != 0)
            _progress.Merge(Room.Address, npcFlags);
        if (TickRoomPresentation(aPressed, pressed, frame) || TickPushEpisode(pressed, frame))
            return;
        if (EncounterText is not null)
        {
            ControlsLocked = true;
            PoseAngle = 0xff;
            if (itemTextClosed)
                CloseEncounterText();
            return;
        }
        var resumesFromEncounter = _encounterOpening.ConsumeHandoff();
        if (resumesFromEncounter)
        {
            buttons = DPad.None;
            items = ItemButtons.None;
            requestedAngle = PoseAngle = 0xff;
            if (directSword is not null)
                directSword = false;
        }
        if (OpeningEncounter is { LocksMovement: true } intro)
        {
            ControlsLocked = true;
            TickEncounterCombat();
            TickEncounterOpening(intro);
            PoseAngle = 0xff;
            return;
        }
        if (TickSignText(pressed, frame) || TickOwlText(pressed, frame) || TickGashaText(pressed, frame) || TickGashaHarvest(pressed, frame))
            return;
        if (NpcText is { } dialogue)
        {
            PoseAngle = 0xff;
            dialogue.Tick((pressed & 3) != 0, (pressed & 0xf0) != 0, frame);
            return;
        }

        if (_npcVisit.HoldsControl)
        {
            PoseAngle = 0xff;
            return;
        }

        // The text host reports closure after advancing the original textbox.
        if (Chest is { BlocksControl: true } activeChest)
        {
            PoseAngle = 0xff;
            var requested = activeChest.TextRequested;
            activeChest.Tick();
            if (!requested && activeChest.TextRequested)
                Audio.Sound(GameplaySound.GetTreasure);
            if (itemTextClosed)
                activeChest.CloseText();
            return;
        }

        if (RoomTreasure is { TextRequested: true } pickup)
        {
            PoseAngle = 0xff;
            if (itemTextClosed)
            {
                _heartPieces.Complete(Vitality);
                pickup.CloseText();
            }
            return;
        }

        if (TickTreasureSource(aPressed, itemTextClosed) || TickRingCounter(aPressed, itemTextClosed))
            return;
        if (TryShopInput((ItemButtons)(pressed & 3), itemTextClosed))
            return;
        if (Shop is not null)
        {
            items = ItemButtons.None;
            pressed = (byte)(pressed & 0xf0);
        }

        if (TickKeyDoorHint(pressed, frame) || TickDungeonTitle(pressed, frame) || TickDungeonSpinner())
            return;
        if (_transition is null && !DoorwayActive && TickBreakableSwitch(pressed, frame))
        {
            ControlsLocked = _breakableSwitch?.Locked == true || SwitchText is not null;
            PoseAngle = 0xff;
            if (ControlsLocked)
                Sword.Tick(false, available: false);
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
                AdmitDungeonTitle();
            }
            if (doorway.Loaded)
            {
                Enemies?.Tick(frame, Position);
                ObserveDungeonTitle();
            }
            if (!doorway.BlocksControl)
            {
                _doorway = null;
                _doorwayTarget = null;
                _pendingDungeonTitle = null;
                RememberFloorEntrance();
            }
            return;
        }

        if (_tileWarp is { } tileWarp)
        {
            PoseAngle = 0xff;
            // The first update hands off the source state; the next loads
            // the room and returns control without a walk-in animation.
            if (_tileWarpHandoff.Advance())
            {
                Position = tileWarp.Landing.LandAt(Position);
                Facing = tileWarp.Landing.Facing;
                AdjacentWalls = 0;
                Enter(tileWarp.Destination, null, warpArrivalTile: tileWarp.Landing.Tile);
                _enteredWarpTile = tileWarp.Landing.Tile;
                _tileWarp = null;
                _weaponContact.Clear();
                RememberFloorEntrance();
            }
            return;
        }

        if (_edgeDeparture is { } departure)
        {
            var angle = (byte)((byte)departure.Direction << 3);
            var entryUpdate = ++_edgeDepartureTick - VerticalWarpWalk.SourceUpdates - 1;
            if (entryUpdate < 0)
            {
                Position = VerticalWarpWalk.SourcePosition(departure.Start, _edgeDepartureTick, angle);
                PoseAngle = _edgeDepartureTick is > 1 and < VerticalWarpWalk.SourceUpdates ? angle : (byte)0xff;
                Facing = angle >> 3;
            }
            else if (entryUpdate == 0)
            {
                Position = departure.Landing;
                Facing = departure.Facing;
                PoseAngle = 0xff;
                AdjacentWalls = 0;
                Enter(departure.Destination, departure.Direction);
                _enteredWarpTile = departure.SuppressedTile;
                if (!departure.WalkIn)
                    CompleteEdgeDeparture();
            }
            else if (entryUpdate < VerticalWarpWalk.DestinationUpdates)
            {
                Position = VerticalWarpWalk.Step(Position, angle);
                PoseAngle = angle;
            }
            else
                CompleteEdgeDeparture();
            return;
        }

        if (TickArrivalCue(pressed, frame) || TickApproachCue(ref buttons, pressed, frame))
            return;

        var protectedAtStart = Vitality.Invulnerability != 0;
        Vitality.BeginTick(applyQueuedDamage: !ControlsLocked);
        if (resumesFromEncounter)
            Vitality.ProtectAfterCutscene();
        if (TickCompanion(requestedAngle, (ItemButtons)(pressed & 3)))
            return;
        if (!ControlsLocked)
            OfferMountedWarp(); // Unmounted contacts still arm a gate after Link moves away.
        if (!ControlsLocked && Vitality.Health > 0 && Vitality.Knockback == 0 && !Sword.LocksMovement && !Sword.HoldingSword &&
            (Restrictions & LinkRestrictions.Movement) == 0 && _npcVisit.TryTalk(Room.Address, Position, (byte)Facing, aPressed))
        {
            PoseAngle = 0xff;
            ControlsLocked = true;
            return;
        }
        if (aPressed && Vitality.Health > 0 && Vitality.Knockback == 0 && _featherJump is null &&
            Sword.SpinningTick < 0 && (Restrictions & LinkRestrictions.Movement) == 0 && (TryStartGashaPlanting() || TryReadSign()))
            return;
        // A contextual chest interaction owns the update before equipped items do.
        if (aPressed && !ControlsLocked && Vitality.Health > 0 && Vitality.Knockback == 0 &&
            _featherJump is null && Swimming == FlipperStage.Dry && !Underwater &&
            !Sword.LocksMovement && !Sword.HoldingSword && !BombOwnsMovement && ShovelFrame is null &&
            !_rangedStance.OwnsMovement && _bracelet?.OwnsAction != true &&
            (Restrictions & LinkRestrictions.Movement) == 0 && Chest is { } chest &&
            chest.TryOpen(Position, (byte)Facing, walking.ScanWalls(Position, _tiles.Collisions), aPressed))
        {
            _progress.OpenedChest(Room.Address);
            Audio.Sound(GameplaySound.OpenChest);
            chest.TickOpeningUpdate();
            PoseAngle = 0xff;
            return;
        }
        var braceletBlocksWalk = _transition is null && Pit?.ControlsLocked != true && !BeginBraceletAction(buttons, items);
        var swordAvailable = ShovelFrame is null && !BombOwnsAction && !ControlsLocked && Vitality.Health > 0 && _bracelet?.OwnsAction != true &&
            (Restrictions & LinkRestrictions.Sword) == 0;
        var priorSwordPhase = Sword.Phase;
        var priorSpinTick = Sword.SpinningTick;
        var wasCharged = Sword.ChargedTick >= 0;
        var spin = !Room.SideView && !Underwater && Swimming == FlipperStage.Dry && _featherJump is null ? _swordSpin : null;
        var started = directSword is bool swordHeld
            ? Sword.Tick(swordHeld, swordAvailable && (Vitality.Knockback == 0 || Sword.Active))
            : Sword.Tick(Inventory.IsHeld(InventoryItem.Sword, items),
                swordAvailable && _swordArtwork is not null && Inventory.Level(InventoryItem.Sword) == 1, Vitality.Knockback == 0, spin);
        if (Sword.ChargedTick >= 0 && !wasCharged)
            Audio.Sound(GameplaySound.SwordCharged);
        if (Sword.SpinningTick == 0 && priorSpinTick < 0)
            Audio.Sound(GameplaySound.SwordSpin);
        if (started)
        {
            Audio.Sound(GameplaySound.SwordSlash);
            Enemies?.OnSwordStarted();
            if (EncounterArchers.Count != 0)
                _encounterRandom!.Next();
        }
        TickPegasus((ItemButtons)(pressed & 3));
        var ridingBeforeMovement = CanFireFromMinecart;
        if (ridingBeforeMovement)
            _riderAimFacing = LinkWalkPose.FacingFromAngle(_riderAimFacing, requestedAngle);
        var rangedLaunch = PrepareRangedSeed(items, pressed, requestedAngle);
        TickShovel((ItemButtons)(pressed & 3), requestedAngle);
        var bombStarted = PrepareBomb((ItemButtons)(pressed & 3), requestedAngle);
        var mayMove = (Restrictions & LinkRestrictions.Movement) == 0 && !braceletBlocksWalk &&
            !_rangedStance.OwnsMovement && ShovelFrame is null && !BombOwnsMovement;
        if (started || mayMove && directSword is null && !Sword.LocksMovement && !Sword.HoldingSword && _transition is null && Vitality.Knockback == 0)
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
                ScrollFrame = SmallRoomScroll.AtTick(active.Start, _scrollTick, active.Direction, active.Timing);
                Position = ScrollFrame.Position;
                if (ScrollFrame.IsComplete)
                    FinishScroll(active);
            }
            return;
        }

        var riderOrigin = ridingBeforeMovement ? ActiveMinecart?.RiderProjectileOrigin : null;
        if (TickMinecartMotion())
        {
            if (ridingBeforeMovement && _transition is null)
            {
                // The rider aims independently of the cart; the projectile uses the rider's
                // position from the previous update, before the cart advances.
                TickRangedSeed(rangedLaunch, riderOrigin);
                TickRoomRewardScripts();
            }
            return;
        }

        var featherAirborne = TickFeather((ItemButtons)(pressed & 3), requestedAngle);
        if (TickLavaFall(featherAirborne))
            return;
        if (Pit?.ControlsLocked == true)
        {
            var facing = Facing;
            Position = RoomGroundMotion.Recover(Pit, Vitality, _floorBlocks, Position, _floorEntranceFacing, ref facing);
            Facing = facing;
            TickKeyDoors(Position, 0xff);
            return;
        }

        if (!featherAirborne && !Room.SideView && !ControlsLocked)
            GroundMotion.ApplySpikes(Position, previousAngle, protectedAtStart || Vitality.Invulnerability > 0, Vitality);

        RoomGroundMotion.Sample? surface = null;
        if (featherAirborne)
            _crackedFloor.Reset();
        if (!featherAirborne && !Room.SideView && Swimming == FlipperStage.Dry)
        {
            // the ROM applies the belt before refreshing wall probes for ordinary input
            var belt = GroundMotion.ApplyConveyor(Position, AdjacentWalls);
            ConveyorSurface = (byte)belt.Surface;
            ConveyorMoved = Position != belt.Position;
            Position = belt.Position;
        }
        if (!featherAirborne && Pit is { } pit)
        {
            var position = Position;
            var motion = GroundMotion;
            var floor = !ControlsLocked && Vitality.Health > 0
                ? motion.SampleFloor(ref position, pit, _crackedFloor)
                : motion.SampleFloor(ref position, pit);
            surface = floor;
            Position = position;
            OnStairs = floor.Surface == LinkTerrain.Stairs;
            AdjacentWalls = floor.Walls;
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
                TickBomb(bombStarted);
                TickEnemies(frame, newButtons, requestedAngle);
                TickEncounterActors();
                return;
            }
        }

        if (mayMove && directSword is not null && !Sword.Active)
            Facing = LinkWalkPose.FacingFromAngle(Facing, PoseAngle);
        if (!mayMove || directSword is null && Sword.LocksMovement && !started)
            PoseAngle = 0xff;
        var currentGround = surface?.Surface ?? Room.Terrain.At(RoomTerrain.TileUnder(Position));
        OnIce = currentGround == LinkTerrain.Ice && _iceMomentum is not null && !featherAirborne &&
            !braceletBlocksWalk && Swimming == FlipperStage.Dry;
        if (!featherAirborne && mayMove && Vitality.Health > 0 && (directSword is null || !Sword.Active) && Pit?.CanSteer != false &&
            (surface is null || OnIce || Underwater || Swimming != FlipperStage.Dry ||
                HasMermaidSuit && IsSurfaceSwimWater(Position) || (PoseAngle & 0x80) == 0))
            MoveOnGround(surface, Sword.LocksMovement ? DPad.None : buttons, currentGround, items, swimPressed, (pressed & 0xf0) != 0);
        else
        {
            if (!OnIce)
                _iceMomentum?.ObserveDry(0xff, currentGround, moved: false, boosted: false);
            TickFloorBlocks(Position);
            TickKeyDoors(Position, 0xff);
        }
        if (!featherAirborne && !DoorwayActive && _transition is null)
            PushMinecarts(requestedAngle, items);
        _bracelet?.Finish(_tiles, Position, Facing, buttons);
        if (_transition is null && !DoorwayActive)
        {
            TickBomb(bombStarted);
            TickRangedSeed(rangedLaunch);
            PrepareCrystalSwitches();
            TickBoomerang((ItemButtons)(pressed & 3), requestedAngle);
            TickCrystalSwitches();
            TickEmber((ItemButtons)(pressed & 3));
            TickMysterySeed((ItemButtons)(pressed & 3));
            TickGaleSeed((ItemButtons)(pressed & 3));
            if (GaleSeed?.CarriesLink == true)
                return;
            ObserveDungeonSpinners();
            UpdateShield(items);
            TickEnemies(frame, newButtons, requestedAngle);
            TickEncounterActors();
            TickSwordTerrain(priorSwordPhase, priorSpinTick, Position);
            if (Pit?.ControlsLocked != true && TickTreasureSource(false, false, pickupOnly: true))
                return;
            if (RoomTreasure is { } treasure && Pit?.ControlsLocked != true && Vitality.Knockback == 0)
            {
                treasure.Tick(Position);
                if (treasure.TextRequested)
                {
                    ControlsLocked = true;
                    _progress.Merge(Room.Address, GroundTreasure.ItemObtained);
                    return;
                }
            }
            if (_tileSequenceRandom is { } random)
                _tileSequenceVisit.Tick(random, _progress);
            _encounterScene.TickAftermath(Position, RoomFlags);
            _encounterScene.TickDeparture(Position);
            if (!EncounterTransitionsLocked)
                TryStartSideViewStair();
        }
    }

    /// <summary>Start directly in a side-view room without fabricating a top-down stair transition.</summary>
    public void StartSideViewRoom()
    {
        if (_frame != 0 || !Room.SideView || _sideEntry is not null || _sideVisit is not null)
            throw new InvalidOperationException("The selected starting room cannot host a direct side-view visit.");
        _sideVisit = new(walking, Room, Position, Facing, _admitSideViewReward?.Invoke(Room), RoomFlags, _wallet);
    }

    public bool ReloadDirectSideViewReward()
    {
        if (_sideEntry is not null || _sideVisit?.Reward is not { Text.IsOpen: false } reward)
            return false;
        reward.Walk.Reload();
        Position = _sideVisit.Position;
        Facing = _sideVisit.Facing;
        PoseAngle = _sideVisit.Angle;
        RememberFloorEntrance();
        return true;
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
        if (_enteredWarpTile == tile || !StairAperture.Accepts(Position, tile))
            return;

        var metatile = _rewards?.PersistentTileAt(tile, RoomFlags);
        if (metatile is null && TileDoorways.SurfaceAt(ground, _tiles, surfaces, tile) == WarpSurface.Ordinary)
            metatile = _tiles.MetatileOr(tile, ground.Layout.TileAt(tile & 15, tile >> 4));
        if (metatile is not { } stairs ||
            SideViewStairLink.Find(warps, surfaces, Room.Address, tile, stairs, ground.CollisionIndex) is not { } link ||
            admission(link.Destination) is not { SideView: true, Large: true } target)
            return;
        _sideEntry = new(Room, target, link);
        _sideDescent.Begin();
    }

    private void TickSideView(DPad buttons, bool confirm, bool directionPressed, bool swordHeld, bool swordAvailable)
    {
        if (_sideVisit is null)
        {
            var entry = _sideEntry ?? throw new InvalidOperationException("No side-view entrance is active.");
            Sword.Tick(swordHeld, available: false);
            PoseAngle = 0xff;
            if (!_sideDescent.Advance())
                return;
            ReleaseFollower();
            Room = entry.Destination;
            _npcVisit.Enter(Room.Address, null, null);
            _sideVisit = new(walking, Room, entry.Link, _admitSideViewReward?.Invoke(Room), RoomFlags, _wallet, Position);
            _tiles = new(Room.Collision);
            EnterOwls();
            _tileSequenceVisit.Enter(null, _progress, () => _tiles);
            LeaveSeedTree();
            _loot.Reset();
            _rewards = null;
            FloorSwitches = null;
            _floorBlocks = null;
            _floorTrigger = null;
            _hasNativeFloorTrigger = false;
            _partialEnemyCount = false;
            (Enemies, KeyDoors, EnemyGates, TriggerGates, Chest, RoomTreasure) = (null, null, null, null, null, null);
            if (_admitSideViewEnemies)
                EnterEnemies(EnemyRoomArrival.FromWarp(entry.Link.Entrance.Tile));
        }
        else
        {
            var textWasOpen = _sideVisit.Reward?.Text.IsOpen == true;
            if (!_sideVisit.Departing && !textWasOpen)
                Vitality.BeginTick();
            if (Vitality.Health == 0)
                return;
            if (Sword.Tick(swordHeld, swordAvailable && !_sideVisit.Departing && !textWasOpen, Vitality.Knockback == 0))
            {
                _sideVisit.Movement.FaceForItem(AngleFor(buttons));
                Audio.Sound(GameplaySound.SwordSlash);
                Enemies?.Keese?.StartSwordSound();
            }
            if (_sideVisit.Tick(Sword.Active ? DPad.None : buttons, confirm, directionPressed, _frame, Vitality) is { } landing)
            {
                var entry = _sideEntry ?? throw new InvalidOperationException("No side-view return is active.");
                _sideEntry = null;
                _sideVisit = null;
                Position = landing.LandAt(Position);
                Facing = landing.Facing;
                PoseAngle = 0xff;
                AdjacentWalls = 0;
                _enteredSideStair = entry.Link.SourceTile;
                _enteredWarpTile = landing.Tile;
                Enter(entry.Source, null, warpArrivalTile: landing.Tile);
                RememberFloorEntrance();
                return;
            }
            if (!_sideVisit.Departing && !textWasOpen && _sideVisit.Reward?.Text.IsOpen != true &&
                Enemies?.Keese is { } flock)
            {
                flock.Tick(_frame - 1);
                if (Sword.Active && _swordArtwork is { } sword)
                    flock.TrySword(sword.BladeAt(_sideVisit.Position, _sideVisit.Facing, Sword.Phase),
                        _sideVisit.Position, _enemyBody);
                flock.TryContact(_enemyBody, Vitality, _sideVisit.Position);
                CountEnemyDefeats(Enemies);
                Enemies.RememberDefeats(_enemyMemory, Room.Address.Index);
            }
        }

        if (_sideVisit.Reward is { } reward)
            _progress.Merge(Room.Address, reward.Walk.Reward.RoomFlags);
        Position = _sideVisit.Position;
        Facing = _sideVisit.Facing;
        PoseAngle = _sideVisit.Angle;
        AdjacentWalls = _sideVisit.Movement.Walls;
    }

    private void FinishScroll(Transition active, bool keepVramOrigin = false)
    {
        _transition = null;
        _scrollRelease = active.Timing?.Release ?? 0;
        _enteredWarpTile = null;
        Enter(active.Destination, active.Direction, keepVramOrigin, active.Doors,
            stagedNpcs: active.IncomingNpcs, stagedEnemies: active.IncomingEnemies,
            arrivalMusicDelay: active.Timing?.ArrivalMusicDelay ?? 0);
        CompletedCrossings++;
        _gashaGrowth.Mature(5);
        CrossScreenWithFollower(active.Direction);
        _weaponContact.Clear();
        RememberFloorEntrance();
    }

    private void RememberFloorEntrance()
    {
        _floorEntranceFacing = Facing;
        _checkpoint = Position;
        Pit?.RememberEntrance(Position);
    }

    private void Enter(LogicalRoomGround destination, ScreenEdge? incoming, bool keepVramOrigin = false, DungeonDoorVisit? staged = null,
        byte? warpArrivalTile = null, bool preserveMount = false, IReadOnlyList<NpcDialogue>? stagedNpcs = null,
        RoomEnemyActors? stagedEnemies = null, byte arrivalMusicDelay = 0)
    {
        if (!keepVramOrigin)
        {
            _dungeonVramOriginY = 0;
            LargeScrollFrame = null;
        }
        var changedDungeon = Room.DungeonIndex != destination.DungeonIndex;
        if (changedDungeon)
            CrystalSwitchBits = 0;
        if (incoming is null)
            ReleaseFollower();
        Room = destination;
        Audio.EnterRoom(Room.Address, arrivalMusicDelay);
        _crackedFloor.Reset();
        ResetIceMotion();
        (GaleSeed, GaleMenu) = (null, null);
        MarkDungeonMapVisit();
        MarkOverworldMapVisit();
        KeyDoorHint = null;
        EnterNpcs(stagedNpcs);
        LeaveSeedTree();
        ReleaseOwlParts();
        ReleaseGashaNuts();
        (_gashaFlight, _gashaShrinkAge) = (null, -1);
        _loot.Reset();
        BindDoors(staged ?? PrepareDoors(destination, new RoomTileState(destination.Collision), null, Position));
        RestoreTileSequence();
        EnterGashaSoil();
        EnterFloorBlocks();
        FloorSwitches = _admitFloorSwitches?.Invoke(Room, _tiles);
        EnterRewards();
        EnterChest();
        EnterGroundTreasure();
        EnterShop();
        EnterRingCounter();
        EnterTreasureSource();
        EnterSeedTree();
        EnterTorches();
        EnterOwls();
        EnterBoomerangRoom();
        EnterCrystalSwitchRoom();
        EnterMinecartRoom(changedDungeon);
        EnterCompanionRoom(preserveMount);
        EnterMountedWarpRoom();
        EnterRailDoors(incoming);
        EnterDungeonSpinners();
        EnterBreakableSwitch();
        EnterEnemies(warpArrivalTile is { } tile ? EnemyRoomArrival.FromWarp(tile) :
            incoming is { } direction ? EnemyRoomArrival.FromScroll(direction) : default, stagedEnemies);
        EnterEncounter();
        EnterBraceletRoom();
        EnterShovelGround();
        EnterBombRoom();
        _surfaceSwim.Reset();
        _mermaidMotion.Reset();
        _swimSplashes.Clear();
        Vitality.SuppressContact(false);
        _featherJump = null;
    }

    private bool TryStartTileWarp()
    {
        if (_warpSurfaces is not { } surfaces || _warpGround?.Invoke(Room) is not { } ground ||
            TileDoorways.Find(Room.Address, ground, _tiles, Position, surfaces, warps, ref _enteredWarpTile) is not { } plan ||
            admit(plan.Address) is not { } target)
            return false;

        if (plan.Target.Kind == 1)
        {
            if (_warpGround?.Invoke(target) is not { } destination ||
                DirectRoomLanding.FromTiles(plan.Target.Tile, destination, surfaces) is not { } landing)
                return false;
            _tileWarp = (target, landing);
            _tileWarpHandoff = default;
            return true;
        }

        _doorwayTarget = target;
        _doorway = new(new(plan.SourceTile, target.Large ? (byte)0x78 : (byte)0x50,
            target.Large ? (byte)0xb0 : (byte)0x80, Angle: 0), suppressed: false);
        _doorway.Begin();
        return true;
    }

    private bool TryStartEdgeDeparture(ScreenEdge direction)
    {
        if (direction is ScreenEdge.Up or ScreenEdge.Down && _verticalWarps is { } lookup)
            foreach (var warp in lookup(Room.Address))
                if (warp.Edge == direction && (RoomFlags & warp.RequiredRoomFlag) == warp.RequiredRoomFlag &&
                    admit(new(warp.DestinationGroup, warp.DestinationRoom)) is { } room)
                {
                    _edgeDeparture = new(room, direction, Position, warp.LandAt(Position), (byte)direction, null, WalkIn: true);
                    _edgeDepartureTick = 0;
                    return true;
                }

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

        var landing = new DirectRoomLanding(target.Tile, (byte)facing);
        _edgeDeparture = new(proposed, direction, Position, landing.LandAt(Position), landing.Facing, landing.Tile, WalkIn: false);
        _edgeDepartureTick = 0;
        return true;
    }

    private void CompleteEdgeDeparture()
    {
        _edgeDeparture = null;
        RememberFloorEntrance();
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
        if (Enemies is { } combatants && (combatants.Darknuts.Count > 0 || combatants.SwordMoblins.Count > 0))
            UpdateWeapon();
        var enemyLoot = _loot.HasRules && (warps.Game == Game.Ages || Room.Address.Group != 1);
        if (_loot.Enabled && Room.Outdoors)
            Enemies?.Tick(frame, Position, _tiles.Collisions, pressed, angle, dropAvailable: _ => true,
                allocateDrop: drop => _loot.Allocate(drop, _tiles, Room.Terrain), deferProjectiles: true);
        else
            Enemies?.Tick(frame, Position, _tiles.Collisions, pressed, angle, deferProjectiles: _loot.Enabled);
        CountEnemyDefeats(Enemies);
        if (_loot.Enabled)
            _loot.TickAfterActors(frame + 1, Position, Vitality, _wallet, Enemies, _tiles, Room.Terrain, enemyLoot, _gashaGrowth.Mature);
        Enemies?.RememberDefeats(_enemyMemory, Room.Address.Index);
        // Original interaction updates run after the enemies and before fresh hit events.
        TickRoomRewardScripts();
        // Interactions see the previous trigger byte; floor parts update afterward.
        FloorSwitches?.Observe(Position, grounded: Pit?.ControlsLocked != true && _featherJump is null);
        var blade = CurrentSwordBlade();
        TickSeedTree(blade);
        StrikeGashaNut(blade);
        if (DarknutContactAllowed)
            _breakableSwitch?.Strike(blade, _switchRadiusY, _switchRadiusX);
        if (!Submerged)
            Enemies?.ResolveCombat(blade, Position, _enemyBody, Vitality, _weaponContact, DarknutContactAllowed, RaisedShield, Bomb?.Blast, RingBox.Active);
    }

    private void CountEnemyDefeats(RoomEnemyActors? enemies)
    {
        if (enemies is null)
            return;
        foreach (var source in enemies.LootSources())
            CountEnemyDefeat(source.Puff);
    }

    private void CountEnemyDefeat(EnemyDefeatPuff defeat)
    {
        if (defeat.TakeEnemyDefeat())
            _gashaGrowth.CountEnemyDefeat();
    }

    private void TickRoomRewardScripts()
    {
        if (_rewards is not { } rewards)
            return;
        RewardCues = _progress.TickRewards(Room.Address, rewards, RoomEnemyCount, FloorSwitches?.ActiveTriggers, _roomTorches?.LitCount,
            _lastSwordTerrainContact, Sword.SpinningTick >= 0);
        if (rewards.ControlsLocked)
        {
            ControlsLocked = true;
            Sword.Tick(false, available: false);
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

    private RoomGroundMotion GroundMotion => new(walking, Room.Address.Index, Room.Large, Room.Outdoors, _tiles, Room.Terrain);

    private void TickFloorBlocks(WalkingPosition before)
        => Position = RoomGroundMotion.AdvanceBlocks(_floorBlocks, before, Position, DPad.None, 0xff, Facing, AdjacentWalls);

    private void TickKeyDoors(WalkingPosition before, byte angle)
    {
        KeyDoors?.Tick(before, Position, angle, (byte)Facing, AdjacentWalls, reservedFree: _floorBlocks?.SlotFree != false);
        if (KeyDoors?.HintRequested is ushort text)
            OpenKeyDoorHint(text);
    }

    private void MoveOnGround(RoomGroundMotion.Sample? surface, DPad buttons, LinkTerrain currentGround, ItemButtons items, ItemButtons swimPressed, bool directionPressed)
    {
        var before = Position;
        if (TryStartDepthWarp(before, (swimPressed & ItemButtons.B) != 0))
            return;
        var motionAngle = PoseAngle;
        var boosted = PegasusTime > 0;
        var velocity = GroundBoost(before);
        if (OnIce && _iceMomentum is { } ice)
        {
            ice.Advance(PoseAngle, boosted);
            motionAngle = ice.Speed > 0 ? ice.Angle : (byte)0xff;
            velocity = ice.Velocity;
        }
        var move = MoveWithFlippers(before, buttons, PoseAngle, swimPressed, directionPressed) ?? GroundMotion.Move(before, surface is { } floor ? floor with { Walls = AdjacentWalls } : null,
            buttons, motionAngle, Facing, _floorBlocks, allowWater: HasFlippers && _flippers is not null, velocity: velocity, allowLava: _lavaFall is not null,
                additionalGround: HasMermaidSuit ? IsMermaidAccess : _minecartTracks is { } tracks ? tracks.IsPlatform : null);
        if (!OnIce)
            _iceMomentum?.ObserveDry(PoseAngle, currentGround, moved: move.Position != before, boosted);
        else if (motionAngle < 0x80 && move.Position == before && move.Request is null)
            _iceMomentum?.Obstructed();
        var separated = Submerged ? move.Position : _npcVisit.Separate(TreasureSource?.Separate(move.Position) ?? move.Position);
        (Position, AdjacentWalls) = (TickPushBody(separated, buttons, items), move.Walls);
        TickKeyDoors(before, PoseAngle);
        if (TryWarnAtPushExit(buttons) || EncounterTransitionsLocked || TryStartTileWarp())
            return;
        if (move.Request is not { } direction || TryStartEdgeDeparture(direction))
            return;

        var target = Room.Large ? DungeonNeighbor(direction)
            : Room.Outdoors ? edges.Neighbor(Room.Address, direction, (byte)(Position.X >> 8), warps) : null;
        if (target is not { } address || admit(address) is not { } proposed || proposed.Large != Room.Large ||
            proposed.Outdoors != Room.Outdoors || proposed.DungeonIndex != Room.DungeonIndex ||
            !Room.Outdoors && proposed.Tileset != Room.Tileset)
            return;

        var landing = Room.Large
            ? DungeonScroll.AtTick(Position, DungeonScroll.DurationFor(direction), direction, _dungeonVramOriginY).Position
            : SmallRoomScroll.AtTick(Position, SmallRoomScroll.DurationFor(direction), direction).Position;
        var stagedTiles = Room.Large && (_doorSetup is not null || _crackedPassages is not null) ? new RoomTileState(proposed.Collision) : null;
        if (_gashaGrowth.Planted != 0 && proposed.Outdoors)
        {
            var spots = GashaSpotsIn(proposed).Where(spot => _gashaGrowth.IsPlanted(spot.Id)).ToArray();
            if (spots.Length > 0)
            {
                stagedTiles ??= new RoomTileState(proposed.Collision);
                RestorePlantedGashaSoil(proposed, stagedTiles, spots);
            }
        }
        var stagedDoors = stagedTiles is null ? null : PrepareDoors(proposed, stagedTiles, direction, landing);
        var collision = stagedTiles is null ? proposed.Collision.Tiles : stagedTiles.Collisions;
        if (!GroundWalking.IsOrdinaryGround(landing, collision))
            return;
        var x = landing.X >> 8;
        var y = landing.Y >> 8;
        if (walking.BlocksProbe(collision[(y & 0xf0) | (x >> 4)], x, y))
            return;

        BeginScroll(direction, proposed, stagedDoors);
    }

    private void BeginScroll(ScreenEdge direction, LogicalRoomGround target, DungeonDoorVisit? doors)
    {
        RoomScrollTiming? timing = null;
        if (!Room.Large && !HasStoryFlag(GameplayProgress.OpeningStoryComplete) && _openingScrollTimings is { } timings)
        {
            var edge = (Source: Room.Address, Destination: target.Address, Direction: direction);
            timing = timings.Find(edge.Source, edge.Destination, direction, _openingScrollHistory.Contains(edge));
            if (timing is not null)
                _openingScrollHistory.Add(edge);
        }
        var transition = new Transition(direction, target, Position, doors, PrepareNpcs(target), Timing: timing);
        _transition = transition;
        var enemies = _admitEnemies?.Invoke(target, EnemyRoomArrival.FromScroll(direction), _enemyMemory.DefeatedSlots(target.Address.Index));
        if (enemies is not null)
        {
            var collision = doors is null ? target.Collision.Tiles : doors.Tiles.Collisions;
            enemies.InitializeForScroll(_frame - 1, Position, collision);
            _transition = transition with { IncomingEnemies = enemies };
        }
        _scrollTick = 0;
        if (Room.Large)
            LargeScrollFrame = DungeonScroll.AtTick(Position, 0, direction, _dungeonVramOriginY);
        else
            ScrollFrame = SmallRoomScroll.AtTick(Position, 0, direction, timing);
    }

    private bool IsMermaidAccess(WalkingPosition position)
        => IsSurfaceSwimWater(position) || _minecartTracks?.IsPlatform(position) == true;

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

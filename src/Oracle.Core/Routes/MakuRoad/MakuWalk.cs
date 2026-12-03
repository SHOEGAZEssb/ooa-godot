namespace Oracle.Core;

public enum MakuWarpPhase : byte { Walking, Leaving, Entering, Scrolling }

/// <summary>Ground walking and shared warps for both Ages Maku Road entrances.</summary>
public sealed class MakuWalk(GroundWalking walking, RoomCollision? tree, RoomCollision lynna,
    RoomTerrain? townTerrain = null, IReadOnlyDictionary<byte, RoomCollision>? road = null, RoomTerrain? northStairs = null,
    bool past = false, DungeonFloor? floor = null, IReadOnlyDictionary<byte, (RoomTerrain Terrain, BlockShutterRule Rule)>? shutters = null,
    IReadOnlyDictionary<byte, RandomEnemyRule>? randomEnemies = null, ActorMotion? actorMotion = null, ushort seed = 0x715a,
    BodyContact? flyingContact = null, LinkSwordArtwork? sword = null,
    IReadOnlyDictionary<byte, (RoomTerrain Terrain, BlockPushRule[] Rules)>? floorBlocks = null,
    Func<byte, int, bool>? canSpawnOnTile = null,
    IReadOnlyDictionary<byte, ShutterPlacement[]>? enemyShutters = null, Func<byte, ulong?>? dropProbability = null,
    IReadOnlyDictionary<byte, PressureRevealRule>? pressureReveals = null,
    Func<byte, byte, ChestPlacement?>? chests = null, byte dungeonIndex = 0,
    IReadOnlyDictionary<byte, SmallKeyDoorPlacement[]>? keyDoors = null,
    IReadOnlyDictionary<byte, EntryShutterPlacement[]>? entryShutters = null, Func<byte, StairPuzzleSetup?>? stairPuzzles = null,
    SideRoomPassage? sidePassage = null, Func<byte, IEnumerable<PositionedEnemyPlacement>>? positionedEnemies = null,
    BodyContact? stalfosContact = null, Func<byte, BlockGatePlacement?>? blockGates = null,
    Func<byte, byte, GroundTreasurePlacement?>? groundTreasures = null,
    IReadOnlyDictionary<byte, RoomTerrain>? dungeonTerrain = null, RoomTerrain? treeTerrain = null,
    Func<byte, byte, IEnumerable<TileWarpPlacement>>? tileWarps = null,
    Func<byte, byte, IEnumerable<NpcTalkPlacement>>? roomNpcs = null, Func<byte, byte, TimedTileRecipe?>? tileSequences = null,
    Func<byte, byte, IEnumerable<VerticalEdgeWarpPlacement>>? edgeWarps = null,
    Func<byte, byte, ScriptedEncounter?>? encounter = null, BodyContact? archerContact = null, byte? encounterStoryState = null, IEnumerable<byte>? initialStoryFlags = null)
{
    public const byte TreeRoom = 0x38;
    public const byte TownRoom = 0x48;
    public const byte PathRoom = 0x04;
    public const byte PastPathRoom = 0x0d;
    public const byte NorthPathRoom = 0x03;

    public const byte PathTopRoom = 0x01;

    public static bool IsPathRoom(byte room) => room is >= PathTopRoom and <= PathRoom;

    private const byte TownDoor = 0x21;
    private const byte NorthDoor = 0x07;
    private const byte TreeDoor = 0x52;
    private const int ExitFrames = VerticalWarpWalk.SourceUpdates - 1;
    private const int EntryFrames = 28;
    private readonly record struct Warp(byte Destination, byte Angle, WalkingPosition Entrance,
        bool Instant = false, bool WalkIn = true, byte? SuppressTile = null);
    private Warp _warp;
    private int _warpTick;
    private byte? _suppressedWarpTile;
    private WalkingPosition _scrollStart;
    private ScreenEdge _scrollDirection;
    private byte _scrollDestination;
    private byte _vramOriginY;
    private int _scrollTick;

    private readonly OracleRandom _enemyRandom = new(seed);
    private readonly RoomEnemyMemory _rememberedEnemies = new();
    private byte _previousButtons;
    private RoomTileState? _visitTiles, _scrollTiles;
    private readonly HashSet<byte> _solvedStairs = [];
    private readonly SideRoomExit _sideExit = new();
    private int _descent;
    private bool _suppressStair;
    public bool InSideRoom { get; private set; }
    public byte SideRoom => sidePassage?.Link.Destination.Index ?? 0;
    public bool Descending => _descent != 0;
    public int ReturnedFromSideRoom { get; private set; }
    public RoomRewardSession? SideReward => sidePassage?.Reward;
    public int Rupees => SideReward?.Walk.Reward.Rupees ?? 0;
    public byte VisibleRoom => InSideRoom ? SideRoom : Room;
    private readonly DungeonUnlocks? _unlocks = floor is null ? null : new DungeonUnlocks(floor);
    public SmallKeyDoors? KeyDoors { get; private set; }
    public SmallKeyDoors? ScrollingKeyDoors { get; private set; }
    public EntryShutterPlacement? EnteredShutter { get; private set; }
    public EntryShutterPlacement? ScrollingEntryShutter { get; private set; }
    public byte MetatileCollision(byte tile) => _visitTiles is { } visit ? visit.Collisions[tile] : (byte)0xff;
    public byte UnlockedEdges(byte room) => _unlocks?.Edges(room) ?? 0;
    private readonly HashSet<(byte Group, byte Room)> _openedChests = [];
    private readonly HashSet<(byte Group, byte Room)> _gatheredTreasures = [];
    public GroundTreasure? RoomTreasure { get; private set; }
    public int HeartPieces { get; private set; }
    public TreasureChest? Chest { get; private set; }
    public DungeonKeys Keys { get; } = new();
    public byte SmallKeys => Keys.Count(dungeonIndex);
    public LinkRestrictions Restrictions { get; private set; }
    public LinkSwordSwing Sword { get; } = new();
    public int FrameCounter { get; private set; }
    public LinkVitality Vitality { get; } = new();
    public BlockShutter? Shutter { get; private set; }
    public BlockStairReveal? StairReveal { get; private set; }
    public TriggerShutters? TriggerShutters { get; private set; }
    public bool StairPuzzleSolved => StairReveal?.Solved == true;
    private readonly Dictionary<(byte Group, byte Room), byte> _roomFlags = [];
    public TimedTileSequence? TileSequence { get; private set; }
    private readonly RoomScreenShake _screenShake = new();
    public (int X, int Y) ScreenShakeOffset => _screenShake.Offset;
    private readonly HashSet<byte> _storyFlags = new(initialStoryFlags ?? []);
    public bool HasStoryFlag(byte flag) => _storyFlags.Contains(flag);

    public bool IsNpcPresent(NpcTalkPlacement npc)
        => npc.Group == RoomGroup && npc.Room == Room &&
            (npc.RequiredStoryFlag == 0 || HasStoryFlag(npc.RequiredStoryFlag)) &&
            Observer?.Position != npc.Position;
    public byte RoomFlags => _roomFlags.GetValueOrDefault((RoomGroup, Room));

    public bool TryStartTileSequence()
    {
        if (Phase != MakuWarpPhase.Walking || TileSequence is not null ||
            tileSequences?.Invoke(RoomGroup, Room) is not { } recipe || CollisionForCurrentRoom() is not { } collision)
            return false;
        _visitTiles ??= new RoomTileState(collision);
        TileSequence = new TimedTileSequence(recipe, _visitTiles);
        return true;
    }

    private RoomCollision? CollisionForCurrentRoom()
        => InDungeon ? road![Room] : Room == TreeRoom ? tree : lynna;

    private void AdvanceTileSequence()
    {
        if (TileSequence is not { } sequence)
            return;
        var completed = sequence.Complete;
        var previousStage = sequence.Stage;
        sequence.Tick();
        if (sequence.Stage != previousStage)
            _screenShake.Start(sequence.Recipe.ShakeUpdates);
        _screenShake.Tick(_enemyRandom);
        if (!completed && sequence.Complete)
            _roomFlags[(RoomGroup, Room)] = (byte)(RoomFlags | sequence.Recipe.CompletionFlag);
    }

    private void RestoreTileSequence()
    {
        TileSequence = null;
        if (tileSequences?.Invoke(RoomGroup, Room) is not { } recipe ||
            (RoomFlags & recipe.CompletionFlag) == 0 || CollisionForCurrentRoom() is not { } collision)
            return;
        _visitTiles ??= new RoomTileState(collision);
        TileSequence = TimedTileSequence.RestoreCompleted(recipe, _visitTiles);
    }

    private PushBlockTrigger? _blockGate;
    private BlockGatePlacement? _blockGatePlacement;
    public byte FloorMetatile(byte tile, byte initial)
        => _visitTiles?.MetatileOr(tile, _blockGatePlacement?.Tile == tile ? _blockGate!.SourceTile(initial) : initial) ?? initial;
    public PressureSwitch? FloorSwitch { get; private set; }
    public TriggeredTileReveal? FloorReveal { get; private set; }
    public EnemyGateShutters? EnemyShutters { get; private set; }
    public EnemyGateShutters? ScrollingShutters { get; private set; }
    public PushBlockGround? FloorBlocks { get; private set; }
    public KeeseFlock? FlyingEnemies { get; private set; }
    public IReadOnlyList<Gel> Gels { get; private set; } = [];
    // Retain original slots for actors not yet supported so enemy shutters
    // never report an unimplemented encounter as cleared.
    public IReadOnlyList<PositionedEnemyPlacement> PendingActors { get; private set; } = [];
    public IReadOnlyList<Stalfos> Stalfos { get; private set; } = [];
    public IReadOnlyList<CardinalArcher> Archers { get; private set; } = [];
    private readonly RoomProjectiles _projectiles = new();
    public IEnumerable<EnemyArrow> EnemyArrows => _projectiles.Arrows;

    public SceneScript? BattleDialogue { get; private set; }
    private ushort? _battleVictoryText;
    public bool IsBattleVictoryLine => BattleDialogue?.Text is { } line && line == _battleVictoryText;
    public SceneScript? Aftermath { get; private set; }
    private AxisWaypoint[]? _scenePath;
    private ScriptedAxisWalk? _scriptedPath;
    public bool ScriptedWalkActive => _scriptedPath is not null;
    public bool SceneControlLocked { get; private set; }
    public SceneScript? Departure { get; private set; }
    public EncounterOpening? Opening { get; private set; }
    public EncounterObserver? Observer { get; private set; }
    public bool TransitionsLocked => Opening is not null || Departure is { Complete: false };
    public byte PastTreeState { get; private set; }
    public byte PastAdviceText { get; private set; }
    public ushort? EncounterText => Opening?.Text ?? BattleDialogue?.Text ?? Aftermath?.Text ?? Departure?.Text;

    public void CloseEncounterText()
    {
        if (Opening?.Text is not null)
            Opening.CloseText();
        else if (BattleDialogue?.Text is not null)
            BattleDialogue.CloseText();
        else if (Aftermath?.Text is not null)
            Aftermath.CloseText();
        else if (Departure?.Text is not null)
            Departure.CloseText();
    }

    public int ActiveArchers => Archers.Count(actor => actor.Defeat.CountsAsEnemy);

    public bool TryStartOpening(byte storyState, bool alreadySaved)
    {
        if (alreadySaved || storyState is not (1 or 2) ||
            Phase != MakuWarpPhase.Walking || Opening is not null || Archers.Count != 0 || actorMotion is null ||
            encounter?.Invoke(RoomGroup, Room) is not { Opening: { } recipe, Actors: [var right, var left] } row ||
            (row.Aftermath is { SavedFlag: not 0 } progress && HasStoryFlag(progress.SavedFlag)) ||
            CollisionForCurrentRoom() is not { } collision)
            return false;
        PastTreeState = storyState;
        _visitTiles ??= new RoomTileState(collision);
        Opening = new EncounterOpening(recipe, right.Position, left.Position);
        Restrictions = LinkRestrictions.Movement | LinkRestrictions.Sword;
        return true;
    }

    public bool TryStartEncounter(bool enableDialogue = true, bool enableAftermath = true)
    {
        if (Phase != MakuWarpPhase.Walking || Archers.Count != 0 || actorMotion is null ||
            encounter?.Invoke(RoomGroup, Room) is not { } recipe ||
            recipe.Actors.Any(actor => actor is not { Enemy: 0x20, Subtype: 0 }))
            return false;
        Archers = recipe.Actors.Select((actor, index) => new CardinalArcher(actor, actorMotion, (byte)(index + 1))).ToArray();
        StartEncounterDialogue(recipe, enableDialogue, enableAftermath);
        return Archers.Count != 0;
    }

    private void StartEncounterDialogue(ScriptedEncounter recipe, bool enableDialogue, bool enableAftermath)
    {
        var dialogue = enableDialogue ? recipe.Dialogue : null;
        BattleDialogue = dialogue is null ? null : new SceneScript(dialogue.Program);
        _battleVictoryText = dialogue?.ClearedText;
        var aftermath = enableDialogue && enableAftermath ? recipe.Aftermath : null;
        _scenePath = aftermath?.Path;
        Aftermath = aftermath is null ? null : new SceneScript(aftermath.Program, ApplySceneEffect, AdvanceScenePath);
        Departure = Aftermath is not null && recipe.Departure is { } departure ? new SceneScript(departure) : null;
    }

    public ushort RoomRandomState => _enemyRandom.State;
    public byte DefeatedEnemySlots => _rememberedEnemies.DefeatedSlots(Room);
    private int ActiveEnemies => CountedGels + (FlyingEnemies?.EnemyCount ?? 0) + PendingActors.Count + Stalfos.Count(actor => actor.Defeat.CountsAsEnemy);
    public int EnemyCount => ActiveEnemies + (_blockGate?.EnemyCount ?? 0);
    public int CountedGels => Gels.Count(gel => gel.Defeat.CountsAsEnemy);
    public byte? SuppressedWarpTile => _suppressedWarpTile;
    public bool IsPast { get; } = past;
    public byte DungeonEntryRoom => IsPast ? PastPathRoom : PathRoom;
    public bool InDungeon => road?.ContainsKey(Room) == true;
    public byte RoomGroup => InSideRoom ? (byte)6 : InDungeon ? (byte)4 : IsPast ? (byte)1 : (byte)0;
    public byte Room { get; private set; } = past ? TownRoom : TreeRoom;
    public WalkingPosition Position { get; private set; } = past ? new(0x1800, 0x3000) : new(0x5000, 0x6800);
    public RoomCamera Camera { get; private set; }
    public byte Facing { get; private set; } = 2;
    public byte Angle { get; private set; } = 0xff;
    public byte AdjacentWalls { get; private set; }
    public bool OnStairs { get; private set; }
    public MakuWarpPhase Phase { get; private set; }
    public int CompletedWarps { get; private set; }
    public int CompletedScrolls { get; private set; }
    public int DungeonEntries { get; private set; }
    public WalkingPosition? DungeonCheckpoint { get; private set; }
    public ScreenEdge? ScrollDirection => Phase == MakuWarpPhase.Scrolling ? _scrollDirection : null;
    public byte? ScrollingTo => Phase == MakuWarpPhase.Scrolling ? _scrollDestination : null;
    public WalkingPosition? Respawn { get; private set; }

    /// <summary>Advance one gameplay frame, with automatic input during native warp movement.</summary>
    public void Tick(DPad input, bool swordHeld = false, bool secondaryHeld = false)
    {
        FrameCounter++;
        var buttons = (byte)((byte)input | (swordHeld ? 1 : 0) | (secondaryHeld ? 2 : 0));
        var pressed = buttons & ~_previousButtons;
        var newButtons = pressed != 0;
        _previousButtons = buttons;
        if (InSideRoom || Descending)
        {
            TickSideRoom(input, (pressed & 3) != 0, (pressed & 0xf0) != 0);
            return;
        }
        if (RoomTreasure?.TextRequested == true || EncounterText is not null)
            return;
        var resumesFromCutscene = Opening?.Handoff == true;
        if (resumesFromCutscene)
        {
            Opening = null;
            input = DPad.None;
            swordHeld = false;
        }
        if (Opening is { LocksMovement: true } intro)
        {
            if (Archers.Count != 0 && _visitTiles is { } tiles)
                TickOutdoorCombat(tiles.Collisions);
            AdvanceOpening(intro);
            Angle = 0xff;
            return;
        }
        if (Chest is { BlocksControl: true } opening)
        {
            Angle = 0xff;
            opening.Tick();
            return;
        }
        Vitality.BeginTick(applyQueuedDamage: Phase == MakuWarpPhase.Walking && FloorBlocks?.Pit.ControlsLocked != true);
        if (resumesFromCutscene)
            Vitality.ProtectAfterCutscene();
        if (Vitality.Health == 0)
        {
            Angle = 0xff;
            return;
        }
        if (Phase == MakuWarpPhase.Scrolling)
        {
            AdvanceScroll();
            return;
        }
        if (Phase != MakuWarpPhase.Walking)
        {
            AdvanceWarp();
            return;
        }

        if ((pressed & 1) != 0 && InDungeon && Chest is { } chest &&
            _visitTiles is { } chestTiles && FloorBlocks?.Pit.ControlsLocked != true &&
            Vitality.Knockback == 0 && Restrictions == LinkRestrictions.None &&
            chest.TryOpen(Position, Facing, walking.ScanWalls(Position, chestTiles.Collisions), aPressed: true))
        {
            _openedChests.Add((RoomGroup, Room));
            Angle = 0xff;
            return;
        }

        var previousFacing = Facing;
        var requestedAngle = walking.AngleFor(input);
        var wasSwinging = Sword.Active;
        var startedSwing = Sword.Tick(swordHeld,
            sword is not null && (FlyingEnemies is not null || Gels.Count != 0 || Stalfos.Count != 0 || Archers.Count != 0) &&
            (Restrictions & LinkRestrictions.Sword) == 0, canStart: Vitality.Knockback == 0);
        if (startedSwing && !wasSwinging)
            _enemyRandom.Next(); // The native weapon item draws its initial slash-sound variation.
        if ((!Sword.Active || startedSwing) && (Restrictions & LinkRestrictions.Movement) == 0)
            Facing = (byte)LinkWalkPose.FacingFromAngle(Facing, requestedAngle);
        if (Sword.Active)
            input = DPad.None;
        Angle = walking.AngleFor(input);
        var canMove = (Restrictions & LinkRestrictions.Movement) == 0;
        var movementAngle = canMove ? Angle : (byte)0xff;
        if (InDungeon)
        {
            var roomCollision = road![Room];
            var roadTerrain = dungeonTerrain?.GetValueOrDefault(Room) ?? (Room == PathTopRoom ? northStairs : null);
            ScreenEdge? request = null;
            var blockGround = FloorBlocks;
            var groundCollision = _visitTiles is { } roomTiles ? roomTiles.Collisions : roomCollision.Tiles;
            var beforeWalk = Position;
            var recoiling = false;
            if (Vitality.Knockback > 0)
            {
                AdjacentWalls = walking.ScanWalls(Position, groundCollision);
                var before = Position;
                Position = Vitality.ApplyRoomKnockback(Game.Ages, Room, large: true, outdoors: false,
                    walking, Position, AdjacentWalls);
                if (blockGround is not null)
                    Position = blockGround.TickUncontrolled(before, Position);
                recoiling = Vitality.Knockback != 0;
            }

            if (recoiling)
                (Angle, Facing) = (0xff, previousFacing);
            else if (Shutter is { } shutter)
            {
                shutter.Tick(canMove ? input : DPad.None);
                Position = shutter.Movement.Position;
                Angle = shutter.Movement.Angle;
                Facing = (byte)shutter.Movement.Facing;
                AdjacentWalls = shutter.Movement.Walls;
                request = shutter.Movement.EdgeRequest;
            }
            else if (blockGround is not null)
            {
                blockGround.Position = Position;
                blockGround.Facing = Facing;
                blockGround.Tick(canMove ? input : DPad.None, advanceVitality: false);
                Position = blockGround.Position;
                Angle = blockGround.Angle;
                Facing = (byte)blockGround.Facing;
                AdjacentWalls = blockGround.Walls;
                request = blockGround.EdgeRequest;
            }
            else
            {
                OnStairs = roadTerrain?.At(RoomTerrain.TileUnder(Position)) == LinkTerrain.Stairs;
                var step = walking.MoveInRoom(Room, large: true, outdoors: false, groundCollision, Position, movementAngle, out var walls, roadTerrain);
                AdjacentWalls = walls;
                Position = step.Position;
                request = step.Request;
            }
            KeyDoors?.Tick(beforeWalk, Position,
                canMove && !recoiling && blockGround?.Pit.ControlsLocked != true ? Angle : (byte)0xff,
                Facing, AdjacentWalls, reservedFree: blockGround?.BlockSprite is null);
            if (TriggerShutters is { } triggered)
            {
                var checkpoint = triggered.Tick(Position, Respawn, FloorSwitch?.Trigger ?? 0);
                if (checkpoint != Respawn && checkpoint is { } point)
                    blockGround?.Pit.RememberEntrance(point);
                Respawn = checkpoint;
            }
            if (StairReveal is { } stairs && blockGround is not null)
            {
                if (!stairs.Restored)
                {
                    stairs.Tick(blockGround.HasMovedFrom(stairs.Rule.Block));
                    if (stairs.Solved)
                        _solvedStairs.Add(Room);
                }
                if (!StairAperture.IsOver(Position, stairs.Rule.Stair))
                    _suppressStair = false;
                if (sidePassage?.Link is { } passage && passage.Source == new LayoutAddress(RoomGroup, Room) &&
                    passage.SourceTile == stairs.Rule.Stair && stairs.Visible && !_suppressStair &&
                    StairAperture.Accepts(Position, stairs.Rule.Stair))
                {
                    _descent = 1;
                    UpdatePathView();
                    return;
                }
            }
            if (FloorSwitch is { } floorSwitch)
            {
                FloorReveal?.Tick(floorSwitch.Trigger);
                floorSwitch.Observe(Position, radiusY: 6, radiusX: 6, grounded: blockGround?.Pit.ControlsLocked != true);
            }
            if (EnemyShutters is { } gateSet)
                Respawn = gateSet.Tick(Position, Respawn, EnemyCount);
            if (_blockGate is { } blockGate && _blockGatePlacement is { } placement && blockGround is not null)
            {
                blockGate.Observe(blockGround.HasMovedFrom(placement.Tile), ActiveEnemies);
                blockGround.LockedBlock = blockGate.Locked ? placement.Tile : null;
            }
            if (FlyingEnemies is { } flock)
            {
                flock.Tick();
                if (flyingContact is { } profile)
                {
                    if (Sword.Active && sword is not null)
                        flock.TrySword(sword.BladeAt(Position, Facing, Sword.Phase), Position, profile);
                    flock.TryContact(profile, Vitality, Position);
                }
            }
            foreach (var stalfos in Stalfos)
                stalfos.Tick(_enemyRandom, Position, groundCollision);
            if (stalfosContact is { } body)
            {
                if (Sword.Active && sword is not null)
                {
                    var blade = sword.BladeAt(Position, Facing, Sword.Phase);
                    foreach (var stalfos in Stalfos)
                        stalfos.TrySword(blade, Position, body);
                }
                foreach (var stalfos in Stalfos)
                    if (stalfos.TryContact(body, Vitality, Position))
                        break;
            }
            foreach (var stalfos in Stalfos)
            {
                stalfos.Defeat.Remember(_rememberedEnemies, Room);
                stalfos.Defeat.ConsumeDropRoll(_enemyRandom, dropProbability?.Invoke(stalfos.Placement.Enemy));
            }
            Restrictions = LinkRestrictions.None;
            foreach (var gel in Gels)
                Restrictions |= gel.Tick(_enemyRandom, Position, groundCollision, FrameCounter, newButtons, requestedAngle);
            foreach (var gel in Gels)
            {
                if (Sword.Active && sword is not null)
                    gel.TrySword(sword.BladeAt(Position, Facing, Sword.Phase));
                gel.TryAttach(Position);
            }
            foreach (var gel in Gels)
            {
                gel.Defeat.Remember(_rememberedEnemies, Room);
                gel.Defeat.ConsumeDropRoll(_enemyRandom, dropProbability?.Invoke(0x43));
            }
            if (FlyingEnemies is { } flying)
                foreach (var keese in flying.Actors)
                {
                    keese.Defeat.Remember(_rememberedEnemies, Room);
                    keese.Defeat.ConsumeDropRoll(_enemyRandom, dropProbability?.Invoke(0x32));
                }
            if (RoomTreasure is { } treasure && blockGround?.Pit.ControlsLocked != true && Vitality.Knockback == 0)
            {
                treasure.Tick(Position);
                if (treasure.TextRequested)
                {
                    _gatheredTreasures.Add((RoomGroup, Room));
                    return; // Native camera stops on the pickup/text request.
                }
            }
            AdvanceTileSequence();
            UpdatePathView();
            if (TryPositionWarp(groundCollision))
                return;

            if (request is { } direction)
            {
                if (floor?.Neighbor(Room, direction) is { } neighbor &&
                    road.TryGetValue(neighbor, out var destination))
                    BeginScroll(neighbor, direction, destination);
                else if (direction == ScreenEdge.Down && Room == DungeonEntryRoom && Position.X < 0x8000)
                    BeginWarp(new(TownRoom, 16, new(0x1800, 0x2800), WalkIn: false, SuppressTile: TownDoor));
            }
            return;
        }

        var terrain = Room == TownRoom ? townTerrain : treeTerrain;
        var collision = _visitTiles is { } visit ? visit.Collisions : (Room == TreeRoom ? tree! : lynna).Tiles;
        AdjacentWalls = walking.ScanWalls(Position, collision);
        var surface = terrain?.At(RoomTerrain.TileUnder(Position)) ?? LinkTerrain.Normal;
        OnStairs = surface == LinkTerrain.Stairs;
        if (Vitality.Knockback > 0)
            Position = Vitality.ApplyRoomKnockback(Game.Ages, Room, large: false, outdoors: true, walking, Position, AdjacentWalls);
        var recoilingOutside = Vitality.Knockback > 0;
        if (recoilingOutside)
            (Angle, Facing) = (0xff, previousFacing);
        // Link can move on the same update as the last recoil step.
        var moved = recoilingOutside ? Position : walking.StepOnTerrain(Position, movementAngle, AdjacentWalls, surface).Position;
        var edge = RoomBoundary.Check(Game.Ages, Room, large: false, outdoors: true, moved,
            recoilingOutside ? (byte)0xff : movementAngle, delay: 0);
        var walkable = recoilingOutside || GroundWalking.IsOrdinaryGround(edge.Position, collision) ||
            terrain?.At(RoomTerrain.TileAt(edge.Position)) == LinkTerrain.Stairs;
        if (walkable)
            Position = edge.Position;
        // The script sees the count before this update's defeat parts finish.
        var enemiesBeforeParts = BattleDialogue is not null ? ActiveArchers : 0;
        TickOutdoorCombat(collision);
        BattleDialogue?.Tick(SceneSignal.None, Position, enemiesBeforeParts);
        if (Opening is { } openingScene)
            AdvanceOpening(openingScene);
        if (Observer is { } observer)
        {
            observer.Tick(enemiesBeforeParts);
            Position = observer.Separate(Position);
        }
        if (roomNpcs is not null)
            foreach (var npc in roomNpcs(RoomGroup, Room))
                if (IsNpcPresent(npc))
                    Position = ContactGeometry.Separate(npc.Position, Position, npc.RadiusY + 6, npc.RadiusX + 6);

        AdvanceTileSequence();
        Aftermath?.Tick(BattleDialogue?.Complete == true ? SceneSignal.EncounterFinished : SceneSignal.None,
            Position, roomFlags: RoomFlags);
        Departure?.Tick(Aftermath?.Complete == true ? SceneSignal.EncounterFinished : SceneSignal.None, Position);
        // A position warp can trigger even when no direction is held.
        ClearWarpSuppression();
        if (TransitionsLocked)
            return;
        if (TryPositionWarp(collision))
            return;

        if (Room == TownRoom && road?.ContainsKey(DungeonEntryRoom) == true)
        {
            if (TownDoorAccepts(Position, _suppressedWarpTile == TownDoor))
            {
                BeginWarp(new(DungeonEntryRoom, 0, new(0x7800, 0xb000), Instant: true));
                return;
            }
        }

        if (walkable)
        {
            if (edge.Request is { } direction && TryVerticalEdgeWarp(direction))
                return;
            if (!IsPast && (Room, edge.Request) == (TreeRoom, ScreenEdge.Down))
                BeginWarp(new(TownRoom, 16, new(0x5000, 0xf000)));
            else if (!IsPast && (Room, edge.Request) == (TownRoom, ScreenEdge.Up))
                BeginWarp(new(TreeRoom, 0, new(0x5000, 0x8000)));
        }
    }

    private void ApplySceneEffect(SceneEffect effect, byte value)
    {
        switch (effect)
        {
            case SceneEffect.SetControlLock:
                var locked = value != 0;
                if (locked && !SceneControlLocked)
                    Vitality.ProtectDuringSceneLock();
                SceneControlLocked = locked;
                Restrictions = locked ? LinkRestrictions.Movement | LinkRestrictions.Sword : LinkRestrictions.None;
                break;
            case SceneEffect.RestoreActorMovement:
                _scriptedPath = null;
                break;
            case SceneEffect.StartRoomTileSequence:
                if (!TryStartTileSequence())
                    throw new InvalidOperationException("The requested room tile sequence could not start.");
                break;
            case SceneEffect.SetStoryFlag:
                _storyFlags.Add(value);
                break;
            case SceneEffect.SetPastMapAdvice:
                PastAdviceText = value;
                break;
            case SceneEffect.AdvancePastStoryStage:
                PastTreeState++;
                break;
            default:
                throw new InvalidOperationException($"Unsupported outdoor scene effect {effect}.");
        }
    }

    private bool AdvanceScenePath(byte index)
    {
        if (index != 0 || _scenePath is null)
            throw new InvalidOperationException("The scene requested an unavailable movement preset.");
        _scriptedPath ??= new ScriptedAxisWalk(_scenePath);
        var facing = Facing;
        Position = _scriptedPath.Tick(Position, ref facing, out var angle);
        (Facing, Angle) = (facing, angle);
        return _scriptedPath.Complete;
    }

    private void AdvanceOpening(EncounterOpening scene)
    {
        if (actorMotion is not { } motion)
            return;
        var wasPatched = scene.PatchPublished;
        var wasApproaching = scene.ReadyToApproach;
        var converted = scene.Converted;
        scene.Tick(Position, motion.ContactAngles);
        if (!wasPatched && scene.PatchPublished)
            _visitTiles!.Replace(scene.Recipe.Tile, scene.Recipe.Replacement, scene.Recipe.Collision);
        if (wasApproaching && scene.LocksMovement)
            (Facing, Angle) = (0, 0xff);
        Restrictions = scene.LocksMovement ? LinkRestrictions.Movement | LinkRestrictions.Sword : LinkRestrictions.None;

        if (scene.Converted == converted)
            return;
        var recipe = encounter?.Invoke(RoomGroup, Room)
            ?? throw new InvalidOperationException("The scripted encounter disappeared during conversion.");
        // The native interactions publish the left actor's combat replacement
        // first, then the right actor in the following update.
        var actor = recipe.Actors[2 - scene.Converted];
        Archers = [.. Archers, new CardinalArcher(actor, motion, (byte)scene.Converted)];
        if (scene.Handoff)
        {
            StartEncounterDialogue(recipe, enableDialogue: true, enableAftermath: true);
            if (recipe.Observer is { } observer)
                Observer = new EncounterObserver(observer, scene.Recipe.Npc, scene.ObserverPoseAge);
        }
    }

    private void TickOutdoorCombat(ReadOnlySpan<byte> collision)
    {
        if (actorMotion is not { } motion)
            return;
        foreach (var actor in Archers)
        {
            actor.Tick(_enemyRandom, Position, collision);
            if (actor.ArrowRequested)
                _projectiles.SpawnArrow(actor.Position, actor.Angle);
        }
        _projectiles.Tick(motion, collision);
        var blade = Sword.Active && sword is not null ? sword.BladeAt(Position, Facing, Sword.Phase) : default;
        if (archerContact is { } profile)
        {
            if (blade.Damage != 0)
                foreach (var actor in Archers)
                    actor.TrySword(blade, Position, profile);
            foreach (var actor in Archers)
                if (actor.TryContact(profile, Vitality, Position))
                    break;
        }
        _projectiles.CheckContacts(blade, Position, Vitality, motion);
        foreach (var actor in Archers)
            actor.Defeat.ConsumeDropRoll(_enemyRandom, dropProbability?.Invoke(actor.Placement.Enemy));
    }

    public void SetPreviewPosition(WalkingPosition position, byte facing)
    {
        Position = position;
        Facing = facing;
        if (FloorBlocks is { } ground)
            (ground.Position, ground.Facing) = (position, facing);
        Camera = InDungeon ? RoomCamera.CenterAt(position, RoomLayout.LargePixelWidth, RoomLayout.LargePixelHeight) : default;
    }

    /// <summary>Native single-tile warp probe for Lynna City's partially solid left doorway.</summary>
    public static bool TownDoorAccepts(WalkingPosition position, bool justEntered)
        => TileWarpPlacement.Accepts(position, TownDoor, partiallySolid: true, suppressed: justEntered);

    /// <summary>Native single-tile warp probe at the north end of Maku Road.</summary>
    public static bool NorthDoorAccepts(WalkingPosition position, bool justEntered)
        => TileWarpPlacement.Accepts(position, NorthDoor, partiallySolid: true, suppressed: justEntered);

    /// <summary>Native floor-door warp probe to return from the present Maku Tree.</summary>
    public static bool TreeDoorAccepts(WalkingPosition position, bool justEntered)
        => TileWarpPlacement.Accepts(position, TreeDoor, partiallySolid: false, suppressed: justEntered);

    private bool TryVerticalEdgeWarp(ScreenEdge edge)
    {
        if (edgeWarps is null)
            return false;
        foreach (var row in edgeWarps(RoomGroup, Room))
        {
            if (row.Edge != edge || (RoomFlags & row.RequiredRoomFlag) != row.RequiredRoomFlag ||
                row.DestinationGroup != (IsPast ? 1 : 0) ||
                !(row.DestinationRoom == TownRoom || row.DestinationRoom == TreeRoom && tree is not null))
                continue;
            BeginWarp(new(row.DestinationRoom, (byte)((int)edge << 3), row.LandAt(Position)));
            return true;
        }
        return false;
    }

    private bool TryPositionWarp(ReadOnlySpan<byte> collision)
    {
        if (tileWarps is null)
            return false;
        foreach (var row in tileWarps(RoomGroup, Room))
        {
            if (!AdmitsTileArrival(row) || !TileWarpPlacement.Accepts(Position, row.SourceTile,
                    collision[row.SourceTile] != 0, _suppressedWarpTile == row.SourceTile))
                continue;
            BeginTileArrival(row, Position);
            return true;
        }
        return false;
    }

    /// <summary>Start a new preview at an imported doorway rather than replaying the way there.</summary>
    public void StartAtTileArrival(TileWarpPlacement row)
    {
        if (FrameCounter != 0 || Phase != MakuWarpPhase.Walking || !AdmitsTileArrival(row))
            throw new InvalidOperationException("The selected tile arrival is not a valid preview start.");
        BeginTileArrival(row, default);
    }

    private bool AdmitsTileArrival(TileWarpPlacement row) => row.DestinationGroup == 4
        ? road?.ContainsKey(row.DestinationRoom) == true
        : row.DestinationGroup == (IsPast ? 1 : 0) && row.DestinationRoom == TreeRoom && tree is not null;

    private void BeginTileArrival(TileWarpPlacement row, WalkingPosition from)
        => BeginWarp(new(row.DestinationRoom, (byte)(row.ArrivalFacing << 3), row.LandAt(from),
            Instant: true, WalkIn: false, SuppressTile: row.DestinationTile));

    private void ClearWarpSuppression()
    {
        if (_suppressedWarpTile is { } tile && RoomTerrain.TileAt(Position, yOffset: 4) != tile)
            _suppressedWarpTile = null;
    }

    private void UpdatePathView()
    {
        Camera = FollowPathCamera();
        ClearWarpSuppression();
    }

    /// <summary>Continue the chamber textbox without giving movement another gameplay sample.</summary>
    public void TickSideText(bool confirm, bool directionPressed)
    {
        if (InSideRoom && SideReward?.Text.IsOpen == true)
        {
            FrameCounter++;
            TickSideRoom(DPad.None, confirm, directionPressed);
        }
    }

    private void TickSideRoom(DPad input, bool confirm, bool directionPressed)
    {
        var reward = sidePassage!.Reward;
        if (Descending)
        {
            Angle = 0xff;
            if (++_descent == 3)
            {
                _descent = 0;
                InSideRoom = true;
                reward.Walk.Reload();
                SyncSideRoom();
            }
            return;
        }

        if (_sideExit.Active)
        {
            if (_sideExit.Advance() is { } landing)
            {
                InSideRoom = false;
                ReturnedFromSideRoom++;
                Position = landing.Position;
                _vramOriginY = 0;
                Facing = landing.Facing;
                Angle = 0xff;
                Camera = RoomCamera.CenterAt(Position, RoomLayout.LargePixelWidth, RoomLayout.LargePixelHeight);
                EnteredShutter = null;
                KeyDoors = null;
                ResetFloor(new RoomTileState(road![Room]));
                _suppressStair = true;
                Respawn = Position;
            }
            else
                Position = _sideExit.Position;
            return;
        }
        var wasOpen = reward.Text.IsOpen;
        reward.Tick(input, confirm, directionPressed, FrameCounter);
        if (!wasOpen && !reward.Text.IsOpen)
            _sideExit.Observe(reward.Walk.Movement, sidePassage.Link);
        SyncSideRoom();
    }

    private void SyncSideRoom()
    {
        var chamber = sidePassage!.Reward.Walk;
        Position = _sideExit.Active ? _sideExit.Position : chamber.Position;
        Camera = chamber.Camera;
        Facing = _sideExit.Active ? (byte)0 : (byte)chamber.Movement.Facing;
        Angle = _sideExit.Active ? (byte)0 : chamber.Angle;
        AdjacentWalls = 0;
    }

    private RoomCamera FollowPathCamera() => Camera.Follow(Position, RoomLayout.LargePixelWidth, RoomLayout.LargePixelHeight);

    private void BeginScroll(byte destination, ScreenEdge direction, RoomCollision collision)
    {
        var landing = DungeonScroll.AtTick(Position, DungeonScroll.DurationFor(direction), direction);
        var tiles = new RoomTileState(collision);
        var gates = enemyShutters?.TryGetValue(destination, out var placements) == true
            ? new EnemyGateShutters(tiles, placements, direction, landing.Position) : null;
        var locks = _unlocks is not null && keyDoors?.TryGetValue(destination, out var locked) == true
            ? new SmallKeyDoors(tiles, destination, dungeonIndex, locked, _unlocks, Keys) : null;
        EntryShutterPlacement? entered = null;
        if (entryShutters?.TryGetValue(destination, out var entries) == true)
            foreach (var entry in entries)
            {
                if (!EntryShutterPlacement.Matches(entry.Tile, entry.Edge, direction, landing.Position))
                    continue;
                tiles.Replace(entry.Tile, entry.Open, 0);
                if (gates is null)
                    entered = entry;
                break;
            }
        if (!GroundWalking.IsOrdinaryGround(landing.Position, tiles.Collisions))
            return;

        ScrollingShutters = gates;
        ScrollingKeyDoors = locks;
        ScrollingEntryShutter = entered;
        _scrollTiles = tiles;

        _scrollStart = Position;
        _scrollDirection = direction;
        _scrollDestination = destination;
        _scrollTick = 0;
        Phase = MakuWarpPhase.Scrolling;
    }

    private void AdvanceScroll()
    {
        var frame = DungeonScroll.AtTick(_scrollStart, ++_scrollTick, _scrollDirection, _vramOriginY);
        Position = frame.Position;
        Camera = frame.Camera;
        if (!frame.IsComplete)
            return;

        _vramOriginY = frame.VramOriginY;
        Room = _scrollDestination;
        Shutter = shutters?.TryGetValue(Room, out var setup) == true
            ? new BlockShutter(walking, road![Room], setup.Terrain, Position, Facing, setup.Rule) : null;
        EnemyShutters = ScrollingShutters;
        ScrollingShutters = null;
        KeyDoors = ScrollingKeyDoors;
        ScrollingKeyDoors = null;
        EnteredShutter = ScrollingEntryShutter;
        ScrollingEntryShutter = null;
        var tileState = _scrollTiles!;
        _scrollTiles = null;
        ResetFloor(tileState);
        RestoreTileSequence();
        AdmitEnemies();
        Respawn = Position;
        Phase = MakuWarpPhase.Walking;
        CompletedScrolls++;
    }

    private void ResetFloor(RoomTileState tileState)
    {
        _visitTiles = tileState;
        FloorBlocks = Shutter is null && floorBlocks?.TryGetValue(Room, out var blocks) == true
            ? new PushBlockGround(walking, tileState, Room, Position, Facing, blocks.Rules, blocks.Terrain, Vitality) : null;
        _blockGatePlacement = FloorBlocks is not null ? blockGates?.Invoke(Room) : null;
        _blockGate = _blockGatePlacement is { } gate ? new PushBlockTrigger(gate.ReleaseThreshold) : null;
        FloorSwitch = null;
        FloorReveal = null;
        StairReveal = null;
        TriggerShutters = null;
        if (stairPuzzles?.Invoke(Room) is { } stairPuzzle)
        {
            FloorSwitch = new PressureSwitch(tileState, stairPuzzle.Switch);
            StairReveal = new BlockStairReveal(tileState, stairPuzzle.Stairs, _solvedStairs.Contains(Room));
            TriggerShutters = new TriggerShutters(tileState, stairPuzzle.Shutters);
        }
        if (pressureReveals?.TryGetValue(Room, out var pressure) == true)
        {
            FloorSwitch = new PressureSwitch(tileState, pressure.Switch);
            FloorReveal = new TriggeredTileReveal(tileState, pressure.Reveal);
        }
        RoomTreasure = groundTreasures?.Invoke(RoomGroup, Room) is { Kind: 0x2b, Subtype: 0 } pickup
            ? new GroundTreasure(pickup.Position,
                _gatheredTreasures.Contains((RoomGroup, Room)) ? GroundTreasure.ItemObtained : (byte)0, () => HeartPieces++)
            : null;
        Chest = null;
        if (chests?.Invoke(RoomGroup, Room) is { CanAwardDungeonKey: true } placement)
        {
            Chest = new TreasureChest(tileState, placement, _ => Keys.Grant(dungeonIndex));
            if (_openedChests.Contains((RoomGroup, Room)))
            {
                Chest.RestoreOpenTile();
                FloorReveal = null;
            }
        }
    }

    private void AdmitEnemies()
    {
        var placements = positionedEnemies?.Invoke(Room).ToArray() ?? [];
        var defeated = _rememberedEnemies.Enter(Room);
        var fixedActors = placements.Select((placement, index) => (Placement: placement, Slot: index + 1))
            .Where(actor => actor.Slot > 7 || (defeated & (1 << actor.Slot)) == 0).ToArray();
        Stalfos = actorMotion is null ? [] : fixedActors.Where(actor => actor.Placement is { Enemy: 0x31, Subtype: 0 })
            .Select(actor => new Stalfos(actor.Placement, actorMotion, (byte)actor.Slot)).ToArray();
        PendingActors = fixedActors.Where(actor => !Stalfos.Any(stalfos => stalfos.Placement == actor.Placement))
            .Select(actor => actor.Placement).ToArray();
        FlyingEnemies = null;
        Gels = [];
        Restrictions = LinkRestrictions.None;
        if (actorMotion is null || randomEnemies?.TryGetValue(Room, out var rule) != true)
            return;

        if (rule is { Enemy: 0x32, Subtype: 0 })
            FlyingEnemies = new KeeseFlock(actorMotion, road![Room], _enemyRandom, _scrollDirection, rule, defeated);
        else if (rule is { Enemy: 0x43, Subtype: 0 } && canSpawnOnTile is not null)
        {
            var positions = new RandomEnemyPlacement(_enemyRandom).PlaceGroupWithSlots(rule, _scrollDirection, large: true,
                tile => canSpawnOnTile(Room, tile), defeated);
            Gels = positions.Select(spawn => new Gel(spawn.Position, actorMotion, spawn.Slot)).ToArray();
        }
    }

    private void BeginWarp(Warp warp)
    {
        Chest = null;
        RoomTreasure = null;
        Stalfos = [];
        Archers = [];
        BattleDialogue = null;
        _battleVictoryText = null;
        Aftermath = null;
        _scenePath = null;
        _scriptedPath = null;
        SceneControlLocked = false;
        Departure = null;
        Opening = null;
        _projectiles.Clear();
        _screenShake.Clear();
        PendingActors = [];
        _blockGate = null;
        _blockGatePlacement = null;
        KeyDoors = null;
        EnteredShutter = null;
        if (TileSequence is null)
            _visitTiles = null;
        _warp = warp;
        _warpTick = -1;
        Phase = MakuWarpPhase.Leaving;
        OnStairs = false;
    }

    private void AdvanceWarp()
    {
        if (!_warp.Instant || Phase == MakuWarpPhase.Entering || _warp.WalkIn)
        {
            Angle = _warp.Angle;
            Facing = (byte)(Angle >> 3);
        }
        if (Phase == MakuWarpPhase.Leaving)
        {
            _warpTick++;
            if (_warp.Instant || _warpTick >= ExitFrames)
            {
                Phase = MakuWarpPhase.Entering;
                _warpTick = -1;
            }
            else if (_warpTick > 0)
                WalkOnePixel();
            return;
        }

        if (_warpTick < 0)
        {
            Room = _warp.Destination;
            Observer = null;
            _visitTiles = null;
            TileSequence = null;
            if (!InDungeon)
                _rememberedEnemies.Clear();
            else
                _rememberedEnemies.Enter(Room);
            _vramOriginY = 0;
            Position = _warp.Entrance;
            Camera = InDungeon ? RoomCamera.CenterAt(Position, RoomLayout.LargePixelWidth, RoomLayout.LargePixelHeight) : default;
            AdjacentWalls = 0;
            _warpTick = 0;
            _suppressedWarpTile = _warp.SuppressTile;
            if (!_warp.WalkIn)
            {
                if (InDungeon && road!.TryGetValue(Room, out var collision))
                {
                    ResetFloor(new RoomTileState(collision));
                    AdmitEnemies();
                }
                RestoreTileSequence();
                CompleteWarp();
            }
            else
                RestoreTileSequence();
            return;
        }
        if (++_warpTick < EntryFrames)
        {
            WalkOnePixel();
            return;
        }

        CompleteWarp();
    }

    private void CompleteWarp()
    {
        Phase = MakuWarpPhase.Walking;
        Respawn = Position;
        CompletedWarps++;
        if (encounterStoryState is { } story)
            TryStartOpening(story, alreadySaved: false);
        if (Room == DungeonEntryRoom)
        {
            DungeonEntries++;
            DungeonCheckpoint = Position;
        }
    }

    private void WalkOnePixel()
        => Position = VerticalWarpWalk.Step(Position, Angle);
}

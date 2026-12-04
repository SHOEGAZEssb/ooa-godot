using Oracle.Core;
using System.Globalization;
using static Oracle.Desktop.LaunchArguments;

namespace Oracle.Desktop;

internal readonly record struct DiagnosticRoomOptions(
    bool ShowcaseSharedReward, bool CheckSharedReward, bool PitStart,
    bool SharedStairFixture, bool CheckLadderStart, bool DirectSideReward,
    bool SharedBracelet, bool SharedMakuRescue, bool SharedAdultTree,
    byte? AdultTreeState, bool OrdinaryTemplePreview);

/// <summary>Parsed room requests and diagnostic settings. Normal room assembly consumes no command-line switches.</summary>
internal sealed class RoomOpeningOptions
{
    internal bool ShowcaseSharedReward { get; private init; }
    internal bool CheckSharedReward { get; private init; }
    internal bool PitStart { get; private init; }
    internal bool SharedStairFixture { get; private init; }
    internal bool CheckLadderStart { get; private init; }
    internal bool DirectSideReward { get; private init; }
    internal bool SharedBracelet { get; private init; }
    internal bool SharedMakuRescue { get; private init; }
    internal bool SharedAdultTree { get; private init; }
    internal byte? AdultTreeState { get; private init; }
    internal bool OrdinaryTemplePreview { get; private init; }
    internal bool CheckRoomWalk { get; private init; }
    internal bool CheckBoundary { get; private init; }
    internal bool PreviewBoundary { get; private init; }
    internal bool Preview { get; private init; }
    internal string? Entry { get; private init; }
    internal string? Logical { get; private init; }
    internal bool WalkLogical { get; private init; }
    internal string? RoomInput { get; private init; }
    internal string? FollowerFixture { get; private init; }
    internal bool Assembled { get; private init; }
    internal int? SpawnFacing { get; private init; }
    internal bool Actors { get; private init; }
    internal bool FixtureOverworldMap { get; private init; }
    internal string? FixtureGale { get; private init; }
    internal bool FixtureDungeonMap { get; private init; }
    internal bool FixtureMystery { get; private init; }
    internal byte StockOfGashaSeeds { get; private init; }
    internal string? FixtureGashaGrowth { get; private init; }
    internal string? FixtureGashaRepeat { get; private init; }
    internal ushort GashaMaturity { get; private init; }
    internal int Plot { get; private init; }
    internal byte Kills { get; private init; }
    internal bool FixtureEmber { get; private init; }
    internal bool FixtureRangedEmber { get; private init; }
    internal int RangedEmberCount { get; private init; }
    internal byte[]? FixtureTorchReveal { get; private init; }
    internal bool FixtureRunningJump { get; private init; }
    internal bool FixturePegasus { get; private init; }
    internal bool FixtureFeather { get; private init; }
    internal bool FixtureDiverTrade { get; private init; }
    internal bool FixtureDiverEssence { get; private init; }
    internal bool FixtureMermaid { get; private init; }
    internal bool FixtureFlippers { get; private init; }
    internal bool FixtureZoraRing { get; private init; }
    internal bool FixtureSwimmersRing { get; private init; }
    internal int? FixtureHeartPieces { get; private init; }
    internal bool ShieldFixture { get; private init; }
    internal (WalkingPosition Position, int Facing)? SeedTreeFixture { get; private init; }
    internal bool FixtureShop { get; private init; }
    internal bool FixtureEquipment { get; private init; }
    internal bool FixtureBoomerang { get; private init; }
    internal bool FixtureBomb { get; private init; }
    internal bool FixtureShovel { get; private init; }
    internal bool FixtureDimitri { get; private init; }
    internal (WalkingPosition Position, int Facing)? MountedStart { get; private init; }
    internal bool FixtureBracelet { get; private init; }
    internal bool ShowcaseEncounterObserver { get; private init; }
    internal bool CheckEncounterRevisit { get; private init; }
    internal bool ShowcaseEncounterRevisit { get; private init; }
    internal bool CheckEncounterContinuous { get; private init; }
    internal bool CheckEncounterOpening { get; private init; }
    internal bool CheckEncounterDelayed { get; private init; }
    internal bool FixtureEncounter { get; private init; }
    internal bool ReplaySideSword { get; private init; }
    internal bool FixtureSword { get; private init; }
    internal bool FixtureKey { get; private init; }
    internal bool FixtureBossKey { get; private init; }
    internal byte? FixtureWarpArrival { get; private init; }
    internal HashSet<byte> StoryFlags { get; private init; } = [];
    internal LayoutAddress RescuedTownFlagRoom { get; private init; }
    internal ushort RoomSeed { get; private init; }
    internal byte? SpawnTile { get; private init; }
    internal bool ReplaySideContact { get; private init; }
    internal string? Physical { get; private init; }
    internal Season RequestedSeason { get; private init; }
    internal bool LayoutSwap { get; private init; }
    internal bool RingEquipmentFixture { get; private init; }
    internal bool RingAppraisalFixture { get; private init; }
    internal bool DuplicateRingFixture { get; private init; }
    internal string? BlockWaterFixture { get; private init; }
    internal byte DefeatedMask { get; private init; }
    internal bool ReplayArrow { get; private init; }
    internal bool ReplayTektite { get; private init; }
    internal bool ReplayOverlap { get; private init; }
    internal bool CheckLayout { get; private init; }
    internal bool RescuedTree { get; private init; }
    internal bool TempleLava { get; private init; }
    internal bool PrintedBackground { get; private init; }
    internal bool ShowProbes { get; private init; }


    private const ushort DefaultRoomSeed = 0x715a;

    internal static RoomOpeningOptions ForSession(PrologueLanding landing) => new()
    {
        Logical = $"{landing.Room.Group:x2}{landing.Room.Index:x2}",
        WalkLogical = true,
        Assembled = true,
        Actors = true,
        RoomSeed = DefaultRoomSeed,
    };

    internal static RoomOpeningOptions Parse(Game game, string[] args, DiagnosticRoomOptions fixtures)
    {
        var (showcaseSharedReward, checkSharedReward, pitStart, sharedStairFixture, checkLadderStart,
            directSideReward, sharedBracelet, sharedMakuRescue, sharedAdultTree, adultTreeState, ordinaryTemplePreview) = fixtures;
        var checkRoomWalk = args.Contains("--check-room-walk");
        var checkBoundary = args.Contains("--check-boundary");
        var previewBoundary = checkBoundary || args.Contains("--boundary-preview");
        var previewWalk = checkRoomWalk || args.Contains("--walk-preview");
        var preview = previewBoundary || previewWalk;
        if (previewBoundary && previewWalk)
            throw new ArgumentException("Choose a walking or boundary preview, not both.");
        if (preview && args.Contains("--check"))
            throw new ArgumentException("Choose a layout check or a walking preview, not both.");

        var entry = Option(args, "--entry=");
        var logical = Option(args, "--logical-room=");
        var walkLogical = args.Contains("--play-room");
        var roomInput = Option(args, "--room-input-replay=");
        if (roomInput is not null && (!walkLogical || logical is null))
            throw new ArgumentException("Use --room-input-replay=PATH with --play-room and --logical-room.");
        var followerFixture = Option(args, "--fixture-follower=");
        if (followerFixture is not null && (!walkLogical || logical is null ||
            followerFixture.Length != 4 || !followerFixture.All(Uri.IsHexDigit)))
            throw new ArgumentException("Use --fixture-follower=YYXX (hex) with --logical-room and --play-room.");
        var assembled = walkLogical || args.Contains("--atlas");
        int? spawnFacing = null;
        if (Option(args, "--spawn-facing=") is { } facingOption)
        {
            if (Option(args, "--spawn-tile=") is null || !int.TryParse(facingOption, out var direction) ||
                direction is < 0 or > 3)
                throw new ArgumentException("Use --spawn-facing=0..3 with an ordinary --spawn-tile.");
            spawnFacing = direction;
        }
        var actors = args.Contains("--room-actors");
        var fixtureOverworldMap = args.Contains("--fixture-overworld-map");
        if (fixtureOverworldMap && !walkLogical)
            throw new ArgumentException("Use --fixture-overworld-map with --play-room.");
        var fixtureGale = Option(args, "--fixture-gale=");
        if (fixtureGale is not null && !walkLogical)
            throw new ArgumentException("Use --fixture-gale=NN[,NN] with --play-room.");
        var fixtureDungeonMap = args.Contains("--fixture-dungeon-map");
        if (fixtureDungeonMap && !walkLogical)
            throw new ArgumentException("Use --fixture-dungeon-map with --play-room.");
        var fixtureMystery = args.Contains("--fixture-mystery");
        if (fixtureMystery && !walkLogical)
            throw new ArgumentException("Use --fixture-mystery with --play-room.");
        var fixtureGashaStock = Option(args, "--fixture-gasha-stock=");
        byte stockOfGashaSeeds = 0;
        if (fixtureGashaStock is not null && (!walkLogical || !byte.TryParse(fixtureGashaStock, out stockOfGashaSeeds) || stockOfGashaSeeds > 99))
            throw new ArgumentException("Use --fixture-gasha-stock=0..99 with --play-room.");
        var fixtureGashaGrowth = Option(args, "--fixture-gasha-growth=");
        var fixtureGashaRepeat = Option(args, "--fixture-gasha-maturity=");
        ushort gashaMaturity = 0;
        if (fixtureGashaRepeat is not null && (fixtureGashaGrowth is null || !ushort.TryParse(fixtureGashaRepeat, out gashaMaturity)))
            throw new ArgumentException("Use --fixture-gasha-maturity=points with --fixture-gasha-growth.");
        var plot = 0;
        byte kills = 0;
        if (fixtureGashaGrowth is not null && (!walkLogical || fixtureGashaGrowth.Split(':') is not [var plotText, var killText] ||
            !int.TryParse(plotText, out plot) || plot is < 0 or >= 16 || !byte.TryParse(killText, out kills)))
            throw new ArgumentException("Use --fixture-gasha-growth=plot:kill-count with --play-room.");
        var fixtureEmber = args.Contains("--fixture-ember");
        var rangedEmberStock = Option(args, "--fixture-ranged-ember=");
        var fixtureRangedEmber = args.Contains("--fixture-ranged-ember") || rangedEmberStock is not null;
        var rangedEmberCount = 2;
        if (rangedEmberStock is not null && (!int.TryParse(rangedEmberStock, out rangedEmberCount) || rangedEmberCount is < 1 or > 99))
            throw new ArgumentException("Use --fixture-ranged-ember=1..99 to set the starting Ember Seed count.");
        if (fixtureRangedEmber && (!walkLogical || fixtureEmber))
            throw new ArgumentException("Use --fixture-ranged-ember with --play-room, without the Satchel fixture.");
        byte[]? fixtureTorchReveal = null;
        if (Option(args, "--fixture-torch-reveal=") is { } torchTiles)
        {
            if (!walkLogical || !actors || logical is null)
                throw new ArgumentException("Use --fixture-torch-reveal=NN[,NN] with --play-room, --logical-room and --room-actors.");
            fixtureTorchReveal = torchTiles.Split(',').Select(tile => Convert.ToByte(tile, 16)).ToArray();
        }
        if (fixtureEmber && !walkLogical)
            throw new ArgumentException("Use --fixture-ember with --play-room.");
        var fixtureRunningJump = args.Contains("--fixture-running-jump");
        if (fixtureRunningJump && !walkLogical)
            throw new ArgumentException("Use --fixture-running-jump with --play-room.");
        var fixturePegasus = args.Contains("--fixture-pegasus");
        if (fixturePegasus && !walkLogical)
            throw new ArgumentException("Use --fixture-pegasus with --play-room.");
        var fixtureSwordFeather = args.Contains("--fixture-sword-feather");
        var fixtureFeather = fixtureSwordFeather || args.Contains("--fixture-feather");
        if (fixtureFeather && !walkLogical)
            throw new ArgumentException("Use --fixture-feather with --play-room.");
        var fixtureDiverTrade = args.Contains("--fixture-diver-trade");
        var fixtureDiverEssence = fixtureDiverTrade || args.Contains("--fixture-diver-essence");
        if (fixtureDiverEssence && (game != Game.Seasons || !walkLogical || !actors))
            throw new ArgumentException("Use --fixture-diver-essence or --fixture-diver-trade in Seasons with --play-room and --room-actors.");
        var fixtureMermaid = args.Contains("--fixture-mermaid-suit");
        var fixtureFlippers = args.Contains("--fixture-flippers") || fixtureMermaid;
        if (fixtureMermaid && game != Game.Ages)
            throw new ArgumentException("The Mermaid Suit is only available in Ages.");
        var fixtureZoraRing = args.Contains("--fixture-zora-ring");
        var fixtureSwimmersRing = args.Contains("--fixture-swimmers-ring");
        if (fixtureFlippers && !walkLogical || (fixtureZoraRing || fixtureSwimmersRing) && !fixtureFlippers ||
            fixtureZoraRing && fixtureSwimmersRing)
            throw new ArgumentException("Use --fixture-flippers with --play-room and at most one swimming ring fixture.");
        int? fixtureHeartPieces = null;
        if (Option(args, "--fixture-heart-pieces=") is { } heartPieceCount)
        {
            if (!walkLogical || !int.TryParse(heartPieceCount, out var count) || count is < 0 or > 3)
                throw new ArgumentException("Use --fixture-heart-pieces=N with --play-room, where N is 0 through 3.");
            fixtureHeartPieces = count;
        }
        var shieldFixture = args.Contains("--fixture-wooden-shield");
        if (Option(args, "--fixture-wooden-shield=") is not null ||
            shieldFixture && (!walkLogical || !actors || Option(args, "--spawn-tile=") is null))
            throw new ArgumentException("Use --fixture-wooden-shield with --play-room, --room-actors, and a walkable --spawn-tile.");
        (WalkingPosition Position, int Facing)? seedTreeFixture = null;
        if (Option(args, "--fixture-seed-tree=") is { } seedTreeStart)
        {
            if (!walkLogical || !actors || !args.Contains("--fixture-sword") || shieldFixture ||
                Option(args, "--spawn-tile=") is not null || seedTreeStart.Length != 4 ||
                !ushort.TryParse(seedTreeStart, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var point) ||
                point >> 8 >= RoomBackground.Width || (point & 255) >= RoomBackground.Height)
                throw new ArgumentException("Use --fixture-seed-tree=XXYY (hex) with --play-room, --room-actors, and --fixture-sword, without a spawn tile.");
            seedTreeFixture = (new((ushort)(point & 0xff00), (ushort)(point << 8)), 0);
        }
        var fixtureShop = args.Contains("--fixture-shop");
        if (fixtureShop && (!walkLogical || Option(args, "--spawn-tile=") is not null))
            throw new ArgumentException("Use --fixture-shop with --play-room and without --spawn-tile.");
        var fixtureEquipment = args.Contains("--fixture-equipment");
        if (fixtureEquipment && !walkLogical)
            throw new ArgumentException("Use --fixture-equipment with --play-room.");
        var fixtureBoomerang = args.Contains("--fixture-boomerang");
        if (fixtureBoomerang && !walkLogical)
            throw new ArgumentException("Use --fixture-boomerang with --play-room.");
        var fixtureBomb = args.Contains("--fixture-bomb");
        if (fixtureBomb && !walkLogical)
            throw new ArgumentException("Use --fixture-bomb with --play-room.");
        var fixtureShovel = args.Contains("--fixture-shovel");
        if (fixtureShovel && !walkLogical)
            throw new ArgumentException("Use --fixture-shovel with --play-room.");
        var fixtureDimitri = args.Contains("--fixture-dimitri");
        (WalkingPosition Position, int Facing)? mountedStart = null;
        if (Option(args, "--fixture-mounted-approach=") is { } mountedOption)
        {
            if (fixtureDimitri || Option(args, "--spawn-tile=") is not null ||
                mountedOption.Length != 4 || !mountedOption.All(Uri.IsHexDigit))
                throw new ArgumentException("Use --fixture-mounted-approach=YYXX (hex), without another companion or spawn fixture.");
            var coordinate = Convert.ToUInt16(mountedOption, 16);
            mountedStart = (new((ushort)(coordinate << 8), (ushort)(coordinate & 0xff00)), 0);
        }
        if ((fixtureDimitri || mountedStart is not null) && (!walkLogical || logical is null || !actors))
            throw new ArgumentException("Companion fixtures require --play-room, --room-actors and --logical-room.");
        var fixtureBracelet = args.Contains("--fixture-bracelet");
        if (fixtureBracelet && !walkLogical)
            throw new ArgumentException("Use --fixture-bracelet with --play-room.");
        var showcaseEncounterObserver = args.Contains("--replay-encounter-observer");
        var checkEncounterRevisit = args.Contains("--check-encounter-revisit") || args.Contains("--replay-encounter-revisit");
        var showcaseEncounterRevisit = args.Contains("--replay-encounter-revisit");
        var checkEncounterContinuous = checkEncounterRevisit || showcaseEncounterObserver || args.Contains("--check-encounter-continuous");
        var checkEncounterOpening = checkEncounterContinuous || args.Contains("--check-encounter-opening");
        var checkEncounterDelayed = args.Contains("--check-encounter-opening-delayed");
        var fixtureEncounter = args.Contains("--fixture-encounter") || checkEncounterOpening || checkEncounterDelayed;
        if (fixtureEncounter && !actors)
            throw new ArgumentException("Use --fixture-encounter with --room-actors.");
        var replaySideSword = args.Contains("--replay-room-side-sword");
        var fixtureSword = replaySideSword || checkEncounterContinuous || fixtureSwordFeather || args.Contains("--fixture-sword");
        if (new[] { fixtureBracelet, fixtureSword, fixtureEmber, fixtureRangedEmber, fixtureShovel, fixtureBomb, fixtureFeather, fixturePegasus, fixtureRunningJump, fixtureBoomerang, fixtureEquipment, shieldFixture, fixtureMystery }.Count(enabled => enabled) > (fixtureSwordFeather ? 2 : 1))
            throw new ArgumentException("Choose only one equipment fixture.");
        var fixtureKey = args.Contains("--fixture-key");
        var fixtureBossKey = args.Contains("--fixture-boss-key");
        if ((fixtureKey || fixtureBossKey) && !walkLogical)
            throw new ArgumentException("Use key fixtures with --play-room.");
        if (fixtureSword && !actors)
            throw new ArgumentException("Use --fixture-sword with --room-actors.");
        if (actors && !walkLogical)
            throw new ArgumentException("Use --room-actors with --play-room.");
        byte? fixtureWarpArrival = null;
        if (Option(args, "--fixture-warp-arrival=") is { } arrivalIndex)
        {
            if (!actors || Option(args, "--spawn-tile=") is not null || arrivalIndex.Length != 2 ||
                !byte.TryParse(arrivalIndex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var index))
                throw new ArgumentException("Use --fixture-warp-arrival=II (hex) with --room-actors, without --spawn-tile.");
            fixtureWarpArrival = index;
        }
        var storyFlags = new HashSet<byte>();
        if (Option(args, "--fixture-story-flags=") is { } flags)
        {
            if (!walkLogical)
                throw new ArgumentException("Use --fixture-story-flags=NN[,NN] with --play-room.");
            foreach (var flag in flags.Split(','))
                if (flag.Length != 2 || !byte.TryParse(flag, NumberStyles.AllowHexSpecifier,
                        CultureInfo.InvariantCulture, out byte value) || value == 0)
                    throw new ArgumentException("Fixture story flags are two hexadecimal digits each, separated by commas.");
                else
                    storyFlags.Add(value);
        }
        if (sharedAdultTree)
            storyFlags.Add(0x12);
        var rescuedTownFlagRoom = new LayoutAddress(1, 0x48);
        ushort roomSeed = checkEncounterContinuous ? (ushort)0x4f3a : DefaultRoomSeed;
        if (Option(args, "--fixture-actor-seed=") is { } actorSeed)
        {
            if (!actors || !ushort.TryParse(actorSeed, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out roomSeed))
                throw new ArgumentException("Use --fixture-actor-seed=XXXX (hex) with --room-actors.");
        }
        if (Option(args, "--fixture-drop-seed=") is { } seed)
        {
            if ((!fixtureSword && fixtureWarpArrival is null) || !ushort.TryParse(seed, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out roomSeed))
                throw new ArgumentException("Use --fixture-drop-seed=XXXX (hex) with a sword or warp-arrival fixture.");
        }
        byte? spawnTile = null;
        if (Option(args, "--spawn-tile=") is { } tile)
        {
            if (!walkLogical || tile.Length != 2 || !byte.TryParse(tile, NumberStyles.AllowHexSpecifier,
                    CultureInfo.InvariantCulture, out var value))
                throw new ArgumentException("Use --spawn-tile=YX (hex) with --play-room.");
            spawnTile = value;
        }
        var replaySideContact = args.Contains("--replay-room-side-contact");
        if (replaySideContact || replaySideSword)
        {
            if (!actors || game != Game.Ages || logical is null || ParseAddress(logical) != SideContactReplay.Room ||
                fixtureWarpArrival is not null || spawnTile is not null || Option(args, "--fixture-drop-seed=") is not null)
                throw new ArgumentException("The side-view combat replay requires the Ages $0525 room and its ordinary actors.");
            (spawnTile, roomSeed) = (SideContactReplay.SpawnTile, SideContactReplay.Seed);
        }
        if (assembled && logical is null)
            throw new ArgumentException("A tileset atlas or playable room requires --logical-room.");
        var physical = Option(args, "--room=");
        if ((entry is not null ? 1 : 0) + (logical is not null ? 1 : 0) + (physical is not null ? 1 : 0) > 1)
            throw new ArgumentException("Choose only one of --entry, --logical-room, or --room.");
        var requestedSeason = logical is not null || entry == "temple" ? ParsedSeason(Option(args, "--season=")) : Season.Spring;
        var layoutSwap = args.Contains("--layout-swap");
        var ringEquipmentFixture = args.Contains("--fixture-ring-equipment");
        var ringAppraisalFixture = args.Contains("--fixture-ring-appraisal");
        var duplicateRingFixture = args.Contains("--fixture-duplicate-ring");
        var blockWaterFixture = Option(args, "--fixture-block-water=");
        var defeatedMask = actors && Option(args, "--fixture-defeated=") is { } mask ? Convert.ToByte(mask, 16) : (byte)0;
        var replayArrow = args.Contains("--replay-room-arrow");
        var replayTektite = args.Contains("--replay-tektite-leap");
        var replayOverlap = args.Contains("--replay-room-part-overlap");
        var checkLayout = args.Contains("--check");
        var rescuedTree = args.Contains("--rescued");
        var templeLava = args.Contains("--lava");
        var printedBackground = args.Contains("--background");
        var showProbes = args.Contains("--show-probes");

        return new()
        {
            ShowcaseSharedReward = showcaseSharedReward,
            CheckSharedReward = checkSharedReward,
            PitStart = pitStart,
            SharedStairFixture = sharedStairFixture,
            CheckLadderStart = checkLadderStart,
            DirectSideReward = directSideReward,
            SharedBracelet = sharedBracelet,
            SharedMakuRescue = sharedMakuRescue,
            SharedAdultTree = sharedAdultTree,
            AdultTreeState = adultTreeState,
            OrdinaryTemplePreview = ordinaryTemplePreview,
            CheckRoomWalk = checkRoomWalk,
            CheckBoundary = checkBoundary,
            PreviewBoundary = previewBoundary,
            Preview = preview,
            Entry = entry,
            Logical = logical,
            WalkLogical = walkLogical,
            RoomInput = roomInput,
            FollowerFixture = followerFixture,
            Assembled = assembled,
            SpawnFacing = spawnFacing,
            Actors = actors,
            FixtureOverworldMap = fixtureOverworldMap,
            FixtureGale = fixtureGale,
            FixtureDungeonMap = fixtureDungeonMap,
            FixtureMystery = fixtureMystery,
            StockOfGashaSeeds = stockOfGashaSeeds,
            FixtureGashaGrowth = fixtureGashaGrowth,
            FixtureGashaRepeat = fixtureGashaRepeat,
            GashaMaturity = gashaMaturity,
            Plot = plot,
            Kills = kills,
            FixtureEmber = fixtureEmber,
            FixtureRangedEmber = fixtureRangedEmber,
            RangedEmberCount = rangedEmberCount,
            FixtureTorchReveal = fixtureTorchReveal,
            FixtureRunningJump = fixtureRunningJump,
            FixturePegasus = fixturePegasus,
            FixtureFeather = fixtureFeather,
            FixtureDiverTrade = fixtureDiverTrade,
            FixtureDiverEssence = fixtureDiverEssence,
            FixtureMermaid = fixtureMermaid,
            FixtureFlippers = fixtureFlippers,
            FixtureZoraRing = fixtureZoraRing,
            FixtureSwimmersRing = fixtureSwimmersRing,
            FixtureHeartPieces = fixtureHeartPieces,
            ShieldFixture = shieldFixture,
            SeedTreeFixture = seedTreeFixture,
            FixtureShop = fixtureShop,
            FixtureEquipment = fixtureEquipment,
            FixtureBoomerang = fixtureBoomerang,
            FixtureBomb = fixtureBomb,
            FixtureShovel = fixtureShovel,
            FixtureDimitri = fixtureDimitri,
            MountedStart = mountedStart,
            FixtureBracelet = fixtureBracelet,
            ShowcaseEncounterObserver = showcaseEncounterObserver,
            CheckEncounterRevisit = checkEncounterRevisit,
            ShowcaseEncounterRevisit = showcaseEncounterRevisit,
            CheckEncounterContinuous = checkEncounterContinuous,
            CheckEncounterOpening = checkEncounterOpening,
            CheckEncounterDelayed = checkEncounterDelayed,
            FixtureEncounter = fixtureEncounter,
            ReplaySideSword = replaySideSword,
            FixtureSword = fixtureSword,
            FixtureKey = fixtureKey,
            FixtureBossKey = fixtureBossKey,
            FixtureWarpArrival = fixtureWarpArrival,
            StoryFlags = storyFlags,
            RescuedTownFlagRoom = rescuedTownFlagRoom,
            RoomSeed = roomSeed,
            SpawnTile = spawnTile,
            ReplaySideContact = replaySideContact,
            Physical = physical,
            RequestedSeason = requestedSeason,
            LayoutSwap = layoutSwap,
            RingEquipmentFixture = ringEquipmentFixture,
            RingAppraisalFixture = ringAppraisalFixture,
            DuplicateRingFixture = duplicateRingFixture,
            BlockWaterFixture = blockWaterFixture,
            DefeatedMask = defeatedMask,
            ReplayArrow = replayArrow,
            ReplayTektite = replayTektite,
            ReplayOverlap = replayOverlap,
            CheckLayout = checkLayout,
            RescuedTree = rescuedTree,
            TempleLava = templeLava,
            PrintedBackground = printedBackground,
            ShowProbes = showProbes,
        };
    }

    private static LayoutAddress ParseAddress(string value)
    {
        if (value.Length != 4 || !ushort.TryParse(value, NumberStyles.AllowHexSpecifier,
                CultureInfo.InvariantCulture, out var id))
            throw new ArgumentException("Expected a four-digit hexadecimal room address, GGII.");
        return new((byte)(id >> 8), (byte)id);
    }

    private static Season ParsedSeason(string? name) => name switch
    {
        null or "spring" => Season.Spring,
        "summer" => Season.Summer,
        "autumn" => Season.Autumn,
        "winter" => Season.Winter,
        _ => throw new ArgumentException($"Unsupported season: {name}."),
    };
}

using Oracle.Core;
using System.Security.Cryptography;

var flags = args.Skip(1).ToHashSet(StringComparer.Ordinal);
if (args.Length == 0 || flags.Any(flag => flag is not ("--entrances" or "--backgrounds" or "--walking" or "--room-walking" or "--boundaries" or "--temple-crossing" or "--link-walk" or "--temple-pit" or "--temple-stairs" or "--temple-enemy" or "--link-swing" or "--sword-spin" or "--spin-terrain" or "--repeatable-statues" or "--statue-spin-puzzle" or "--block-water" or "--equipped-chest" or "--companion-riding" or "--mounted-warps" or "--gameplay-audio" or "--textbox-audio" or "--maku-crossing" or "--maku-path" or "--maku-bracelet" or "--maku-road" or "--maku-rupee" or "--maku-push" or "--stalfos" or "--random-stalfos" or "--logical-chest" or "--logical-doorway" or "--logical-dungeon-scroll" or "--logical-key-door" or "--fixed-keese" or "--room-objects" or "--chest-catalog" or "--warp-catalog" or "--dungeon-scripts" or "--room-admission" or "--tileset-atlas" or "--bulk-atlas" or "--logical-scroll" or "--logical-contact" or "--moldorm" or "--breakable-switches" or "--dungeon-treasure" or "--boss-key-doors" or "--dungeon-spinners" or "--ember-torches" or "--torch-rewards" or "--ranged-ember" or "--bracelet-pots" or "--shovel" or "--oracle-bomb" or "--cracked-passages" or "--ages-water-depth" or "--flipper-strokes" or "--flipper-diving" or "--flippers" or "--flipper-acquisition" or "--roc-feather" or "--pegasus" or "--running-jump" or "--boomerang" or "--heart-pieces" or "--crystal-switches" or "--minecarts" or "--rail-doors" or "--equipment-menu" or "--lava-fall" or "--shop-purchase" or "--ground-octoroks" or "--wooden-shield" or "--ember-tree" or "--room-signs" or "--owl-hints" or "--dungeon-map" or "--overworld-map" or "--gale-travel" or "--ice-movement" or "--conveyors" or "--blade-traps" or "--floor-spikes" or "--cracked-floor" or "--spiked-beetles" or "--pols-voice" or "--pols-room-clear" or "--gasha-chests" or "--ring-equipment" or "--ring-appraisal" or "--gasha-planting" or "--startup-attract" or "--game-selector" or "--file-selection" or "--prologue" or "--save-menu" or "--progress-slot" or "--opening-story" or "--grass-cover" or "--named-dialogue")))
{
    Console.Error.WriteLine("Usage: Oracle.Checks <generated-pack-directory> [--entrances] [--backgrounds] [--walking] [--room-walking] [--boundaries] [--temple-crossing] [--link-walk] [--temple-pit] [--temple-stairs] [--temple-enemy] [--link-swing] [--sword-spin] [--spin-terrain] [--repeatable-statues] [--statue-spin-puzzle] [--block-water] [--equipped-chest] [--companion-riding] [--mounted-warps] [--gameplay-audio] [--textbox-audio] [--maku-crossing] [--maku-path] [--maku-bracelet] [--maku-road] [--maku-rupee] [--maku-push] [--stalfos] [--random-stalfos] [--logical-chest] [--logical-doorway] [--logical-dungeon-scroll] [--logical-key-door] [--fixed-keese] [--room-objects] [--chest-catalog] [--warp-catalog] [--dungeon-scripts] [--room-admission] [--tileset-atlas] [--bulk-atlas] [--logical-scroll] [--logical-contact] [--moldorm] [--breakable-switches] [--dungeon-treasure] [--boss-key-doors] [--dungeon-spinners] [--ember-torches] [--torch-rewards] [--ranged-ember] [--bracelet-pots] [--shovel] [--oracle-bomb] [--cracked-passages] [--ages-water-depth] [--flipper-strokes] [--flipper-diving] [--flippers] [--flipper-acquisition] [--roc-feather] [--pegasus] [--running-jump] [--boomerang] [--heart-pieces] [--crystal-switches] [--minecarts] [--rail-doors] [--equipment-menu] [--lava-fall] [--shop-purchase] [--ground-octoroks] [--wooden-shield] [--ember-tree] [--room-signs] [--owl-hints] [--dungeon-map] [--overworld-map] [--gale-travel] [--ice-movement] [--conveyors] [--blade-traps] [--floor-spikes] [--cracked-floor] [--spiked-beetles] [--pols-voice] [--pols-room-clear] [--gasha-chests] [--ring-equipment] [--ring-appraisal] [--gasha-planting] [--startup-attract] [--game-selector] [--file-selection] [--prologue] [--save-menu] [--progress-slot] [--opening-story] [--grass-cover] [--named-dialogue]");
    return 2;
}

var ages = File.ReadAllBytes(Path.Combine(args[0], "ages.orly"));
var seasons = File.ReadAllBytes(Path.Combine(args[0], "seasons.orly"));
var checks = new List<(string Name, Action Run)>
{
    ("Ages physical layout inventory matches the clean US reference", () =>
        CheckPack(ages, Game.Ages, 1536, "6f3c43b6e18bc01e488f69672d77d8b844c89dabe24f8ef63d9c94c89bab4444")),
    ("Seasons physical layout inventory matches the pinned US build", () =>
        CheckPack(seasons, Game.Seasons, 1792, "2f5f98d37d1ab570b6ff5f520c2da21184715159a2323dbe5abbec8a1dd6d5c0")),
    ("Group four is small in Seasons and large in Ages", () =>
    {
        Equal(16, Parse(ages, Game.Ages).Get(new(4, 0)).Stride);
        Equal(10, Parse(seasons, Game.Seasons).Get(new(4, 0)).Stride);
    }),
    ("Ages aliases preserve layout bytes", () =>
    {
        var pack = Parse(ages, Game.Ages);
        var original = pack.Get(new(4, 0));
        var alias = pack.Get(new(4, 0x0e));
        for (var y = 0; y < original.Height; y++)
        for (var x = 0; x < original.Width; x++)
            Equal(original.TileAt(x, y), alias.TileAt(x, y));
    }),
    ("Padded column is not playable and next row uses storage stride", () =>
    {
        var input = new byte[176];
        input[15] = 18;
        input[16] = 29;
        var layout = new RoomLayout(large: true, input);
        input[16] = 0;
        Equal((byte)29, layout.TileAt(0, 1));
        Reject<ArgumentOutOfRangeException>(() => layout.TileAt(15, 0));
        Reject<ArgumentOutOfRangeException>(() => layout.TileAt(0, 11));
    }),
    ("Layout pack rejects wrong identity, version, truncation, and appended bytes", () =>
    {
        Reject<InvalidDataException>(() => Parse(ages, Game.Seasons));
        var wrongVersion = (byte[])ages.Clone();
        wrongVersion[4]++;
        Reject<InvalidDataException>(() => Parse(wrongVersion, Game.Ages));
        Reject<InvalidDataException>(() => Parse(ages[..4], Game.Ages));
        Reject<InvalidDataException>(() => Parse(ages[..^1], Game.Ages));
        Reject<InvalidDataException>(() => Parse([.. ages, 0], Game.Ages));
        Reject<ArgumentOutOfRangeException>(() => Parse(ages, Game.Ages).Get(new(6, 0)));
    }),
};

if (flags.Contains("--maku-push"))
{
    checks.Add(("The original Maku Road pushblock controls its stairs at the native ticks", () => MakuPushChecks.Verify(args[0])));
    checks.Add(("Shared floor art matches the native block, reveal puff and stair pixels", () => FloorPartArtworkChecks.Verify(args[0])));
    checks.Add(("Native trigger shutters share entry clearance, checkpoint and button state", () => TriggerShutterChecks.Verify(args[0])));
    checks.Add(("Native hold-down buttons match player, airborne and object occupancy", () => HoldDownButtonChecks.Verify(args[0])));
    checks.Add(("Ages and Seasons share the native shutter activation timing", () => CrossGameShutterChecks.Verify(args[0])));
    checks.Add(("One pushblock engine matches the separate northbound block in Ages $0408", () => MakuPushChecks.VerifyNorth(args[0])));
    checks.Add(("The shared room matches native stairs, pickup, dialogue and return", () => LogicalStairScriptChecks.Verify(args[0])));
    checks.Add(("The connected Maku Road stairs, reward, textbox and return match the original", () => MakuRewardRouteChecks.Verify(args[0])));
}

if (flags.Contains("--maku-rupee"))
{
    checks.Add(("The Ages 30-Rupee room script, pickup, flag, and text match the original", () => MakuRupeeChecks.Verify(args[0])));
    checks.Add(("Shared side-view walking, ladders and falling match 745 original updates", () => MakuRupeeChecks.VerifyLadders(args[0])));
}

if (flags.Contains("--logical-key-door"))
    checks.Add(("Logical key doors match native pressure, unlock, scroll and return", () => LogicalKeyDoorChecks.Verify(args[0])));
if (flags.Contains("--logical-dungeon-scroll"))
    checks.Add(("Imported dungeon floors match 200 native horizontal and vertical scroll updates", () => LogicalDungeonScrollChecks.Verify(args[0])));
if (flags.Contains("--logical-doorway"))
    checks.Add(("Moonlit Grotto admits all thirty room assets and its native title", () => GrottoCoverageChecks.Verify(args[0])));

if (flags.Contains("--logical-doorway"))
{
    checks.Add(("Imported doorways match native Ages and Seasons round-trip traces", () => LogicalDoorwayChecks.Verify(args[0])));
    checks.Add(("Ordinary rooms follow native explicit tile warps in both directions", () => LogicalTileWarpChecks.Verify(args[0])));
    checks.Add(("Static side-view stairs match the original round trip from room data", () => StaticSideStairChecks.Verify(args[0])));
    checks.Add(("Native warp landings and offscreen entries place the original enemy slots", () => WarpEnemyPlacementChecks.Verify(args[0])));
    checks.Add(("Side-view contact and recoil match the original ladder and fall", () => SideKeeseContactChecks.Verify(args[0])));
    checks.Add(("Side-view sword taps share original standing and ladder hits", () => SideKeeseSwordChecks.Verify(args[0])));
}
if (flags.Contains("--logical-chest"))
    checks.Add(("Native dungeon map chest opens, awards after 16 updates, and unlocks after text", () => LogicalChestChecks.Verify(args[0])));
if (flags.Contains("--random-stalfos"))
    checks.Add(("Shared Stalfos placement, 288 updates, and chest-clear timing match Seasons", () => RandomStalfosChecks.Verify(args[0])));
if (flags.Contains("--stalfos"))
{
    checks.Add(("Native Stalfos share grounded walking and Link contact recoil", () => StalfosChecks.Verify(args[0])));
    checks.Add(("Native fixed enemies hold the shared block until their defeat effects finish", () => LogicalCombatBlockChecks.Verify(args[0])));
    checks.Add(("Fixed ground treasure keeps its collected flag across room reload", () => GroundTreasureChecks.Verify(args[0])));
}

if (flags.Contains("--maku-road"))
{
    checks.Add(("Event scripts wait, yield to text and isolate instance state", SceneScriptChecks.Verify));
    checks.Add(("Shared encounter programs isolate visits and hand off after text and flags", EncounterSceneVisitChecks.Verify));
    checks.Add(("The original past Maku Tree background and reciprocal stair records match", () => MakuRoadChecks.VerifyPastTree(args[0])));
    checks.Add(("Saved Sprout sprite, talk aperture and native textbox match", () => NpcDialogueChecks.VerifySavedSprout(args[0])));
    checks.Add(("Saved NPC enters and speaks through the generic room engine", () => LogicalNpcDialogueChecks.Verify(args[0])));
    checks.Add(("The southern gate matches native tile timing and completed-state reload", () => MakuRoadChecks.VerifySouthGate(args[0])));
    checks.Add(("The generic room runs and restores the original tile sequence and shake", () => RoomTileSequenceChecks.Verify(args[0])));
    checks.Add(("Native Masked Moblins match both patrol seeds and body contact", () => CardinalArcherChecks.Verify(args[0])));
    checks.Add(("All six Maku Road scrolls and detours match the original full northbound route", () => MakuRoadChecks.Verify(args[0])));
    checks.Add(("Lynna Village uses the shared Maku Road doorway and title engine", () => PastMakuDoorChecks.Verify(args[0])));
    checks.Add(("The original stair arrival admits rescue and waits for live input", () => PastMakuDoorChecks.VerifyRescueArrival(args[0])));
    checks.Add(("Original room data drives the all-direction east-route block", () => PastMakuDoorChecks.VerifyEastBlock(args[0])));
    checks.Add(("Horizontal dungeon scroll matches 56 original camera and Link updates", PastMakuDoorChecks.VerifyEastScroll));
    checks.Add(("The past floor map drives both original 44-tick interior scrolls", () => PastMakuDoorChecks.VerifyInterior(args[0])));
    checks.Add(("The shared block trigger and north shutter match the original 250 updates", () => MakuShutterChecks.Verify(args[0])));
    checks.Add(("The shared enemy shutters match the original entry, close and reopening", () => EnemyShutterChecks.Verify(args[0])));
    checks.Add(("Native north chamber imports its fixed enemy positions and south shutter entrance", () => NorthChamberChecks.Verify(args[0])));
    checks.Add(("Room defeat memory preserves slots and evicts old rooms in native order", RoomEnemyMemoryChecks.Verify));
    checks.Add(("The original pressure button, three blocks and chest reveal match native updates", () => PressureRevealChecks.Verify(args[0])));
    checks.Add(("Native chest opening, dungeon key and textbox share their original timing", () => TreasureChestChecks.Verify(args[0])));
    checks.Add(("Native small-key doors spend only the current dungeon key and remember both sides", () => SmallKeyDoorChecks.Verify(args[0])));
    checks.Add(("Native Keese placement and 650 updates share one room RNG", () => KeeseChecks.Verify(args[0])));
    checks.Add(("Native Gel admission and pursuit share room RNG and actor movement", () => GelChecks.Verify(args[0])));
    checks.Add(("Gel body latch, button release and control gates match native traces", () => GelChecks.VerifyAttachment(args[0])));
    checks.Add(("Gel sword defeat shares the Ages sword and enemy smoke timing", () => GelChecks.VerifySword(args[0])));
    checks.Add(("Ages sword, Keese recoil and smoke use shared native action and defeat state", () => KeeseChecks.VerifySword(args[0])));
    checks.Add(("The Maku Road north staircase and both doorways match the original route", () => MakuRoadChecks.Verify(args[0], northDoor: true)));
}

if (flags.Contains("--logical-contact"))
    checks.Add(("Generic rooms match original Keese contact and sword defeat in both games", () => LogicalContactChecks.Verify(args[0])));

if (flags.Contains("--logical-scroll"))
{
    checks.Add(("Catalog-built rooms match the native bidirectional small-room scrolls", () => LogicalRoomScrollChecks.Verify(args[0])));
    checks.Add(("Native opening scrolls preserve camera, control release, and music timing", () => OpeningScrollTimingChecks.Verify(args[0])));
}

if (flags.Contains("--bulk-atlas"))
    checks.Add(("All 10,304 base room variants have their native art and property packs", () => BulkAtlasInventoryChecks.Verify(args[0])));
if (flags.Contains("--tileset-atlas"))
{
    checks.Add(("Breakable metatiles and L1 cuts match both ROMs", () => BreakableTilesChecks.Verify(args[0])));
    checks.Add(("Reusable tileset atlases reproduce native room pixels", () => TilesetAtlasChecks.Verify(args[0])));
    checks.Add(("Native flower and water animation matches 60 first-room frames per game", () => TilesetAnimationChecks.Verify(args[0])));
}

if (flags.Contains("--room-admission"))
    checks.Add(("10,752 room and tileset admissions match the original room loader", () => RoomTilesetChecks.Verify(args[0])));

if (flags.Contains("--dungeon-scripts"))
    checks.Add(("Shared room reward runner matches 600 native script updates", () => DungeonScriptChecks.Verify(args[0])));

if (flags.Contains("--warp-catalog"))
    checks.Add(("28,672 native explicit tile and edge warp lookups match", () => WarpCatalogChecks.Verify(args[0])));

if (flags.Contains("--chest-catalog"))
    checks.Add(("All 4,096 native chest lookups and 239 treasure descriptors match", () => TreasureChestChecks.VerifyCatalog(args[0])));

if (flags.Contains("--pols-room-clear"))
    checks.Add(("Native Pols Voice room clears and the Moonlit Grotto shutter match", () => PolsVoiceChecks.Verify(args[0], clearRoom: true)));
if (flags.Contains("--pols-voice"))
    checks.Add(("Native fixed Pols Voice hop and take bomb damage in both games", () => PolsVoiceChecks.Verify(args[0])));
if (flags.Contains("--spiked-beetles"))
    checks.Add(("Native fixed spiked beetles charge and flip with the wooden shield in both games", () => SpikedBeetleChecks.Verify(args[0])));
if (flags.Contains("--cracked-floor"))
    checks.Add(("Native cracked floors collapse, reset after retreat, and recover in both games", () => CrackedFloorChecks.Verify(args[0])));
if (flags.Contains("--floor-spikes"))
    checks.Add(("Native floor spikes apply damage, recoil, and protection in both games", () => FloorSpikeChecks.Verify(args[0])));
if (flags.Contains("--blade-traps"))
    checks.Add(("Imported blue blade traps match the native movement and contact in both games", () => BladeTrapChecks.Verify(args[0])));
if (flags.Contains("--conveyors"))
    checks.Add(("Native overhead conveyors carry Link while idle and compose with walking in both games", () => ConveyorMotionChecks.Verify(args[0])));
if (flags.Contains("--ice-movement"))
    checks.Add(("Native overhead ice inertia, turning, walls and dry exit match both games", () => IceMovementChecks.Verify(args[0])));
if (flags.Contains("--gale-travel"))
    checks.Add(("Native Satchel Gale Seed drop, tornado lift, and destination selection match both games", () => GaleTravelChecks.Verify(args[0])));
if (flags.Contains("--overworld-map"))
    checks.Add(("Native ordinary overworld visits and cursor wrapping match both games", () => OverworldMapChecks.Verify(args[0])));
if (flags.Contains("--dungeon-map"))
    checks.Add(("Native dungeon map visitation, Map and Compass reveals match both games", () => DungeonMapChecks.Verify(args[0])));
if (flags.Contains("--owl-hints"))
    checks.Add(("Native Mystery Seed flights and owl hint timing match both games", () => OwlHintChecks.Verify(args[0])));
if (flags.Contains("--room-signs"))
    checks.Add(("Native ordinary sign approaches, messages and reopening work in both games", () => RoomSignChecks.Verify(args[0])));
if (flags.Contains("--ember-tree"))
    checks.Add(("Native Ember Seed harvest, capacity, and regrowth match both games", () => EmberTreeChecks.Verify(args[0])));
if (flags.Contains("--wooden-shield"))
    checks.Add(("Native ordinary wooden shield intercept, rebound, and miss match both games", () => GroundOctorokChecks.Verify(args[0], verifyShield: true)));
if (flags.Contains("--ground-octoroks"))
    checks.Add(("Native red Octoroks, walking, stone rebounds and ordinary hits match both games", () => GroundOctorokChecks.Verify(args[0])));
if (flags.Contains("--shop-purchase"))
    checks.Add(("Native ordinary heart refill purchase, decline, and affordability match both games", () => ShopPurchaseChecks.Verify(args[0])));
if (flags.Contains("--lava-fall"))
    checks.Add(("Native lava sinking, damage and recovery match both games", () => LavaFallChecks.Verify(args[0])));
if (flags.Contains("--equipment-menu"))
    checks.Add(("Native ordinary equipment swaps and cursor priority match both ROMs", () => EquipmentMenuChecks.Verify(args[0])));
if (flags.Contains("--rail-doors"))
    checks.Add(("Riding through dungeon rail doors matches both original games", () => RailDoorChecks.Verify(args[0])));
if (flags.Contains("--minecarts"))
    checks.Add(("Native static minecart admission, boarding and rail travel match both ROMs", () => MinecartChecks.Verify(args[0])));
if (flags.Contains("--crystal-switches"))
    checks.Add(("Boomerang hits and linked crystal tiles match both ROMs", () => CrystalSwitchChecks.Verify(args[0])));
if (flags.Contains("--heart-pieces"))
    checks.Add(("Fixed heart pieces and the fourth-piece award match both ROMs", () => HeartPieceProgressionChecks.Verify(args[0])));
if (flags.Contains("--boomerang"))
    checks.Add(("Level 1 boomerang flight, wall rebound and catch match both ROMs", () => BoomerangChecks.Verify(args[0])));
if (flags.Contains("--running-jump"))
    checks.Add(("Pegasus and Roc’s Feather clear wide pits in both ROMs", () => RunningJumpChecks.Verify(args[0])));

if (flags.Contains("--pegasus"))
    checks.Add(("Pegasus Seed speed, consumption and expiry match both ROMs", () => PegasusChecks.Verify(args[0])));

if (flags.Contains("--roc-feather"))
    checks.Add(("Roc’s Feather crosses ordinary pits in both ROMs", () => FeatherChecks.Verify(args[0])));

if (flags.Contains("--ages-water-depth"))
    checks.Add(("Ages deep-water fades, surfacing and movement match the original", () => AgesDepthChecks.Verify(args[0])));
if (flags.Contains("--flipper-strokes"))
    checks.Add(("Native flipper strokes and Swimmer’s Ring match both ROMs", () => FlipperChecks.Verify(args[0], strokes: true)));
if (flags.Contains("--flipper-diving"))
    checks.Add(("Native flipper dives match both ROMs", () => FlipperChecks.Verify(args[0], diving: true)));
if (flags.Contains("--flippers"))
    checks.Add(("Flipper shore and inertia traces match both ROMs", () => FlipperChecks.Verify(args[0])));

if (flags.Contains("--cracked-passages"))
    checks.Add(("Cracked passages open and stay open in both games", () => CrackedPassageChecks.Verify(args[0])));

if (flags.Contains("--oracle-bomb"))
    checks.Add(("Oracle bomb drop and terrain updates match both ROMs", () => OracleBombChecks.Verify(args[0])));

if (flags.Contains("--shovel"))
    checks.Add(("Shovel timing, replacement tiles, and repeat digging match both ROMs", () => ShovelChecks.Verify(args[0])));

if (flags.Contains("--bracelet-pots"))
    checks.Add(("Power Bracelet pot lift and drop match both ROMs", () => BraceletPotChecks.Verify(args[0])));

if (flags.Contains("--named-dialogue"))
{
    checks.Add(("Named opening shortcuts preserve the original prompts in Ages and Seasons", () =>
        NamedDialogueChecks.VerifyOpeningShortcuts(args[0])));
    checks.Add(("Native named dialogue publishes exact frames for both games", () => NamedDialogueChecks.Verify(args[0])));
    checks.Add(("Slow opening dialogue matches both ROMs, including 5,431 updates in Seasons", () =>
        NamedDialogueChecks.VerifySlowOpeningDialogue(args[0])));
}
if (flags.Contains("--save-menu"))
{
    checks.Add(("In-game save prompt matches both original games", () => SaveMenuChecks.Verify(args[0])));
    checks.Add(("Shared gameplay status bars match native equipment, health and rupee pixels", () => StatusBarChecks.Verify(args[0])));
}
if (flags.Contains("--progress-slot"))
{
    checks.Add(("Clean-room progress slots preserve identity, metadata and valid disk data", ProgressSlotChecks.Verify));
    checks.Add(("A running session owns one room and writes only its unchanged selected slot", () => GameplaySessionChecks.Verify(args[0])));
}
if (flags.Contains("--grass-cover"))
    checks.Add(("Native foreground grass matches both ROMs", () => GrassCoverChecks.Verify(args[0])));
if (flags.Contains("--opening-story"))
    checks.Add(("Native opening approach cues, outdoor transitions and troupe conversation match", () => OpeningStoryChecks.Verify(args[0])));
if (flags.Contains("--prologue"))
    checks.Add(("Native new-file prologues and first playable landings match both ROMs", () => PrologueChecks.Verify(args[0])));
if (flags.Contains("--game-selector"))
    checks.Add(("The launcher matches the original project selection and independent preview pans", GameSelectorChecks.Verify));
if (flags.Contains("--file-selection"))
{
    checks.Add(("Native entry badges preserve the original artwork and opening or resume timing", () => RoomEntryBadgeChecks.Verify(args[0])));
    checks.Add(("Native file selection and isolated slot persistence match both games", FileSelectionChecks.Verify));
    checks.Add(("Both original Copy File flows preserve the source and verify the target", FileCopyChecks.Verify));
    checks.Add(("Both original Erase File flows confirm, drain hearts and clear only one slot", FileEraseChecks.Verify));
    checks.Add(("Original file menu music and loop match both ROMs", () => FileMenuMusicChecks.Verify(args[0])));
}
if (flags.Contains("--startup-attract"))
{
    checks.Add(("Normal startup and opt-in diagnostic launches take separate routes", LaunchArgumentsChecks.Verify));
    checks.Add(("Native boot, attract movie and title match both ROMs", () => StartupAttractChecks.Verify(args[0])));
}
if (flags.Contains("--ring-equipment"))
    checks.Add(("Native ring equipment and Green Luck match both ROMs", () => RingEquipmentChecks.Verify(args[0])));
if (flags.Contains("--ring-appraisal"))
    checks.Add(("Returning ring appraisal matches both native menus", () => RingAppraisalChecks.Verify(args[0])));
if (flags.Contains("--gasha-planting"))
    checks.Add(("Native Gasha planting choices match both ROMs", () => GashaPlantingChecks.Verify(args[0])));
if (flags.Contains("--gasha-chests"))
    checks.Add(("Native Gasha Seed chests and stock match both ROMs", () => GashaChestChecks.Verify(args[0])));
if (flags.Contains("--ranged-ember"))
    checks.Add(("Ranged Ember flight and torch contact match both ROMs", () => RangedEmberChecks.Verify(args[0])));
if (flags.Contains("--ranged-ember"))
    checks.Add(("Grotto room complete ranged torch replay", () => FiredTorchRouteChecks.Verify(args[0])));
if (flags.Contains("--ranged-ember"))
    checks.Add(("Dancing Dragon room complete rail torch replay", () => RailTorchRouteChecks.Verify(args[0])));

if (flags.Contains("--torch-rewards"))
    checks.Add(("Native torch-gated chest timing matches both games", () => TorchRevealChecks.Verify(args[0])));

if (flags.Contains("--ember-torches"))
    checks.Add(("Native Ember Seed throws and torch contact match Ages and Seasons", () => EmberTorchChecks.Verify(args[0])));

if (flags.Contains("--dungeon-spinners"))
    checks.Add(("Native dungeon turnstiles match 816 updates across Ages and Seasons", () => DungeonSpinnerChecks.Verify(args[0])));

if (flags.Contains("--boss-key-doors"))
    checks.Add(("Native dungeon locks spend only the matching Small Key and retain Boss Keys", () => BossKeyDoorChecks.Verify(args[0])));

if (flags.Contains("--flipper-acquisition"))
    checks.Add(("Native Flippers acquisition uses shared scenes in Ages and Seasons", () => FlipperAcquisitionChecks.Verify(args[0])));

if (flags.Contains("--textbox-audio"))
    checks.Add(("Native textbox letter and page sounds match in Ages and Seasons", () => TextboxAudioChecks.Verify(args[0])));
if (flags.Contains("--gameplay-audio"))
    checks.Add(("Native gameplay music is imported once per cue and follows rooms in both games", () => GameplayAudioChecks.Verify(args[0])));
if (flags.Contains("--mounted-warps"))
    checks.Add(("Native mounted waterfall cave round trips match both games", () => MountedWarpChecks.Verify(args[0])));
if (flags.Contains("--companion-riding"))
    checks.Add(("Native companion approach, mount and riding match in both games", () => CompanionRidingChecks.Verify(args[0])));
if (flags.Contains("--equipped-chest"))
    checks.Add(("Native chest interaction owns A before equipped weapons in both games", () => EquippedChestChecks.Verify(args[0])));
if (flags.Contains("--block-water"))
    checks.Add(("Blocks disappear into water with the native splash in both games", () => BlockWaterChecks.Verify(args[0])));

if (flags.Contains("--statue-spin-puzzle"))
    checks.Add(("The original Seasons four-statue route, solve, and reload match", () => StatueSpinPuzzleChecks.Verify(args[0])));

if (flags.Contains("--repeatable-statues"))
    checks.Add(("Both games let one statue move twice and restore the original floor", () => RepeatableStatueChecks.Verify(args[0])));

if (flags.Contains("--spin-terrain"))
    checks.Add(("Spinning blades cut the original terrain and finish at the center in both games", () => SpinTerrainChecks.Verify(args[0])));

if (flags.Contains("--sword-spin"))
    checks.Add(("Grounded sword charge, rotation, and recovery match both native games", () => SwordSpinChecks.Verify(args[0])));

if (flags.Contains("--dungeon-treasure"))
    checks.Add(("Native dungeon chest awards match in Ages and Seasons, including passive quest rewards", () => DungeonTreasureChecks.Verify(args[0])));

if (flags.Contains("--breakable-switches"))
    checks.Add(("Native breakable switches match all four rooms and their persistent finale", () => BreakableSwitchChecks.Verify(args[0])));

if (flags.Contains("--moldorm"))
    checks.Add(("Native Moldorm matches two dungeon motion traces and L1 sword defeat", () => MoldormChecks.Verify(args[0])));

if (flags.Contains("--room-objects"))
{
    checks.Add(("Native drop tables match both original RNG streams", () => ItemDropRulesChecks.Verify(args[0])));
    checks.Add(("Ordinary Masked Moblin admission and arrows match the native room", () => OrdinaryArcherChecks.Verify(args[0])));
    checks.Add(("Native mixed Moblins share actor order, RNG and sword/arrow slots", () => MixedMoblinChecks.Verify(args[0])));
    checks.Add(("Native Tektites share original jump and animation timing", () => TektiteMotionChecks.Verify(args[0])));
    checks.Add(("Native mixed fixed and random Tektite admissions share room order", () => MixedTektiteChecks.Verify(args[0])));
    checks.Add(("Enemy smoke becomes loot in the same native part slot", () => EnemyLootChecks.Verify(args[0])));
    checks.Add(("Arrows, smoke and loot share native part slot allocation", () => SharedPartSlotChecks.Verify(args[0])));
    checks.Add(("Native grass cuts roll hearts, Rupees, and misses at the original update", () => RandomTerrainDropChecks.Verify(args[0])));
    checks.Add(("Stationary heart parts match native bounce, pickup and expiry", GroundItemDropChecks.Verify));
    checks.Add(("Ages and Seasons share imported cut-to-heart pickups", () => ConnectedGroundDropChecks.Verify(args[0])));
    checks.Add(("All logical room object lists import with native state and pointer filtering", () => RoomObjectChecks.Verify(args[0])));
}

if (flags.Contains("--fixed-keese"))
    checks.Add(("Four fixed Keese match flight, slot order, and room re-entry", () => KeeseChecks.VerifyFixed(args[0])));

if (flags.Contains("--maku-bracelet"))
    checks.Add(("Ages Power Bracelet matches original lift, drop, throw and impact traces", () => BraceletChecks.Verify(args[0])));

if (flags.Contains("--maku-path"))
{
    var directory = args[0];
    var catalog = ParseEntries(File.ReadAllBytes(Path.Combine(directory, "ages.orad")), Game.Ages);
    var entry = catalog.MakuPath();

    checks.Add(("The entire large Ages Maku Path background matches overlapping native PPU views", () =>
    {
        CheckEntry(entry, new(4, 4), "2008006040200410");
        var data = File.ReadAllBytes(Path.Combine(directory, "ages-bg-6.orbg"));
        using var pack = new MemoryStream(data);
        var room = RoomBackground.Read(pack, Game.Ages, entry);
        Equal(240, room.PixelWidth);
        Equal(176, room.PixelHeight);
        Equal("ece8319984fe53b1a7d8448237afaad2383d9e93a08cb26010a980c7a1b9418e",
            Convert.ToHexString(SHA256.HashData(room.RenderRgb())).ToLowerInvariant());
        var wrongExtent = (byte[])data.Clone();
        wrongExtent[12] = 20;
        Reject<InvalidDataException>(() => RoomBackground.Read(new MemoryStream(wrongExtent), Game.Ages, entry));
        Reject<InvalidDataException>(() => RoomBackground.Read(new MemoryStream(data[..^1]), Game.Ages, entry));
    }));
    checks.Add(("Maku Path walking and camera match a 151-tick native route from the original entrance", () =>
    {
        using var collPack = File.OpenRead(Path.Combine(directory, "ages-collision-6.orcl"));
        var room = RoomCollision.Read(collPack, Game.Ages, entry);
        Equal("89c6cb5b01b6bca0915f4a6a20f543002f9e8386de14dad166e0a64d7b1eff61",
            Convert.ToHexString(SHA256.HashData(room.Tiles)).ToLowerInvariant());
        using var walkPack = File.OpenRead(Path.Combine(directory, "ages.orwk"));
        using var edgePack = File.OpenRead(Path.Combine(directory, "ages.orst"));
        using var warpPack = File.OpenRead(Path.Combine(directory, "ages.orwp"));
        using var terrainPack = File.OpenRead(Path.Combine(directory, "ages-terrain-6.ortr"));
        var ground = new LogicalRoomGround(entry.Layout, entry.Tileset, room, RoomTerrain.Read(terrainPack, Game.Ages, entry));
        var walk = new LogicalRoomWalk(GroundWalking.Read(walkPack, Game.Ages), OverworldEdges.Read(edgePack, Game.Ages),
            WarpCatalog.Read(warpPack, Game.Ages), _ => null, ground, new(0x7800, 0x9500));
        var camera = RoomCamera.CenterAt(walk.Position, RoomLayout.LargePixelWidth, RoomLayout.LargePixelHeight);
        Equal(new WalkingPosition(0x7800, 0x9500), walk.Position);
        Equal(new RoomCamera(40, 48), camera);
        using var trace = new MemoryStream();
        using var writer = new BinaryWriter(trace);
        foreach (var (buttons, count) in new[] { (DPad.Up, 54), (DPad.Left, 32), (DPad.Right, 23), (DPad.Up, 42) })
        for (var tick = 0; tick < count; tick++)
        {
            walk.Tick(buttons);
            camera = camera.Follow(walk.Position, RoomLayout.LargePixelWidth, RoomLayout.LargePixelHeight);
            writer.Write(walk.Position.Y);
            writer.Write(walk.Position.X);
            writer.Write((byte)camera.X);
            writer.Write((byte)camera.Y);
        }
        CheckTrace(trace, "b67705e98d65afac343d111000549b6d6f314d6b23e6f51a405fa1e828654806");
    }));
    checks.Add(("Large-room camera eases one pixel per axis and stops at both native edges", () =>
    {
        var camera = new RoomCamera(0, 0);
        using var trace = new MemoryStream();
        using var writer = new BinaryWriter(trace);
        foreach (var (x, y, duration) in new[] { (235, 169, 90), (6, 6, 82), (124, 101, 48) })
        for (var tick = 0; tick < duration; tick++)
        {
            camera = camera.Follow(new WalkingPosition((ushort)(x << 8), (ushort)(y << 8)), 240, 176);
            writer.Write((byte)camera.X);
            writer.Write((byte)camera.Y);
        }
        CheckTrace(trace, "b699d74cf4d247b49d95e95bef7d68a421be540ba7485c9102926f4c31d764b2");
    }));
    checks.Add(("The entrance title reproduces its original pixels, top placement and 87-update lifetime", () =>
    {
        using var pack = File.OpenRead(Path.Combine(directory, "ages-maku-title.ordg"));
        var title = NativeTextbox.Read(pack, expectedIndex: 0);
        Equal(8, title.Left);
        Equal(8, title.Top);
        using var pixels = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (var index = 0; index < title.ImageCount; index++)
            pixels.AppendData(title.RenderRgb(index));
        Equal("f9996160e82c707687af09f81e560be5fa6ade4ac27552fb2de389cef5fa31a4",
            Convert.ToHexString(pixels.GetHashAndReset()).ToLowerInvariant());

        title.Open();
        using var trace = new MemoryStream();
        using var writer = new BinaryWriter(trace);
        for (var tick = 0; tick < 87; tick++)
        {
            Equal(true, title.IsOpen);
            Equal(tick == 85, title.AwaitsInput);
            var image = title.ImageIndex!.Value;
            writer.Write((ushort)image);
            writer.Write(tick == 85 ? (byte)2 : (byte)0);
            if (tick == 85)
            {
                for (var wait = 0; wait < 60; wait++)
                    title.Tick(aOrBPressed: false);
                Equal<int?>(image, title.ImageIndex);
            }
            title.Tick(aOrBPressed: tick == 85);
        }
        Equal(false, title.IsOpen);
        CheckTrace(trace, "56f839a4b77cd9c76b496997578d266635cdff6998e6c7add0cf2bbf4d3f8fd5");
    }));
    checks.Add(("Lynna City's left door accepts exactly the native partially solid tile probe", () =>
    {
        using var trace = new MemoryStream();
        using var writer = new BinaryWriter(trace);
        foreach (var justEntered in new[] { false, true })
        for (var y = 26; y <= 46; y++)
        for (var x = 14; x <= 33; x++)
        {
            var position = new WalkingPosition((ushort)(x << 8), (ushort)(y << 8));
            writer.Write(MakuWalk.TownDoorAccepts(position, justEntered));
        }
        CheckTrace(trace, "0fa7ab3c4ca9cda8cf6c3964061e97f2304d6e186aac260f3419ce8cd8cdb0ea");
    }));
    checks.Add(("The playable Maku route connects both doorway directions without immediately rewarping", () =>
    {
        RoomCollision CollisionFor(RoomEntry room)
        {
            using var pack = File.OpenRead(Path.Combine(directory, $"ages-collision-{room.Variant}.orcl"));
            return RoomCollision.Read(pack, Game.Ages, room);
        }

        var town = catalog.MakuPassage(MakuWalk.TownRoom);
        using var terrain = File.OpenRead(Path.Combine(directory, $"ages-terrain-{town.Variant}.ortr"));
        using var walking = File.OpenRead(Path.Combine(directory, "ages.orwk"));
        var route = new MakuWalk(GroundWalking.Read(walking, Game.Ages),
            CollisionFor(catalog.MakuPassage(MakuWalk.TreeRoom)), CollisionFor(town),
            RoomTerrain.Read(terrain, Game.Ages, town), new Dictionary<byte, RoomCollision> { [MakuWalk.PathRoom] = CollisionFor(entry) });
        for (var tick = 0; tick < 64; tick++)
            route.Tick(DPad.Down);

        Equal(MakuWalk.TownRoom, route.Room);
        Equal(new WalkingPosition(0x5000, 0x0b00), route.Position);
        using var trace = new MemoryStream();
        using var writer = new BinaryWriter(trace);
        void Record(bool camera, bool approach = false)
        {
            writer.Write(route.Position.Y);
            writer.Write(route.Position.X);
            if (camera)
            {
                writer.Write((byte)route.Camera.X);
                writer.Write((byte)route.Camera.Y);
            }
            if (approach)
                writer.Write(route.Phase == MakuWarpPhase.Walking ? (byte)1 : (byte)0);
        }

        foreach (var (buttons, count) in new[] { (DPad.Down, 90), (DPad.Left, 56), (DPad.Up, 42) })
        for (var tick = 0; tick < count; tick++)
        {
            route.Tick(buttons);
            Record(camera: false, approach: true);
        }
        CheckTrace(trace, "f60d2719de5eb3aa28c07c0ddd77b8bbbe8cf99ac43911711d20e899e20bfc1b");

        Equal(MakuWarpPhase.Leaving, route.Phase);
        route.Tick(DPad.Down); // instant native source handoff
        Equal(MakuWalk.TownRoom, route.Room);
        trace.SetLength(0);
        for (var tick = 0; tick < 29; tick++)
        {
            route.Tick(DPad.Down); // input is ignored during auto-entry
            Record(camera: true);
        }
        CheckTrace(trace, "9ed78a9ba2bd23a3bee9b1cea0015c0e74cce3ce500f4eb82042b93ad2afcaf9");
        Equal(MakuWalk.PathRoom, route.Room);
        Equal(1, route.DungeonEntries);
        Equal<WalkingPosition?>(new WalkingPosition(0x7800, 0x9500), route.DungeonCheckpoint);
        Equal<WalkingPosition?>(new WalkingPosition(0x7800, 0x9500), route.Respawn);

        trace.SetLength(0);
        for (var tick = 0; tick < 21; tick++)
        {
            route.Tick(DPad.Down);
            Record(camera: true, approach: true);
        }
        CheckTrace(trace, "d4dd28e2c6010dd373ada5509890c1c97020f8e07bcf8735620f5e83ad3ad101");
        trace.SetLength(0);
        for (var tick = 0; tick < 17; tick++)
        {
            route.Tick(DPad.Up);
            Record(camera: true);
        }
        CheckTrace(trace, "8a76f4824d266cb71342abf0b801adddc627ce0c93969117db5f83f8482a5ae2");
        route.Tick(DPad.None);
        Equal(MakuWalk.TownRoom, route.Room);
        Equal((byte)2, route.Facing);
        Equal<WalkingPosition?>(new WalkingPosition(0x1800, 0x2800), route.Respawn);
        for (var tick = 0; tick < 20; tick++)
            route.Tick(DPad.None);
        Equal(MakuWarpPhase.Walking, route.Phase);
        for (var tick = 0; tick < 6; tick++)
            route.Tick(DPad.Down);
        for (var tick = 0; tick < 3; tick++)
            route.Tick(DPad.Up);
        Equal(MakuWarpPhase.Leaving, route.Phase);
        for (var tick = 0; tick < 30; tick++)
            route.Tick(DPad.None);
        Equal(2, route.DungeonEntries);
        Equal<WalkingPosition?>(new WalkingPosition(0x7800, 0x9500), route.DungeonCheckpoint);
    }));
    checks.Add(("The next large Maku Path room matches the native loader and all four PPU viewports", () =>
    {
        var north = catalog.MakuPath(MakuWalk.NorthPathRoom);
        CheckEntry(north, new(4, 3), "2008006040200410");
        using var collision = File.OpenRead(Path.Combine(directory, "ages-collision-7.orcl"));
        using var background = File.OpenRead(Path.Combine(directory, "ages-bg-7.orbg"));
        var rgb = RoomBackground.Read(background, Game.Ages, north).RenderRgb();
        Equal("ca35194608fbe730fec92ea8c8ed8b771d7f1a486042382d27fc3878295db01e",
            Convert.ToHexString(SHA256.HashData(rgb)).ToLowerInvariant());
        Equal("e46d31381d618d44b0fe74951713bf43ba2d9486cf6719820d1ade42cd7d51da",
            Convert.ToHexString(SHA256.HashData(RoomCollision.Read(collision, Game.Ages, north).Tiles)).ToLowerInvariant());
    }));
    checks.Add(("Both large-room dungeon scrolls match native camera registers and 8.8 coordinates", () =>
    {
        byte vramOriginY = 0;
        foreach (var (position, direction, digest) in new[]
        {
            (new WalkingPosition(0x7800, 0x0600), ScreenEdge.Up,
                "3bb4ff0746e3dd4372c950e07a79a0c75702837ba123677761b7130f16032ffc"),
            (new WalkingPosition(0x7800, 0xa900), ScreenEdge.Down,
                "1eadbeac9acf61dd507d125bd18c63d908edc4c7a5542c2355272efd5fe7b13b"),
        })
        {
            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            for (var tick = 1; tick <= DungeonScroll.Duration; tick++)
            {
                var frame = DungeonScroll.AtTick(position, tick, direction, vramOriginY);
                writer.Write(frame.Position.Y);
                writer.Write(frame.Position.X);
                writer.Write(unchecked((byte)frame.Camera.X));
                writer.Write(unchecked((byte)frame.Camera.Y));
                writer.Write(frame.Scy);
                writer.Write(unchecked((byte)frame.Camera.X));
                writer.Write(frame.State);
                writer.Write(frame.ScrollMode);
                if (frame.IsComplete)
                    vramOriginY = frame.VramOriginY;
            }
            CheckTrace(trace, digest);
        }
    }));
    checks.Add(("Link can walk north into the next Maku Path room and back south", () =>
    {
        RoomCollision CollisionFor(RoomEntry room)
        {
            using var pack = File.OpenRead(Path.Combine(directory, $"ages-collision-{room.Variant}.orcl"));
            return RoomCollision.Read(pack, Game.Ages, room);
        }

        var town = catalog.MakuPassage(MakuWalk.TownRoom);
        using var terrain = File.OpenRead(Path.Combine(directory, $"ages-terrain-{town.Variant}.ortr"));
        using var walking = File.OpenRead(Path.Combine(directory, "ages.orwk"));
        var route = new MakuWalk(GroundWalking.Read(walking, Game.Ages),
            CollisionFor(catalog.MakuPassage(MakuWalk.TreeRoom)), CollisionFor(town),
            RoomTerrain.Read(terrain, Game.Ages, town), new Dictionary<byte, RoomCollision>
            {
                [MakuWalk.PathRoom] = CollisionFor(entry),
                [MakuWalk.NorthPathRoom] = CollisionFor(catalog.MakuPath(MakuWalk.NorthPathRoom)),
            }, floor: catalog.MakuRoadFloor());
        foreach (var (button, duration) in new[]
        {
            (DPad.Down, 64), (DPad.Down, 90), (DPad.Left, 56), (DPad.Up, 42), (DPad.None, 30)
        })
        for (var tick = 0; tick < duration; tick++)
            route.Tick(button);

        void Approach(DPad button, int ticks, string hash)
        {
            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            for (var tick = 0; tick < ticks; tick++)
            {
                route.Tick(button);
                writer.Write(route.Position.Y);
                writer.Write(route.Position.X);
                writer.Write((byte)route.Camera.X);
                writer.Write((byte)route.Camera.Y);
            }
            Equal(MakuWarpPhase.Scrolling, route.Phase);
            CheckTrace(trace, hash);
        }

        Approach(DPad.Up, 144, "a50ade26f9d9faa91b00bd165de28bd9798a5315e79241dd2d6f0ab8ec60df97");
        Equal<byte?>(MakuWalk.NorthPathRoom, route.ScrollingTo);
        for (var tick = 0; tick < DungeonScroll.Duration; tick++)
            route.Tick(DPad.Down);
        Equal(MakuWalk.NorthPathRoom, route.Room);
        Equal(new WalkingPosition(0x7800, 0xa600), route.Position);
        Equal(new RoomCamera(40, 48), route.Camera);

        Approach(DPad.Down, 4, "05ef5066de4beb75ede67a2429702dd8fec96c06f8f6e17bc1f89054cdd40b92");
        Equal<byte?>(MakuWalk.PathRoom, route.ScrollingTo);
        for (var tick = 0; tick < DungeonScroll.Duration; tick++)
            route.Tick(DPad.Up);
        Equal(MakuWalk.PathRoom, route.Room);
        Equal(new WalkingPosition(0x7800, 0x0900), route.Position);
        Equal(new RoomCamera(40, 0), route.Camera);
        Equal(2, route.CompletedScrolls);
        Equal(1, route.DungeonEntries); // the internal scroll never fires the title
        Equal<WalkingPosition?>(new WalkingPosition(0x7800, 0x9500), route.DungeonCheckpoint);
    }));
}

if (flags.Contains("--maku-crossing"))
{
    var directory = args[0];
    checks.Add(("Shared rescued Tree and Lynna load rules, native round trip and sprite states match",
        () => RoomLoadChecks.VerifyRescuedTree(directory)));
    var catalog = ParseEntries(File.ReadAllBytes(Path.Combine(directory, "ages.orad")), Game.Ages);
    var tree = catalog.MakuPassage(MakuWalk.TreeRoom);
    var town = catalog.MakuPassage(MakuWalk.TownRoom);
    RoomCollision Collisions(RoomEntry entry)
    {
        using var pack = File.OpenRead(Path.Combine(directory, $"ages-collision-{entry.Variant}.orcl"));
        return RoomCollision.Read(pack, Game.Ages, entry);
    }

    checks.Add(("Rescued Ages Maku passage and Lynna City match the original backgrounds and collisions", () =>
    {
        foreach (var (entry, rgb, collisions) in new[]
        {
            (tree, "0726e187665f1b340b7044ef4dfd33dec468b4640f01466eb01f6ba27e5c638f",
                "93458c80e69da35920bc94e43c43ba5af729fc5b9556a57d714c5a7bf4f096a5"),
            (town, "b1607c2545e56d366330dee76c3f2c14650f2ea5c8dc6e43f852a89aa38b992e",
                "5e6f69c18af3a44e1a1a6a76c9709c553dfa54eacc8a84f78b9d9affd899b180"),
        })
        {
            using var background = File.OpenRead(Path.Combine(directory, $"ages-bg-{entry.Variant}.orbg"));
            Equal(rgb, Convert.ToHexString(SHA256.HashData(RoomBackground.Read(background, Game.Ages, entry).RenderRgb())).ToLowerInvariant());
            Equal(collisions, Convert.ToHexString(SHA256.HashData(Collisions(entry).Tiles)).ToLowerInvariant());
        }
    }));
    checks.Add(("Ages Maku–Lynna round trip matches 116 native positions, phases and respawn points", () =>
    {
        using var data = File.OpenRead(Path.Combine(directory, "ages.orwk"));
        var route = new MakuWalk(GroundWalking.Read(data, Game.Ages), Collisions(tree), Collisions(town));
        using var trace = new MemoryStream();
        using var writer = new BinaryWriter(trace);
        for (var tick = 0; tick < 116; tick++)
        {
            var wasWarping = route.Phase != MakuWarpPhase.Walking;
            // Deliberately hold the wrong button during automatic entry and exit.
            var down = (route.Room == MakuWalk.TreeRoom) != wasWarping;
            route.Tick(down ? DPad.Down : DPad.Up);
            writer.Write(route.Position.Y);
            writer.Write(route.Position.X);
            writer.Write(route.Room);
            writer.Write((byte)route.Phase);
            if (tick == 63)
                Equal<WalkingPosition?>(new WalkingPosition(0x5000, 0x0b00), route.Respawn);
        }
        CheckTrace(trace, "4e1270238396be7459d7f359276186fa68402ad493de97716c5b3c9cbf2af63f");
        Equal(2, route.CompletedWarps);
        Equal<WalkingPosition?>(new WalkingPosition(0x5000, 0x6500), route.Respawn);
    }));
    checks.Add(("Shared sprite loops restart the intro after readmission", () =>
    {
        var timeline = SpritePoseTimeline.FromDurations([(2, 0), (3, 1), (1, 2)], loopFrame: 1);
        var visit = new RoomSpriteAnimation(timeline);
        byte[] expected = [0, 0, 1, 1, 1, 2, 1, 1, 1, 2];
        for (var tick = 0; tick < expected.Length; tick++)
        {
            visit.Tick(admitted: true);
            Equal<int?>(expected[tick], visit.Pose);
            Equal<int>(expected[tick], timeline.PoseAt(tick));
        }
        visit.Tick(admitted: false);
        Equal<int?>(null, visit.Pose);
        visit.Tick(admitted: true);
        Equal<int?>(0, visit.Pose);
    }));
    checks.Add(("Rescued Maku tree and blossom match the native PPU and both idle loops", () =>
    {
        var bytes = File.ReadAllBytes(Path.Combine(directory, "ages-maku-tree.ormk"));
        foreach (var (state, ticks, poseDigest, traceDigest) in new (byte, int, string, string)[]
        {
            (4, 400, "4de90d5594671af6654b09c509161374f3327be584161ca7b95186f89d400dcf",
                "3f533892f876e079e399004d5c3badc5a11e3b2725ca02f618daa926408d6be1"),
            (7, 56, "1dba573b13b0780f6be9c362763b8f53e860e52bda06feb126ed8c2e56047956",
                "366b1a5a6e4a0a9ad5fdecfd8a9cdfb7f85cc8c0cd2f819640ded08284741d59"),
        })
        {
            using var source = new MemoryStream(bytes, writable: false);
            var art = MakuTreeArtwork.Read(source, state);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            for (var pose = 0; pose < art.PoseCount; pose++)
                hash.AppendData(art.RenderRgba(pose));
            Equal(poseDigest, Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant());

            var trace = new byte[ticks];
            var actor = art.CreateAnimation();
            Equal(false, actor.IsVisible);
            for (var tick = 0; tick < ticks; tick++)
            {
                actor.Tick(admitted: true);
                trace[tick] = (byte)actor.Pose!.Value;
            }
            Equal(traceDigest, Convert.ToHexString(SHA256.HashData(trace)).ToLowerInvariant());
        }
        Reject<InvalidDataException>(() => MakuTreeArtwork.Read(new MemoryStream(bytes[..^1]), 4));
    }));
    checks.Add(("The Maku blossom is present during entry, clears on exit, and reinitializes on repeat visits", () =>
    {
        using var pack = File.OpenRead(Path.Combine(directory, "ages-maku-tree.ormk"));
        var actor = MakuTreeArtwork.Read(pack, 7).CreateAnimation();
        using var data = File.OpenRead(Path.Combine(directory, "ages.orwk"));
        var walk = new MakuWalk(GroundWalking.Read(data, Game.Ages), Collisions(tree), Collisions(town));
        actor.Tick(walk.RoomGroup == 0 && walk.Room == MakuWalk.TreeRoom);
        for (var visit = 0; visit < 2; visit++)
        {
            for (var tick = 0; tick < 120 && walk.CompletedWarps < (visit + 1) * 2; tick++)
            {
                var oldRoom = walk.Room;
                var buttons = walk.Phase != MakuWarpPhase.Walking ? DPad.None
                    : walk.Room == MakuWalk.TreeRoom ? DPad.Down : DPad.Up;
                walk.Tick(buttons);
                actor.Tick(walk.RoomGroup == 0 && walk.Room == MakuWalk.TreeRoom);
                Equal(walk.Room == MakuWalk.TreeRoom, actor.IsVisible);
                if (oldRoom == MakuWalk.TownRoom && walk.Room == MakuWalk.TreeRoom)
                {
                    Equal(MakuWarpPhase.Entering, walk.Phase);
                    Equal<int?>(0, actor.Pose);
                }
            }
        }
        Equal(4, walk.CompletedWarps);
    }));
    checks.Add(("Native Maku advice input rejects wrong range, facing, and room state", () =>
    {
        using var pack = File.OpenRead(Path.Combine(directory, "ages-maku-advice.ordg"));
        using var entryPack = File.OpenRead(Path.Combine(directory, "ages.orad"));
        var npc = RoomEntryCatalog.Read(entryPack, Game.Ages).NpcTalkIn(0, MakuWalk.TreeRoom).Single();
        if (npc.Script is null)
            throw new InvalidDataException("Present advice must be imported as an event script.");
        var dialogue = new NpcDialogue(npc, NativeTextbox.Read(pack, expectedIndex: (byte)npc.Text));
        foreach (var (x, y, facing, press) in new (int, int, byte, bool)[]
        {
            (80, 82, 0, true), (80, 66, 0, true), (72, 74, 0, true), (88, 74, 0, true),
            (80, 74, 2, true), (80, 74, 0, false),
        })
            Equal(false, dialogue.TryOpen(0, MakuWalk.TreeRoom, true,
                new((ushort)(x << 8), (ushort)(y << 8)), facing, press));
        var center = new WalkingPosition(0x5000, 0x4a00);
        Equal(false, dialogue.TryOpen(0, MakuWalk.TownRoom, true, center, 0, true));
        Equal(false, dialogue.TryOpen(0, MakuWalk.TreeRoom, false, center, 0, true));
        Equal<byte?>(null, dialogue.MapAdvice);
        Equal(true, dialogue.TryOpen(0, MakuWalk.TreeRoom, true, center, 0, true));
        Equal<byte?>((byte)3, dialogue.MapAdvice);
        Equal(false, dialogue.TryOpen(0, MakuWalk.TreeRoom, true, center, 0, true));
    }));
    checks.Add(("Maku advice publishes the native textbox frames and stops on both page and close gates", () =>
    {
        using var pack = File.OpenRead(Path.Combine(directory, "ages-maku-advice.ordg"));
        using var entryPack = File.OpenRead(Path.Combine(directory, "ages.orad"));
        var npc = RoomEntryCatalog.Read(entryPack, Game.Ages).NpcTalkIn(0, MakuWalk.TreeRoom).Single();
        var dialogue = new NpcDialogue(npc, NativeTextbox.Read(pack, expectedIndex: (byte)npc.Text));
        using var pixels = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (var index = 0; index < dialogue.Box!.ImageCount; index++)
            pixels.AppendData(dialogue.Box.RenderRgb(index));
        Equal("60c40119416a5bd78921b2e6afb316bc9979ccfe6d3e814fa4cdeb65e948c1f2",
            Convert.ToHexString(pixels.GetHashAndReset()).ToLowerInvariant());

        var center = new WalkingPosition(0x5000, 0x4a00);
        for (var visit = 0; visit < 2; visit++)
        {
            Equal(true, dialogue.TryOpen(0, MakuWalk.TreeRoom, true, center, 0, true));
            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            for (var tick = 0; tick < 428; tick++)
            {
                Equal(true, dialogue.Box!.IsOpen);
                var index = dialogue.Box.ImageIndex!.Value;
                var gate = tick == 426 ? 2 : tick is 183 or 387 ? 1 : 0;
                Equal(gate != 0, dialogue.Box.AwaitsInput);
                writer.Write((ushort)index);
                writer.Write((byte)gate);
                if (gate != 0)
                {
                    for (var wait = 0; wait < 32; wait++)
                        dialogue.Box.Tick(aOrBPressed: false, otherPressed: gate == 1);
                    Equal<int?>(index, dialogue.Box.ImageIndex);
                    if (gate == 1)
                    {
                        dialogue.Box.Tick(aOrBPressed: false, frameCounter: 16);
                        var first = dialogue.Box.ImageIndex;
                        dialogue.Box.Tick(aOrBPressed: false, frameCounter: 31);
                        Equal(first, dialogue.Box.ImageIndex);
                        dialogue.Box.Tick(aOrBPressed: false, frameCounter: 32);
                        Equal(false, first == dialogue.Box.ImageIndex);
                    }
                }
                dialogue.Box.Tick(aOrBPressed: gate == 1, otherPressed: gate == 2);
            }
            Equal(false, dialogue.Box!.IsOpen);
            Equal<byte?>((byte)3, dialogue.MapAdvice);
            CheckTrace(trace, "00fd816a37cccf310cbf0dab834cd8783e2c3ca95526248d05aa52673046141c");
        }
    }));
    checks.Add(("The Ages Link walking and wall-push frames match the original PPU", () =>
    {
        using var stream = File.OpenRead(Path.Combine(directory, "ages.orlw"));
        var sprite = LinkWalkSprite.Read(stream, Game.Ages);
        foreach (var (pushing, digest) in new[]
        {
            (false, "b51f8a22345f1717b27c27694baf30f7e96be31f46835fee91a9bc0e2ad0993d"),
            (true, "a66520879fce5a2719a0723d0df48381f6930ba39e12a2f8da7b5ff857115754"),
        })
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            for (var direction = 0; direction < 4; direction++)
            for (var frame = 0; frame < sprite.FrameCount; frame++)
                hash.AppendData(sprite.RenderRgba(direction, frame, pushing));
            Equal(digest, Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant());
        }
    }));
}

if (flags.Contains("--link-walk"))
{
    var capture = File.ReadAllBytes(Path.Combine(args[0], "seasons.orlw"));
    checks.Add(("All 104 Seasons walking and wall-push poses match native PPU pixels", () =>
    {
        using var stream = new MemoryStream(capture, writable: false);
        var sprite = LinkWalkSprite.Read(stream);
        Equal(13, sprite.FrameCount);
        foreach (var (pushing, digest) in new[]
        {
            (false, "b51f8a22345f1717b27c27694baf30f7e96be31f46835fee91a9bc0e2ad0993d"),
            (true, "a66520879fce5a2719a0723d0df48381f6930ba39e12a2f8da7b5ff857115754"),
        })
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            for (var direction = 0; direction < 4; direction++)
            for (var frame = 0; frame < sprite.FrameCount; frame++)
                hash.AppendData(sprite.RenderRgba(direction, frame, pushing));
            Equal(digest, Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant());
        }
    }));
    checks.Add(("Native facing, animation loops, stops and scroll freeze match over 181 ticks", () =>
    {
        using var stream = new MemoryStream(capture, writable: false);
        var pose = new LinkWalkPose(LinkWalkSprite.Read(stream), direction: 1);
        (byte? Angle, int Ticks)[] input =
        [
            (0xff, 3), (8, 86), (12, 4), (16, 7), (20, 6), (0xff, 2),
            (24, 9), (28, 5), (0, 4), (4, 7), (null, 47), (0xff, 1),
        ];
        var actual = new List<byte>();
        foreach (var (angle, ticks) in input)
        for (var tick = 0; tick < ticks; tick++)
        {
            pose.Tick(angle ?? 0xff, scrolling: !angle.HasValue);
            actual.Add((byte)pose.Direction);
            actual.Add((byte)pose.Frame);
        }
        Equal("9f2bca4a2d323469d2cc56a820a4377088ff10b77b772c3bd67475f68bc25a7b",
            Convert.ToHexString(SHA256.HashData(actual.ToArray())).ToLowerInvariant());
    }));
    checks.Add(("Wall-push selection matches all 320 native paired and single probe cases", () =>
    {
        using var stream = new MemoryStream(capture, writable: false);
        var sprite = LinkWalkSprite.Read(stream);
        (byte First, byte Second)[] masks = [(0x80, 0x40), (1, 2), (0x10, 0x20), (4, 8)];
        var actual = new List<byte>();
        for (var facing = 0; facing < 4; facing++)
        {
            var (first, second) = masks[facing];
            var pose = new LinkWalkPose(sprite, facing);
            foreach (var walls in new byte[] { 0, first, second, (byte)(first | second), 0xff })
            for (var keys = 0; keys < 16; keys++)
            {
                pose.Tick(0xff, scrolling: false, (DPad)(keys << 4), walls);
                actual.Add(pose.Pushing ? (byte)pose.Direction : (byte)0xff);
            }
        }
        Equal("94ab8a7e5735e2ad7eea1d3c9349258fb377db2a1406328e048c7e489fcd2b49",
            Convert.ToHexString(SHA256.HashData(actual.ToArray())).ToLowerInvariant());
    }));
    checks.Add(("Temple wall approach, hold, release, slide, and retreat match 73 native ticks", () =>
    {
        using var stream = new MemoryStream(capture, writable: false);
        var pose = new LinkWalkPose(LinkWalkSprite.Read(stream), direction: 1);
        var walk = LoadTempleWithTerrain(args[0]);
        (DPad Buttons, int Ticks)[] input =
        [
            (DPad.Up, 35), (DPad.None, 3), (DPad.Up | DPad.Left, 12), (DPad.Up, 15), (DPad.Down, 8),
        ];
        var actual = new List<byte>();
        foreach (var (buttons, ticks) in input)
        for (var tick = 0; tick < ticks; tick++)
        {
            var scrolling = walk.Scrolling.HasValue;
            walk.Tick(buttons);
            pose.Tick(walk.AngleFor(buttons), scrolling, buttons, walk.AdjacentWalls);
            var (x, y) = walk.Position;
            actual.AddRange([(byte)y, (byte)(y >> 8), (byte)x, (byte)(x >> 8), walk.AdjacentWalls,
                (byte)pose.Direction, (byte)pose.Frame, pose.Pushing ? (byte)pose.Direction : (byte)0xff]);
        }
        Equal("c760265fdcf52cc072294c882961f5f12ac5106ac2cb9d0b45ac93880a7fb5a0",
            Convert.ToHexString(SHA256.HashData(actual.ToArray())).ToLowerInvariant());
    }));
    checks.Add(("Link walk rejects wrong identity, invalid OAM and malformed length", () =>
    {
        var wrongGame = (byte[])capture.Clone();
        wrongGame[5] = (byte)Game.Ages;
        var badOam = (byte[])capture.Clone();
        badOam[19] = 0x80; // first hardware sprite points outside the captured tile range
        foreach (var bytes in new[] { wrongGame, badOam, capture[..^1], [.. capture, (byte)0] })
        {
            using var stream = new MemoryStream(bytes, writable: false);
            Reject<InvalidDataException>(() => LinkWalkSprite.Read(stream));
        }
    }));
}

if (flags.Contains("--temple-pit"))
{
    checks.Add(("The same ordinary pit engine matches 153 native ticks in Ages Maku Road", () => MakuPushChecks.VerifyPit(args[0])));
    checks.Add(("Native Seasons pit-fall poses match PPU pixel output", () =>
    {
        using var pack = File.OpenRead(Path.Combine(args[0], "seasons.orlw"));
        var sprite = LinkWalkSprite.Read(pack);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (var frame = 0; frame < 3; frame++)
            hash.AppendData(sprite.RenderFallRgba(frame));
        Equal("cd9c0afecd331451127699d2fa373e0e0cc1689d3f8f9b7f11425db74e957651",
            Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant());
    }));
    checks.Add(("Ordinary pit pull, fall, damage, recovery and early escape match 166 native ticks", () =>
    {
        var walk = LoadTempleWithTerrain(args[0]);
        for (var tick = 0; tick < 52; tick++)
            walk.Tick(DPad.Right);
        Equal(TempleRemainsFixture.EastRoom, walk.Room);
        Equal(new WalkingPosition(0x0980, 0x3880), walk.Position);
        var actual = new List<byte>();
        (DPad Buttons, int Ticks)[] input =
        [
            (DPad.Right, 26), (DPad.None, 95), (DPad.Right, 25), (DPad.Left, 12), (DPad.None, 8),
        ];
        foreach (var (buttons, ticks) in input)
        for (var tick = 0; tick < ticks; tick++)
        {
            walk.Tick(buttons);
            var (x, y) = walk.Position;
            var pit = walk.Pit;
            actual.AddRange([(byte)y, (byte)(y >> 8), (byte)x, (byte)(x >> 8), (byte)pit.Phase,
                (byte)pit.TicksOverPit, (byte)(pit.Phase == PitPhase.Falling ? pit.FallFrame : 0), (byte)walk.Vitality.Health]);
        }
        Equal("069dc877896f271ee8cf8a6e751033d831624cfdba2d36377a701c8b78e9bfc9",
            Convert.ToHexString(SHA256.HashData(actual.ToArray())).ToLowerInvariant());
    }));
}

if (flags.Contains("--temple-stairs"))
{
    checks.Add(("Temple Remains stairs match 62 slowed ticks and full two-way route", () =>
    {
        var walk = LoadTempleWithTerrain(args[0]);
        (DPad Buttons, int Ticks)[] input =
        [
            (DPad.Left, 46), (DPad.Down, 71), (DPad.None, 3), (DPad.Up, 71),
        ];
        var actual = new List<byte>();
        var stairTicks = 0;
        foreach (var (buttons, ticks) in input)
        for (var tick = 0; tick < ticks; tick++)
        {
            walk.Tick(buttons);
            var (x, y) = walk.Position;
            actual.AddRange([(byte)y, (byte)(y >> 8), (byte)x, (byte)(x >> 8),
                walk.OnStairs ? (byte)6 : (byte)0, walk.AdjacentWalls]);
            if (walk.OnStairs)
                stairTicks++;
        }
        Equal(62, stairTicks);
        Equal(TempleRemainsFixture.WestRoom, walk.Room);
        Equal("30d545f89f85385d5b48d5dbd0a2ec754203907bc8d1bae385a9cbd0af718750",
            Convert.ToHexString(SHA256.HashData(actual.ToArray())).ToLowerInvariant());
    }));
}

if (flags.Contains("--entrances") || flags.Contains("--backgrounds"))
{
    var agesEntries = File.ReadAllBytes(Path.Combine(args[0], "ages.orad"));
    var seasonsEntries = File.ReadAllBytes(Path.Combine(args[0], "seasons.orad"));
    checks.Add(("Ages Maku rescue and layout-swap select native tilesets", () =>
    {
        var catalog = ParseEntries(agesEntries, Game.Ages);
        CheckEntry(catalog.MakuTree(rescued: false), new(0, 0x38), "0f02007030110007");
        CheckEntry(catalog.MakuTree(rescued: true), new(3, 0x38), "0f02007030110307");
        CheckEntry(catalog.MakuTree(rescued: false, swapLayoutGroup: true), new(1, 0x38), "0f02007030110107");
        CheckEntry(catalog.MakuTree(rescued: true, swapLayoutGroup: true), new(0, 0x38), "0f020071311200ff");
    }));
    checks.Add(("Seasons Temple lava uses native alternate room indices and all four seasonal tilesets", () =>
    {
        var catalog = ParseEntries(seasonsEntries, Game.Seasons);
        for (byte season = 0; season < 4; season++)
        {
            var normal = catalog.TempleRemains((Season)season, lava: false);
            var lava = catalog.TempleRemains((Season)season, lava: true);
            CheckEntry(normal, new(season, 0x14),
                $"0f0115{0x48 + season:x2}{0x30 + season:x2}16{season:x2}00");
            CheckEntry(lava, new(4, (byte)(0xd0 + season * 4)),
                $"0f0100{0x48 + season:x2}{0x30 + season:x2}160408");
            _ = Parse(seasons, Game.Seasons).Get(lava.Layout);
        }
    }));
    checks.Add(("Entrance catalog rejects wrong game, damaged data and invalid season", () =>
    {
        Reject<InvalidDataException>(() => ParseEntries(agesEntries, Game.Seasons));
        Reject<InvalidDataException>(() => ParseEntries(seasonsEntries[..^1], Game.Seasons));
        Reject<InvalidDataException>(() => ParseEntries([.. seasonsEntries, 0], Game.Seasons));
        var catalog = ParseEntries(seasonsEntries, Game.Seasons);
        Reject<ArgumentOutOfRangeException>(() => catalog.TempleRemains((Season)4, lava: false));
        Reject<InvalidOperationException>(() => catalog.MakuTree(rescued: false));
    }));
}


// These digests are PyBoy's PPU output for the corresponding native room
// loader calls, not output captured from the implementation under test.
if (flags.Contains("--backgrounds"))
{
    var expected = new[]
    {
        "2a25ad93e5e380a3fcb63ca8669640530f2678092a03bbd7edaa42233a97f522",
        "12eb3835c2f6a9d4ac5897671325ab86c5f5b54d67a5d36523a0838c0fcdc391",
        "55ccda41ea85e8a9cce6edfb5fc71413be7c1c01ca24915627575297ead05cb7",
        "a74d6de4187ca12fa423b6b1d4a30d657f2b3336f41ccb2d175116f39879e3c3",
        "f158c28828915e7ddaab787f89a58a68aae19b42708bc2931dce3b1c915972d0",
        "39b892f0b749214807e327767f889eb46ba31aeb3af0243104d34d51ef03ed53",
        "eac862df05798da5eaffd7fd103f7ffa94935eec89c171ab57e51e14da181d55",
        "ec4fae3aae44015b9332e7ebd0ad890fa9e5a3844636940a61735d42f8aa58d7",
        "33aaa4784e95b650624f60ac149bc8d2cee6883c57cfd34811b2e427652301b9",
        "9b314511dab6db4573a9492fe69d18786257e0b15094f15d6c2d1fd479480757",
        "3dfc762d1a5400909f21821d975f92a80bc589ce1a8353058c130c519f9b73de",
        "469c86ef998b0d52e5dfaca28da363009ee4aaa42de3e74befca8c44e4b51578",
    };
    var index = 0;
    foreach (var game in new[] { Game.Ages, Game.Seasons })
    {
        var name = game.ToString().ToLowerInvariant();
        var catalog = ParseEntries(File.ReadAllBytes(Path.Combine(args[0], name + ".orad")), game);
        var count = game == Game.Ages ? 4 : 8;
        for (var variant = 0; variant < count; variant++)
        {
            var entry = game == Game.Ages
                ? catalog.MakuTree((variant & 1) != 0, (variant & 2) != 0)
                : catalog.TempleRemains((Season)(variant & 3), (variant & 4) != 0);
            var basename = $"{name}-bg-{variant}.orbg";
            var digest = expected[index++];
            checks.Add(($"Native PPU RGB: {basename}", () =>
            {
                using var capture = File.OpenRead(Path.Combine(args[0], basename));
                var rgb = RoomBackground.Read(capture, game, entry).RenderRgb();
                Equal(RoomBackground.Width * RoomBackground.Height * 3, rgb.Length);
                Equal(digest, Convert.ToHexString(SHA256.HashData(rgb)).ToLowerInvariant());
            }));
        }
    }

    checks.Add(("Room backgrounds reject incorrect variant and truncated records", () =>
    {
        var catalog = ParseEntries(File.ReadAllBytes(Path.Combine(args[0], "ages.orad")), Game.Ages);
        var bytes = File.ReadAllBytes(Path.Combine(args[0], "ages-bg-0.orbg"));
        using var wrong = new MemoryStream(bytes, writable: false);
        using var shortData = new MemoryStream(bytes[..^1], writable: false);
        Reject<InvalidDataException>(() => RoomBackground.Read(wrong, Game.Ages, catalog.MakuTree(rescued: true)));
        Reject<InvalidDataException>(() => RoomBackground.Read(shortData, Game.Ages, catalog.MakuTree(rescued: false)));
    }));
}

if (flags.Contains("--walking"))
{
    checks.Add(("Walking into and out of native grass matches both originals", () => GrassWalkingChecks.Verify(args[0])));
    foreach (var game in new[] { Game.Ages, Game.Seasons })
    {
        var path = Path.Combine(args[0], game.ToString().ToLowerInvariant() + ".orwk");
        using var pack = File.OpenRead(path);
        var walking = GroundWalking.Read(pack, game);

        checks.Add(($"{game}: all 8,448 native angle/wall-mask results", () =>
        {
            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            for (var index = 0; index <= 32; index++)
            for (var walls = 0; walls <= 255; walls++)
            {
                var angle = (byte)(index == 32 ? 255 : index);
                var frame = walking.StepWithMask(new(0x3f80, 0x2fc0), angle, (byte)walls);
                WriteWalkFrame(writer, frame, includeWalls: false);
            }
            CheckTrace(trace, "af86ba25fa1e35daa0252c2fb4b149a2bd38a27187e98ad21c0471ec96132c95");
        }));

        checks.Add(($"{game}: 16 native ticks of walk, wall, idle, retreat and diagonal", () =>
        {
            var collisions = new byte[192];
            collisions[0x24] = collisions[0x34] = 15;
            var position = new WalkingPosition(0x3b80, 0x2fc0);
            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            ReadOnlySpan<byte> angles = [8, 8, 8, 8, 8, 8, 8, 8, 255, 24, 24, 24, 4, 4, 4, 4];
            foreach (var angle in angles)
            {
                var frame = walking.Step(position, angle, collisions);
                WriteWalkFrame(writer, frame, includeWalls: true);
                position = frame.Position;
            }
            CheckTrace(trace, "104b1b9863d0573216101ff685c96517d3122b25ba3fc88af43d7f998ff9677c");
        }));

        checks.Add(($"{game}: ordinary quadrant wall reads at 1,075 positions", () =>
        {
            var quadrants = Enumerable.Range(0, 192).Select(i => (byte)((i * 73 ^ (i >> 1) ^ (i >> 3)) & 15)).ToArray();
            using var trace = new MemoryStream();
            for (var y = 24; y <= 96; y += 3)
            for (var x = 16; x <= 144; x += 3)
                trace.WriteByte(walking.ScanWalls(new((ushort)(x << 8), (ushort)(y << 8)), quadrants));

            CheckTrace(trace, game == Game.Ages
                ? "bb6ca5bb912d9cda57e7934247ff575cef115107ccc4eb6d0ae8d4ecb99469c6"
                : "0f981e6902bdac1f88c54838a06b19c20e199e3743639c2a5a56547b6fe0c142");
        }));

        checks.Add(($"{game}: 10,752 native special and mixed-terrain wall scans", () =>
        {
            using var trace = new MemoryStream();
            var specials = Enumerable.Range(0x10, 16).Select(n => (byte)n).Concat(new byte[] { 0xfe, 0xff }).ToArray();
            var tiles = new byte[192];

            foreach (var value in specials)
            {
                Array.Fill(tiles, value);
                for (var y = 32; y < 48; y++)
                for (var x = 48; x < 64; x++)
                    trace.WriteByte(walking.ScanWalls(new((ushort)(x << 8), (ushort)(y << 8)), tiles));
            }

            var pattern = Enumerable.Range(0, 16).Select(n => (byte)n).Concat(specials).ToArray();
            for (var n = 0; n < tiles.Length; n++)
                tiles[n] = pattern[n % pattern.Length];
            for (var y = 12; y <= 178; y += 7)
            for (var x = 0; x < 256; x++)
                trace.WriteByte(walking.ScanWalls(new((ushort)(x << 8), (ushort)(y << 8)), tiles));

            Equal(10_752L, trace.Length);
            CheckTrace(trace, game == Game.Ages
                ? "2ba8e834c35d650ec48de1807bcc7159567575f733390d7eeee6c3306e76ba9d"
                : "a1d8317d41fcdad2244bfcd4558c57a8cccc52b682d3ff71422bab4a388485f4");
        }));

        checks.Add(($"{game}: ordinary walking reads adjacent special terrain without entering its state", () =>
        {
            var tiles = new byte[192];
            tiles[0x34] = 0x10;  // hole: collision probe is open, but ordinary walking does not handle falling.
            var start = new WalkingPosition(0x3f80, 0x3880);
            Equal(true, GroundWalking.IsOrdinaryGround(start, tiles));
            var frame = walking.Step(start, 8, tiles);
            Equal(new WalkingPosition(0x4080, 0x3880), frame.Position);
            Equal(false, GroundWalking.IsOrdinaryGround(frame.Position, tiles));
            Reject<NotSupportedException>(() => walking.Step(frame.Position, 8, tiles));
        }));

        checks.Add(($"{game}: all 16 held D-pad combinations match the native decoder", () =>
        {
            var angles = Enumerable.Range(0, 16).Select(n => walking.AngleFor((DPad)((n << 4) | 9)));
            Equal("FF0818FF00041CFF100C14FFFFFFFFAF", Convert.ToHexString(angles.ToArray()));
        }));

        checks.Add(($"{game}: unsupported collisions and directions fail explicitly", () =>
        {
            var special = Enumerable.Repeat((byte)16, 192).ToArray();
            Reject<NotSupportedException>(() => walking.Step(new(0x3f80, 0x2fc0), 8, special));
            Reject<ArgumentOutOfRangeException>(() => walking.StepWithMask(new(0, 0), 32, 0));
        }));
    }
}

if (flags.Contains("--room-walking"))
{
    var expected = new[]
    {
        "d4c6e90bb6dd6b0f92c2fe306d24fa3bd0bfb0c2423922b9b79f0f89e18e345d",
        "93458c80e69da35920bc94e43c43ba5af729fc5b9556a57d714c5a7bf4f096a5",
        "8bfb43cba011e5541ab07f098b082878e60575a463efebc36bb5a9d5c49b6ac5",
        "f0a09f2a7a3f45ff682ebf80f08011ba257f4c177e864b726d89d8193745edae",
        "eb9322459211c311f370af74f45e07b536aadb1f476e201f1483bddadf8a3ee8",
        "eb9322459211c311f370af74f45e07b536aadb1f476e201f1483bddadf8a3ee8",
        "a0cdb2a6ab93a551ce8a5496e7b631d44791f442587f35c590dfff377569e721",
        "eb9322459211c311f370af74f45e07b536aadb1f476e201f1483bddadf8a3ee8",
        "fc333ff3eda9328a4734fdc1e719d169d4810703b451a92ce52cdd6bdcf17fe8",
        "fc333ff3eda9328a4734fdc1e719d169d4810703b451a92ce52cdd6bdcf17fe8",
        "fc333ff3eda9328a4734fdc1e719d169d4810703b451a92ce52cdd6bdcf17fe8",
        "fc333ff3eda9328a4734fdc1e719d169d4810703b451a92ce52cdd6bdcf17fe8",
    };
    var index = 0;
    foreach (var game in new[] { Game.Ages, Game.Seasons })
    {
        var isAges = game == Game.Ages;
        var name = game.ToString().ToLowerInvariant();
        RoomEntry AtVariant(RoomEntryCatalog catalog, int variant) => isAges
            ? catalog.MakuTree((variant & 1) != 0, (variant & 2) != 0)
            : catalog.TempleRemains((Season)(variant & 3), (variant & 4) != 0);

        var catalog = ParseEntries(File.ReadAllBytes(Path.Combine(args[0], name + ".orad")), game);
        var count = isAges ? 4 : 8;
        for (var variant = 0; variant < count; variant++)
        {
            var entry = AtVariant(catalog, variant);
            var basename = $"{name}-collision-{variant}.orcl";
            var digest = expected[index++];
            checks.Add(($"Native collision capture: {basename}", () =>
            {
                using var capture = File.OpenRead(Path.Combine(args[0], basename));
                var room = RoomCollision.Read(capture, game, entry);
                Equal(digest, Convert.ToHexString(SHA256.HashData(room.Tiles)).ToLowerInvariant());
            }));
        }

        checks.Add(($"{game}: 37 native ticks with real room collision and D-pad input", () =>
        {
            using var capture = File.OpenRead(Path.Combine(args[0], $"{name}-collision-0.orcl"));
            var room = RoomCollision.Read(capture, game, AtVariant(catalog, 0));
            using var walkPack = File.OpenRead(Path.Combine(args[0], name + ".orwk"));
            var walking = GroundWalking.Read(walkPack, game);
            var position = new WalkingPosition(0x7080, (ushort)(isAges ? 0x5080 : 0x3880));
            var (forward, reverse, diagonal) = isAges
                ? (DPad.Right, DPad.Left, DPad.Up | DPad.Right)
                : (DPad.Down, DPad.Up, DPad.Down | DPad.Left);
            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            for (var tick = 0; tick < 37; tick++)
            {
                var buttons = tick switch
                {
                    < 24 => forward,
                    24 => DPad.None,
                    25 => DPad.Left | DPad.Right,
                    < 31 => reverse,
                    _ => diagonal,
                };
                var frame = walking.Step(position, walking.AngleFor(buttons), room.Tiles);
                WriteWalkFrame(writer, frame, includeWalls: true);
                position = frame.Position;
            }

            CheckTrace(trace, isAges
                ? "71311edf615c42ca0d23d822f3dd404569451b9538a5979ef725a18d355e9381"
                : "0e7dd374553a1258c7bc7427304feba0117081e06e8835f4688caf44f48f1273");
        }));

        checks.Add(($"{game}: collision capture rejects the wrong variant and incomplete data", () =>
        {
            var bytes = File.ReadAllBytes(Path.Combine(args[0], $"{name}-collision-0.orcl"));
            Reject<InvalidDataException>(() => RoomCollision.Read(new MemoryStream(bytes), game, AtVariant(catalog, 1)));
            Reject<InvalidDataException>(() => RoomCollision.Read(new MemoryStream(bytes[..^1]), game, AtVariant(catalog, 0)));
            Reject<InvalidDataException>(() => RoomCollision.Read(new MemoryStream([.. bytes, 0]), game, AtVariant(catalog, 0)));
        }));
    }
}

if (flags.Contains("--boundaries"))
{
    foreach (var game in new[] { Game.Ages, Game.Seasons })
    {
        checks.Add(($"{game}: 27,000 original dry-land boundary results", () =>
        {
            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            foreach (var large in new[] { false, true })
            {
                var right = large ? 234 : 154;
                var bottom = large ? 169 : 121;
                foreach (var x in new[] { 5, 6, 80, right, right + 1 })
                foreach (var y in new[] { 5, 6, 64, bottom, bottom + 1 })
                foreach (var angle in new byte[] { 0, 4, 8, 12, 16, 20, 24, 28, 255 })
                foreach (var delay in new byte[] { 0, 1, 2 })
                foreach (var room in new byte[] { 0x30, 0x38, 0x3d, 0xd8 })
                foreach (var gates in new[] { 0, 1, 3, 5, 9 })
                {
                    var position = new WalkingPosition((ushort)((x << 8) | 0xa6), (ushort)((y << 8) | 0x53));
                    var frame = RoomBoundary.Check(game, room, large, (gates & 1) != 0,
                        position, angle, delay, (gates & 2) == 0, (gates & 4) != 0, (gates & 8) != 0);
                    writer.Write(frame.Position.Y);
                    writer.Write(frame.Position.X);
                    writer.Write(frame.Delay);
                    writer.Write(frame.Request is { } edge ? (byte)edge : (byte)0x7f);
                    writer.Write(frame.Request is null ? (byte)2 : (byte)3);
                    writer.Write(frame.Request is null ? (byte)1 : (byte)4);
                }
            }

            Equal(27_000 * 8L, trace.Length);
            CheckTrace(trace, game == Game.Ages
                ? "e2a34351fc1ce8e82ba63c31ee2ffe75e29fb57ce0b30fc04010489e6ff99559"
                : "4b9c7458c1c0508de0f7e746f517d6fc13086e9b2da2df49b3cc8b29ddc3b5fb");
        }));
    }
}

if (flags.Contains("--temple-crossing"))
{
    checks.Add(("Seasons: east destination pack matches the original room loader", () =>
    {
        var catalog = ParseEntries(File.ReadAllBytes(Path.Combine(args[0], "seasons.orad")), Game.Seasons);
        var destination = catalog.TempleRemainsEast();
        Equal(new LayoutAddress(0, 0x15), destination.Layout);
        Equal(catalog.TempleRemains(Season.Spring, false).Tileset, destination.Tileset);
        using var graphics = File.OpenRead(Path.Combine(args[0], "seasons-bg-8.orbg"));
        using var collision = File.OpenRead(Path.Combine(args[0], "seasons-collision-8.orcl"));
        var image = RoomBackground.Read(graphics, Game.Seasons, destination).RenderRgb();
        var room = RoomCollision.Read(collision, Game.Seasons, destination);
        Equal("1B0B34FFD63C658503173AC822072C1105BF49283AFA9BACA882F7D5714D7707",
            Convert.ToHexString(SHA256.HashData(image)));
        Equal("B9426A6A61B857A6AF7BB046254FF6883C2F2917819CD1227EB346C4D89F1851",
            Convert.ToHexString(SHA256.HashData(room.Tiles)));
        Equal(true, GroundWalking.IsOrdinaryGround(new(0x0980, 0x3880), room.Tiles));
    }));

    checks.Add(("Seasons: both 47-tick scroll traces match native phases and arrival", () =>
    {
        foreach (var direction in new[] { ScreenEdge.Right, ScreenEdge.Left })
        {
            var right = direction == ScreenEdge.Right;
            var start = new WalkingPosition(right ? (ushort)0x9a80 : (ushort)0x0680, 0x3880);
            Equal(new SmallRoomScrollFrame(right ? (byte)0 : (byte)160, start, 3, 8), SmallRoomScroll.AtTick(start, 0, direction));
            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            for (var tick = 1; tick <= SmallRoomScroll.Duration; tick++)
            {
                var frame = SmallRoomScroll.AtTick(start, tick, direction);
                writer.Write(frame.CameraX);
                writer.Write(frame.Position.Y);
                writer.Write(frame.Position.X);
                writer.Write(frame.State);
                writer.Write(frame.ScrollMode);
                Equal(tick == SmallRoomScroll.Duration, frame.IsComplete);
            }

            CheckTrace(trace, right
                ? "6eb4e152d0ce0325c10f5aeb72fe647ac59798a25c599f7949a0b68ceee42799"
                : "9b7dbd394bfa8a42cfeab1508dc00fcbfe637be341f5f00071a4a31886739caa");
        }
    }));

    checks.Add(("Seasons: held input follows the native approaches and control resumes after each scroll", () =>
    {
        var simulation = LoadTempleWithTerrain(args[0]);

        foreach (var direction in new[] { ScreenEdge.Right, ScreenEdge.Left })
        {
            var right = direction == ScreenEdge.Right;
            using var approach = new MemoryStream();
            using var writer = new BinaryWriter(approach);
            for (var tick = 0; tick < (right ? 5 : 4); tick++)
            {
                simulation.Tick(right ? DPad.Right : DPad.Left);
                writer.Write(simulation.Position.Y);
                writer.Write(simulation.Position.X);
                writer.Write(simulation.Scrolling is null ? (byte)1 : (byte)4);
            }

            CheckTrace(approach, right
                ? "a47a5ea63b937d39266be85e384b048e3f4d92fc78249641c00b0689aaefdc02"
                : "7b8a7ba45252bba1d31597a5bd07ed2c503806a12ea733d9cd7de68b30e29e05");
            Equal<ScreenEdge?>(direction, simulation.Scrolling);
            for (var tick = 0; tick < SmallRoomScroll.Duration; tick++)
            {
                Equal(right ? TempleRemainsFixture.WestRoom : TempleRemainsFixture.EastRoom, simulation.Room);
                simulation.Tick(tick % 2 == 0 ? DPad.Up : DPad.Down);
            }
            Equal(right ? TempleRemainsFixture.EastRoom : TempleRemainsFixture.WestRoom, simulation.Room);
            Equal<ScreenEdge?>(null, simulation.Scrolling);
            Equal(new WalkingPosition(right ? (ushort)0x0980 : (ushort)0x9780, 0x3880), simulation.Position);
        }

        simulation.Tick(DPad.Left);
        Equal(new WalkingPosition(0x9680, 0x3880), simulation.Position);
        Equal(2, simulation.CompletedCrossings);
    }));
}

if (flags.Contains("--temple-crossing"))
{
    checks.Add(("Seasons: southern destination pack matches the original room loader", () =>
    {
        var catalog = ParseEntries(File.ReadAllBytes(Path.Combine(args[0], "seasons.orad")), Game.Seasons);
        var destination = catalog.TempleRemainsSouth();
        Equal(new LayoutAddress(0, 0x24), destination.Layout);
        Equal(catalog.TempleRemains(Season.Spring, false).Tileset, destination.Tileset);
        using var graphics = File.OpenRead(Path.Combine(args[0], "seasons-bg-9.orbg"));
        using var collision = File.OpenRead(Path.Combine(args[0], "seasons-collision-9.orcl"));
        var image = RoomBackground.Read(graphics, Game.Seasons, destination).RenderRgb();
        var room = RoomCollision.Read(collision, Game.Seasons, destination);
        Equal("2F07B155F77A907B9FDD621EFCCDD73AE39B56AD4248A56A75B478533868ECC6",
            Convert.ToHexString(SHA256.HashData(image)));
        Equal("AB8A282CA2C73AD388DAB53FF59E44B43E9798D64AD56E36B56B65115FE33E7F",
            Convert.ToHexString(SHA256.HashData(room.Tiles)));
        Equal(true, GroundWalking.IsOrdinaryGround(new(0x6880, 0x0900), room.Tiles));
    }));

    checks.Add(("Seasons: both 39-tick vertical scrolls match native camera and position", () =>
    {
        foreach (var direction in new[] { ScreenEdge.Down, ScreenEdge.Up })
        {
            var down = direction == ScreenEdge.Down;
            var start = new WalkingPosition(0x6880, down ? (ushort)0x7900 : (ushort)0x0600);
            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            var duration = SmallRoomScroll.DurationFor(direction);
            Equal(39, duration);
            for (var tick = 1; tick <= duration; tick++)
            {
                var frame = SmallRoomScroll.AtTick(start, tick, direction);
                writer.Write(unchecked((byte)(frame.CameraY - 16))); // SCY includes the native HUD offset.
                writer.Write(frame.Position.Y);
                writer.Write(frame.Position.X);
                writer.Write(frame.State);
                writer.Write(frame.ScrollMode);
                Equal(tick == duration, frame.IsComplete);
            }
            CheckTrace(trace, down
                ? "c8d4636136bae7174eb7ad7c1160204cc2177f0226ccd44cd162ab20b1f359af"
                : "07cd60edd5308cfa01a1d72da50cb4609d578f060aecf898ea9d8e99c99fad95");
        }
    }));

    checks.Add(("Seasons: actual staircase route crosses south and returns to the west room", () =>
    {
        var walk = LoadTempleWithTerrain(args[0], includeSouth: true);
        for (var tick = 0; tick < 46; tick++)
            walk.Tick(DPad.Left);
        for (var tick = 0; tick < 78; tick++)
            walk.Tick(DPad.Down);
        Equal(new WalkingPosition(0x6880, 0x7700), walk.Position);

        foreach (var direction in new[] { ScreenEdge.Down, ScreenEdge.Up })
        {
            var down = direction == ScreenEdge.Down;
            using var approach = new MemoryStream();
            using var writer = new BinaryWriter(approach);
            for (var tick = 0; tick < (down ? 3 : 4); tick++)
            {
                walk.Tick(down ? DPad.Down : DPad.Up);
                writer.Write(walk.Position.Y);
                writer.Write(walk.Position.X);
                writer.Write(walk.Scrolling is null ? (byte)1 : (byte)4);
            }
            CheckTrace(approach, down
                ? "39938c4e2f589211331d3ec2e4e5453e97a4a66424a0071d0bfbff63ceee820d"
                : "be31968058165738d82fb83a7e5c27f95e2d9fd7f89304bddcfa70f96ed57cd0");
            Equal<ScreenEdge?>(direction, walk.Scrolling);
            for (var tick = 0; tick < 39; tick++)
                walk.Tick(tick % 2 == 0 ? DPad.Left : DPad.Right);
            Equal(down ? TempleRemainsFixture.SouthRoom : TempleRemainsFixture.WestRoom, walk.Room);
            Equal<ScreenEdge?>(null, walk.Scrolling);
            Equal(new WalkingPosition(0x6880, down ? (ushort)0x0900 : (ushort)0x7600), walk.Position);
            Equal(down ? 128 : 0, walk.CameraY);
        }

        walk.Tick(DPad.Up);
        Equal(new WalkingPosition(0x6880, 0x7500), walk.Position);
        Equal(2, walk.CompletedCrossings);
    }));
}

if (flags.Contains("--temple-enemy"))
{
    checks.Add(("The fixed Darknut pair shares native actor order and RNG", () => DarknutGroupChecks.Verify(args[0])));
    checks.Add(("Native Sword Masked Moblin patrol and chase use the shared sword gait", () => SwordMoblinMotionChecks.Verify(args[0])));
    checks.Add(("Fixed item producers share native admission, drop allocation and RNG", () => TileDropProducerChecks.Verify(args[0])));
    var captured = File.ReadAllBytes(Path.Combine(args[0], "seasons-temple-darknut.orde"));
    checks.Add(("Native Darknut slot, initial body and sword, and winter exclusion match", () =>
    {
        using var pack = new MemoryStream(captured, writable: false);
        var actors = DarknutCapture.Read(pack, TempleRemainsFixture.SouthRoom);
        var expected = new DarknutSpawn(1, 0x48, 1, 0x18, 0x68, 0, 8, 2);
        foreach (var season in new[] { Season.Spring, Season.Summer, Season.Autumn })
            Equal<DarknutSpawn?>(expected, actors.VisibleIn(TempleRemainsFixture.SouthRoom, season, scrolling: false));
        Equal<DarknutSpawn?>(null, actors.VisibleIn(TempleRemainsFixture.SouthRoom, Season.Winter, scrolling: false));
        Equal("EE189E60AC3348A8C1A7EFD2A7ECF427652AC966082E57163895777865AA1516",
            Convert.ToHexString(SHA256.HashData(actors.RenderRgba())));
    }));

    checks.Add(("Only the southern room shows the Darknut and re-entering restores it", () =>
    {
        using var pack = new MemoryStream(captured, writable: false);
        var actors = DarknutCapture.Read(pack, TempleRemainsFixture.SouthRoom);
        var walk = LoadTempleWithTerrain(args[0], includeSouth: true);
        DarknutSpawn? Visible() => actors.VisibleIn(walk.Room, Season.Spring, walk.Scrolling.HasValue);
        Equal<DarknutSpawn?>(null, Visible());
        for (var tick = 0; tick < 46; tick++)
            walk.Tick(DPad.Left);
        for (var tick = 0; tick < 81; tick++)
            walk.Tick(DPad.Down);
        Equal<ScreenEdge?>(ScreenEdge.Down, walk.Scrolling);
        Equal<DarknutSpawn?>(null, Visible());
        for (var tick = 0; tick < 39; tick++)
            walk.Tick(DPad.None);
        var firstArrival = Visible();
        Equal<DarknutSpawn?>(new DarknutSpawn(1, 0x48, 1, 0x18, 0x68, 0, 8, 2), firstArrival);
        for (var tick = 0; tick < 4; tick++)
            walk.Tick(DPad.Up);
        Equal<ScreenEdge?>(ScreenEdge.Up, walk.Scrolling);
        Equal<DarknutSpawn?>(null, Visible());
        for (var tick = 0; tick < 39; tick++)
            walk.Tick(DPad.None);
        Equal<DarknutSpawn?>(null, Visible());
        for (var tick = 0; tick < 4; tick++)
            walk.Tick(DPad.Down);
        Equal<ScreenEdge?>(ScreenEdge.Down, walk.Scrolling);
        for (var tick = 0; tick < 39; tick++)
            walk.Tick(DPad.None);
        Equal(firstArrival, Visible());
    }));

    checks.Add(("All eight Darknut body-and-sword frames match native PPU output", () =>
    {
        using var pack = new MemoryStream(captured, writable: false);
        var actors = DarknutCapture.Read(pack, TempleRemainsFixture.SouthRoom);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (var direction = 0; direction < 4; direction++)
        for (var pose = 0; pose < 2; pose++)
            hash.AppendData(actors.RenderRgba(direction, pose));
        Equal("159A24F66960317AD5DD952AB53F235AF40465C0F86343C80964263085091ED4",
            Convert.ToHexString(hash.GetHashAndReset()));
    }));

    checks.Add(("The generic Darknut matches native admission, patrol and pursuit", () =>
    {
        using var pack = new MemoryStream(captured, writable: false);
        var actors = DarknutCapture.Read(pack, TempleRemainsFixture.SouthRoom);
        var address = new LayoutAddress(0, TempleRemainsFixture.SouthRoom);
        using var objectPack = File.OpenRead(Path.Combine(args[0], "seasons.orob"));
        var objects = RoomObjectCatalog.Read(objectPack, Game.Seasons);
        using var motionPack = File.OpenRead(Path.Combine(args[0], "seasons.orfl"));
        var motion = ActorMotion.Read(motionPack, Game.Seasons);
        var catalog = ParseEntries(File.ReadAllBytes(Path.Combine(args[0], "seasons.orad")), Game.Seasons);
        using var collision = File.OpenRead(Path.Combine(args[0], "seasons-collision-9.orcl"));
        var room = RoomCollision.Read(collision, Game.Seasons, catalog.TempleRemainsSouth());
        RoomEnemyActors Admit(Season season, byte defeated = 0) => RoomEnemyActors.Admit(address,
            objects.Select(address.Group, address.Index, (byte)season), motion, room, new OracleRandom(0x1234), defeated: defeated, darknut: actors);
        Equal<DarknutPatrol?>(null, Admit(Season.Winter).Darknuts.SingleOrDefault());
        Equal<DarknutPatrol?>(null, Admit(Season.Spring, defeated: 1 << 2).Darknuts.SingleOrDefault());
        Equal<int?>(1, Admit(Season.Spring, defeated: 1 << 2).EnemyCount);
        foreach (var (target, digest) in new[]
        {
            (new WalkingPosition(0x6800, 0x0900), "fd776156d0239c062221624d3467438c3b13cca58656600821b0fbb7a30f3d4a"),
            (new WalkingPosition(0x3000, 0x6900), "6eb4c729e5c18d7c78178691d0a79bb0d16bf68045b18ad05a14084b42c976d8"),
        })
        {
            var visit = Admit(Season.Spring);
            var patrol = visit.Darknuts.SingleOrDefault() ?? throw new InvalidDataException("The native Darknut was not admitted from the room objects.");
            Equal(new WalkingPosition(0x1800, 0x6800), patrol.Position);
            Equal<int?>(2, visit.EnemyCount);
            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            for (var tick = 1; tick <= 384; tick++)
            {
                visit.Tick(tick, target);
                writer.Write(patrol.Position.Y);
                writer.Write(patrol.Position.X);
                writer.Write((byte)patrol.State);
                writer.Write((byte)patrol.Countdown);
                writer.Write((byte)patrol.ChaseCooldown);
                writer.Write((byte)patrol.Direction);
                writer.Write((byte)patrol.Angle);
                writer.Write((byte)patrol.PoseTicks);
                writer.Write((byte)patrol.Frame);
                writer.Write(patrol.RngState);
            }
            CheckTrace(trace, digest);
        }
    }));

    checks.Add(("The shared room applies admitted Darknut contact once", () =>
    {
        const Game game = Game.Seasons;
        var address = new LayoutAddress(0, TempleRemainsFixture.SouthRoom);
        using var actorPack = new MemoryStream(captured, writable: false);
        var darknut = DarknutCapture.Read(actorPack);
        using var objects = File.OpenRead(Path.Combine(args[0], "seasons.orob"));
        var catalog = RoomObjectCatalog.Read(objects, game);
        var rows = catalog.Select(address.Group, address.Index, (byte)Season.Spring).ToArray();
        using var tilesetPack = File.OpenRead(Path.Combine(args[0], "seasons.orat"));
        var choice = RoomTilesetCatalog.Read(tilesetPack, game).SeasonsRoom(address.Group, address.Index, Season.Spring);
        using var layouts = File.OpenRead(Path.Combine(args[0], "seasons.orly"));
        var layout = LayoutPack.Read(layouts, game).Get(choice.Layout);
        using var properties = File.OpenRead(Path.Combine(args[0], $"seasons-metatiles-{MetatileProperties.Key(choice)}.ormt"));
        var (collision, terrain) = MetatileProperties.Read(properties, game, choice).Compose(layout, false);
        using var walking = File.OpenRead(Path.Combine(args[0], "seasons.orwk"));
        using var edges = File.OpenRead(Path.Combine(args[0], "seasons.orst"));
        using var warps = File.OpenRead(Path.Combine(args[0], "seasons.orwp"));
        using var motionPack = File.OpenRead(Path.Combine(args[0], "seasons.orfl"));
        var motion = ActorMotion.Read(motionPack, game);
        var ground = new LogicalRoomGround(address, choice.Tileset, collision, terrain);
        var walk = new LogicalRoomWalk(GroundWalking.Read(walking, game), OverworldEdges.Read(edges, game), WarpCatalog.Read(warps, game),
            _ => null, ground, new(0x1880, 0x6880));
        walk.EnableEnemies((_, _, defeated) => RoomEnemyActors.Admit(address, rows, motion, collision, new OracleRandom(0),
            defeated: defeated, darknut: darknut), default);
        walk.Tick(DPad.None);
        Equal(12, walk.Vitality.Health);
        Equal((byte)0xf8, walk.Vitality.PendingDamage);
        walk.Tick(DPad.None);
        Equal(8, walk.Vitality.Health);
    }));

    checks.Add(("Darknut body, sword, overlap priority and miss match 200 native ticks", () =>
    {
        using var pack = new MemoryStream(captured, writable: false);
        var actors = DarknutCapture.Read(pack, TempleRemainsFixture.SouthRoom);
        var spawn = actors.VisibleIn(TempleRemainsFixture.SouthRoom, Season.Spring, scrolling: false)!.Value;
        var catalog = ParseEntries(File.ReadAllBytes(Path.Combine(args[0], "seasons.orad")), Game.Seasons);
        using var collision = File.OpenRead(Path.Combine(args[0], "seasons-collision-9.orcl"));
        using var walking = File.OpenRead(Path.Combine(args[0], "seasons.orwk"));
        var room = RoomCollision.Read(collision, Game.Seasons, catalog.TempleRemainsSouth());
        var motion = GroundWalking.Read(walking, Game.Seasons);
        foreach (var (name, x, y, digest) in new[]
        {
            ("body", 10, 4, "bc3259e8ebdc229864ef938783b66e848213c6d9e36c7d5568d047e7b3432aad"),
            ("sword", 4, -15, "e1bc0cc93c022719ebe8d608da50f4f707388632dd71d5c1bd4ea60025448a6f"),
            ("overlap", 4, -6, "5170432ca129ee0336fce07f70a4d47ca6623165ce74ecc70b464229fcc8436b"),
            ("miss", 12, 0, "72328b8efca36ad3489c98a6737f2b333366baaa49d9294217ed2dae647ce64f"),
        })
        {
            var enemy = actors.CreatePatrol(spawn, room, seed: 0);
            enemy.Tick(default);
            var position = new WalkingPosition((ushort)(((spawn.X + x) << 8) | 0x80),
                (ushort)(((spawn.Y + y) << 8) | 0x80));
            var vitality = new LinkVitality();
            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            for (var tick = 0; tick < 50; tick++)
            {
                vitality.BeginTick();
                position = vitality.ApplyKnockback(motion, position, motion.ScanWalls(position, room.Tiles));
                if (enemy.ContactWith(position) is { } hit)
                    vitality.QueueHit(hit);
                writer.Write(position.Y);
                writer.Write(position.X);
                writer.Write((byte)vitality.Health);
                writer.Write(vitality.PendingDamage);
                writer.Write((byte)vitality.Invulnerability);
                writer.Write(vitality.KnockbackAngle);
                writer.Write((byte)vitality.Knockback);
            }
            Equal($"{name}:{digest}", $"{name}:{Convert.ToHexString(SHA256.HashData(trace.ToArray())).ToLowerInvariant()}");
        }
    }));

    checks.Add(("Darknut capture rejects another room and malformed bytes", () =>
    {
        var wrongRoom = (byte[])captured.Clone();
        wrongRoom[6] = 0x15;
        foreach (var bytes in new[] { wrongRoom, captured[..^1], [.. captured, (byte)0] })
        {
            using var stream = new MemoryStream(bytes, writable: false);
            Reject<InvalidDataException>(() => DarknutCapture.Read(stream, TempleRemainsFixture.SouthRoom));
        }
    }));
}

if (flags.Contains("--link-swing"))
{
    checks.Add(("A sword grant occupies native B first and only uses its equipped button", ItemInventoryChecks.Verify));
    checks.Add(("All 16 Seasons Link-and-sword poses match the original PPU", () =>
    {
        using var pack = File.OpenRead(Path.Combine(args[0], "seasons-link-swing.orsw"));
        var artwork = LinkSwordArtwork.Read(pack);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (var direction = 0; direction < 4; direction++)
        for (var phase = 0; phase < 4; phase++)
            hash.AppendData(artwork.RenderRgba(direction, phase));
        Equal("2203DEDCFAF72922B30C1880F6410C3144AF3771920738BD77F7210012FE0237",
            Convert.ToHexString(hash.GetHashAndReset()));
    }));
    checks.Add(("Link’s sword taps, redirect, motion lock and recovery match 46 native ticks", () =>
    {
        var walk = LoadTempleWithTerrain(args[0], initialPosition: new WalkingPosition(0x6800, 0x3800));
        using var trace = new MemoryStream();
        using var writer = new BinaryWriter(trace);
        for (var tick = 0; tick < 46; tick++)
        {
            var buttons = tick == 0 ? DPad.Down : tick < 23 ? DPad.Up : DPad.Right;
            walk.Tick(buttons, swordHeld: tick is 0 or 5 or 23);
            writer.Write(walk.Position.Y);
            writer.Write(walk.Position.X);
            writer.Write((byte)walk.Facing);
            writer.Write(walk.Sword.Active ? (byte)walk.Sword.Phase : (byte)0xff);
            writer.Write((byte)walk.Sword.TicksRemaining);
            writer.Write((byte)(walk.Sword.Active ? 1 : 0));
        }
        CheckTrace(trace, "7f7421ac432cb30c0b08f0eda80917e5981ca2de91529c9a3e80d4d7a7c16bff");
    }));
    checks.Add(("Darknut guard clash and rear damage match native recoil and health", () =>
    {
        using var bladePack = File.OpenRead(Path.Combine(args[0], "seasons-link-swing.orsw"));
        var artwork = LinkSwordArtwork.Read(bladePack);
        using var enemyPack = File.OpenRead(Path.Combine(args[0], "seasons-temple-darknut.orde"));
        var actors = DarknutCapture.Read(enemyPack, TempleRemainsFixture.SouthRoom);
        var catalog = ParseEntries(File.ReadAllBytes(Path.Combine(args[0], "seasons.orad")), Game.Seasons);
        using var collision = File.OpenRead(Path.Combine(args[0], "seasons-collision-9.orcl"));
        var room = RoomCollision.Read(collision, Game.Seasons, catalog.TempleRemainsSouth());
        var spawn = actors.VisibleIn(TempleRemainsFixture.SouthRoom, Season.Spring, scrolling: false)!.Value with { X = 0x40 };
        foreach (var (front, expected) in new[]
        {
            (true, "b55bf849aae43b4833fb37a6dd25b8316336c396827f6d1b209a68067176ded5"),
            (false, "81e31de20e797eed7a70be0d64c5981bad3f7c297277b37182d9871e43aec772"),
        })
        {
            var walk = LoadTempleWithTerrain(args[0], includeSouth: true,
                initialPosition: new WalkingPosition(front ? (ushort)0x5100 : (ushort)0x2f00, 0x6800),
                initialRoom: TempleRemainsFixture.SouthRoom);
            var actor = actors.CreatePatrol(spawn, room, seed: 8);
            actor.Tick(walk.Position);
            Equal(1, actor.Direction);
            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            for (var tick = 0; tick < 16; tick++)
            {
                walk.Tick(tick == 0 ? (front ? DPad.Left : DPad.Right) : DPad.None, swordHeld: tick == 0);
                walk.UpdateWeapon();
                actor.TickRecoil();
                walk.ResolveSword(artwork, actor);
                writer.Write(walk.Position.Y);
                writer.Write(walk.Position.X);
                writer.Write(walk.Vitality.KnockbackAngle);
                writer.Write((byte)walk.Vitality.Knockback);
                writer.Write(actor.Position.Y);
                writer.Write(actor.Position.X);
                writer.Write((byte)actor.Health);
                writer.Write((byte)actor.Protection);
                writer.Write((byte)actor.KnockbackAngle);
                writer.Write((byte)actor.KnockbackTicks);
            }
            CheckTrace(trace, expected);
        }
    }));
    checks.Add(("Lethal Darknut recoil, smoke, and room re-entry match the native trace", () =>
    {
        using var bladePack = File.OpenRead(Path.Combine(args[0], "seasons-link-swing.orsw"));
        var artwork = LinkSwordArtwork.Read(bladePack);
        using var enemyPack = File.OpenRead(Path.Combine(args[0], "seasons-temple-darknut.orde"));
        var actors = DarknutCapture.Read(enemyPack, TempleRemainsFixture.SouthRoom);
        var catalog = ParseEntries(File.ReadAllBytes(Path.Combine(args[0], "seasons.orad")), Game.Seasons);
        using var collision = File.OpenRead(Path.Combine(args[0], "seasons-collision-9.orcl"));
        var room = RoomCollision.Read(collision, Game.Seasons, catalog.TempleRemainsSouth());
        var spawn = actors.VisibleIn(TempleRemainsFixture.SouthRoom, Season.Spring, scrolling: false)!.Value;
        var walk = LoadTempleWithTerrain(args[0], includeSouth: true, initialPosition: new WalkingPosition(0x2f00, 0x6800),
            initialRoom: TempleRemainsFixture.SouthRoom);
        var actor = actors.CreateDefeatFixture(spawn, room);
        actor.Tick(walk.Position);
        var history = new RoomKillHistory();
        history.Visit(walk.Room);
        using var trace = new MemoryStream();
        using var writer = new BinaryWriter(trace);
        for (var tick = 0; tick < 41; tick++)
        {
            walk.Tick(tick == 0 ? DPad.Right : DPad.None, swordHeld: tick == 0);
            walk.UpdateWeapon();
            actor.TickRecoil();
            walk.ResolveSword(artwork, actor);
            Equal(0, walk.Vitality.Knockback);
            if (actor.PuffAge == 0)
                history.RecordKill(walk.Room, spawn.Placement);

            writer.Write((byte)actor.Health);
            writer.Write((byte)actor.KnockbackTicks);
            writer.Write(!actor.Removed);
            writer.Write((byte)(actor.PuffFrame ?? 0xff));
            writer.Write(actor.PuffFrame.HasValue ? (byte)actor.PuffPalette(tick) : (byte)0xff);
            // The producer stays active; the native room count includes the
            // Darknut until either its living slot or its smoke is gone.
            writer.Write(!actor.Removed || actor.PuffFrame.HasValue ? (byte)2 : (byte)1);
            writer.Write(actor.Removed ? (ushort)0 : actor.Position.Y);
            writer.Write(actor.Removed ? (ushort)0 : actor.Position.X);
            writer.Write(actor.PuffFrame.HasValue ? actor.Position.Y : (ushort)0);
            writer.Write(actor.PuffFrame.HasValue ? actor.Position.X : (ushort)0);
        }
        foreach (var next in new byte[] { 0x14, 0x24, 0x14, 0x15, 0x25, 0x34, 0x35, 0x36, 0x37, 0x38, 0x24 })
        {
            history.Visit(next);
            if (next == TempleRemainsFixture.SouthRoom)
                writer.Write(!history.WasKilled(next, spawn.Placement));
        }
        CheckTrace(trace, "774377b03fe7f3d873958e4040ea7adcbbd39bf5ac63eee27450b6eab29a039c");
    }));
    checks.Add(("All Seasons death-puff frames match native PPU output", () =>
    {
        var data = File.ReadAllBytes(Path.Combine(args[0], "seasons-temple-defeat.ordp"));
        using var pack = new MemoryStream(data);
        var art = DeathPuffArtwork.Read(pack);
        Equal("272ea76df886b75695504b5d966df503d0625f5d451da9f0784143a8db23a6c5",
            Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant());
        for (var frame = 0; frame < DeathPuffArtwork.FrameCount; frame++)
        for (var palette = 0; palette < 2; palette++)
            Equal(true, art.RenderRgba(frame, palette).Any(value => value != 0));
    }));
    checks.Add(("Holding the preview swing button does not create repeated taps", () =>
    {
        var walk = LoadTempleWithTerrain(args[0], initialPosition: new WalkingPosition(0x6800, 0x3800));
        for (var tick = 0; tick < 35; tick++)
        {
            walk.Tick(DPad.None, swordHeld: true);
            Equal(tick < 17, walk.Sword.Active);
        }
        walk.Tick(DPad.None);
        walk.Tick(DPad.None, swordHeld: true);
        Equal(true, walk.Sword.Active);
    }));
}

var failures = 0;
foreach (var (name, check) in checks)
{
    try
    {
        check();
        Console.WriteLine($"PASS {name}");
    }
    catch (Exception error)
    {
        failures++;
        Console.Error.WriteLine($"FAIL {name}: {error}");
    }
}

Console.WriteLine($"{checks.Count - failures}/{checks.Count} checks passed");
return failures == 0 ? 0 : 1;

static TempleRemainsFixture LoadTempleWithTerrain(string directory, bool includeSouth = false, WalkingPosition? initialPosition = null,
    byte initialRoom = TempleRemainsFixture.WestRoom)
{
    var catalog = ParseEntries(File.ReadAllBytes(Path.Combine(directory, "seasons.orad")), Game.Seasons);
    using var walking = File.OpenRead(Path.Combine(directory, "seasons.orwk"));
    using var west = File.OpenRead(Path.Combine(directory, "seasons-collision-0.orcl"));
    using var east = File.OpenRead(Path.Combine(directory, "seasons-collision-8.orcl"));
    using var westTerrain = File.OpenRead(Path.Combine(directory, "seasons-terrain-0.ortr"));
    using var eastTerrain = File.OpenRead(Path.Combine(directory, "seasons-terrain-8.ortr"));
    var start = catalog.TempleRemains(Season.Spring, lava: false);
    var destination = catalog.TempleRemainsEast();
    var southern = catalog.TempleRemainsSouth();
    using var southCollision = includeSouth ? File.OpenRead(Path.Combine(directory, "seasons-collision-9.orcl")) : null;
    using var southTerrain = includeSouth ? File.OpenRead(Path.Combine(directory, "seasons-terrain-9.ortr")) : null;
    using var edges = File.OpenRead(Path.Combine(directory, "seasons.orst"));
    using var warps = File.OpenRead(Path.Combine(directory, "seasons.orwp"));
    return new TempleRemainsFixture(GroundWalking.Read(walking, Game.Seasons),
        OverworldEdges.Read(edges, Game.Seasons), WarpCatalog.Read(warps, Game.Seasons),
        new(start.Layout, start.Tileset, RoomCollision.Read(west, Game.Seasons, start), RoomTerrain.Read(westTerrain, Game.Seasons, start)),
        new(destination.Layout, destination.Tileset, RoomCollision.Read(east, Game.Seasons, destination), RoomTerrain.Read(eastTerrain, Game.Seasons, destination)),
        southCollision is null || southTerrain is null ? null : new(southern.Layout, southern.Tileset,
            RoomCollision.Read(southCollision, Game.Seasons, southern), RoomTerrain.Read(southTerrain, Game.Seasons, southern)),
        initialPosition: initialPosition, initialRoom: initialRoom);
}

static void CheckPack(byte[] bytes, Game game, int count, string sha256)
{
    Equal(sha256, Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
    var pack = Parse(bytes, game);
    Equal(count, pack.Count);
    using var written = new MemoryStream();
    pack.Write(written);
    if (!written.ToArray().AsSpan().SequenceEqual(bytes))
        throw new Exception("Pack did not round-trip byte for byte.");
}

static LayoutPack Parse(byte[] bytes, Game game)
{
    using var stream = new MemoryStream(bytes, writable: false);
    return LayoutPack.Read(stream, game);
}

static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new Exception($"Expected {expected}; received {actual}.");
}

static void Reject<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new Exception($"Expected {typeof(T).Name}.");
}


static RoomEntryCatalog ParseEntries(byte[] bytes, Game game)
{
    using var stream = new MemoryStream(bytes, writable: false);
    return RoomEntryCatalog.Read(stream, game);
}

static void CheckEntry(RoomEntry entry, LayoutAddress address, string tilesetBytes)
{
    Equal(address, entry.Layout);
    Equal(TilesetFields.Decode(Convert.FromHexString(tilesetBytes)), entry.Tileset);
}


static void WriteWalkFrame(BinaryWriter writer, WalkingFrame frame, bool includeWalls)
{
    writer.Write(frame.Position.Y);
    writer.Write(frame.Position.X);
    writer.Write(frame.MovedAxes);
    if (includeWalls)
        writer.Write(frame.AdjacentWalls);
}

static void CheckTrace(MemoryStream trace, string expected) =>
    Equal(expected, Convert.ToHexString(SHA256.HashData(trace.ToArray())).ToLowerInvariant());

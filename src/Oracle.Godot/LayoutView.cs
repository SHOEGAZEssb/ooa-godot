using Godot;
using Oracle.Core;
using System.Globalization;
using System.Security.Cryptography;

namespace Oracle.Desktop;

/// <summary>Application entry point and composition of shared room views.</summary>
public partial class LayoutView : Node2D
{
    private RoomLayout? _layout;
    private ImageTexture? _background;
    private LayoutAddress _address;
    private LayoutAddress? _logicalAddress;
    private bool _assembledBackground;
    private Game _game;
    private bool _startupPlay;

    public override void _Ready() => OpenSafely(() => Launch(OS.GetCmdlineUserArgs()));

    private void Launch(string[] args)
    {
        var request = LaunchArguments.Parse(args);
        switch (request.Route)
        {
            case LaunchRoute.SelectGame:
                ShowGameSelector();
                break;
            case LaunchRoute.StartGame:
                StartGame(request.Game, request.VerifyAudio);
                break;
            case LaunchRoute.Diagnostic:
                _game = request.Game;
                var router = new LayoutDiagnosticRouter(_game, preview => AddChild(preview), OpenPack,
                    LoadBackground, (source, index) => NativeTextbox.Read(source, index), ReadGroundDropArt);
                if (router.Open(args) is { } room)
                    OpenRoom(RoomOpeningOptions.Parse(_game, room.Arguments, room.Options), request.VerifyAudio);
                break;
        }
    }

    private void ShowGameSelector()
    {
        var selector = new GameSelectorView();
        var saves = ProjectSettings.GlobalizePath("user://clean-room-startup-v1");
        var ages = new StartupSaveDirectory(saves, Game.Ages);
        var seasons = new StartupSaveDirectory(saves, Game.Seasons);
        selector.Initialize(OpenStartupPack, game => game == Game.Ages ? ages : seasons);
        selector.GameSelected += game =>
        {
            selector.QueueFree();
            OpenSafely(() => StartGame(game, verifyAudio: false));
        };
        AddChild(selector);
    }

    private void StartGame(Game game, bool verifyAudio)
    {
        _game = game;
        HandheldDisplay.Fit(GetWindow());
        var startup = new StartupHost { TextureFilter = TextureFilterEnum.Nearest };
        var directory = ProjectSettings.GlobalizePath("user://clean-room-startup-v1");
        startup.Initialize(game, OpenStartupPack, TryOpenPack,
            new StartupSaveDirectory(directory, game), verifyAudio);
        startup.PlayRequested += (presentation, startupFile) =>
        {
            startup.QueueFree();
            OpenSafely(() => OpenRoom(RoomOpeningOptions.ForSession(presentation.Landing), verifyAudio, presentation, startupFile));
        };
        AddChild(startup);
    }

    private void OpenSafely(Action launch)
    {
        try
        {
            launch();
        }
        catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException or InvalidOperationException)
        {
            GD.PushError(error.Message);
            GetTree().Quit(1);
        }
    }

    private void OpenRoom(RoomOpeningOptions options, bool verifyGameplayAudio,
        ProloguePresentation? prologue = null, GameplaySession? session = null)
    {
        if ((prologue is null) != (session is null) || (session is not null && session.Game != _game))
            throw new ArgumentException("Normal gameplay requires a selected session for this game.");
        var diagnostics = new DiagnosticRoomSetup(options, _game, OpenPack, TryOpenPack, OpenStartupPack);
        Action<byte>? textboxAudio = null;
        NativeTextbox ReadTextbox(Stream source, byte expectedIndex, DialogueFont? font = null, string? name = null) =>
            NativeTextbox.Read(source, expectedIndex, font, name, command => textboxAudio?.Invoke(command));

        var gameName = _game.ToString().ToLowerInvariant();
        var landing = prologue?.Landing;
        using var layoutBytes = OpenPack(gameName, "orly");
        var pack = LayoutPack.Read(layoutBytes, _game);

        if (options.Entry is null)
        {
            if (options.PrintedBackground || options.Preview)
                throw new ArgumentException("Background and walking previews require a supported --entry.");
            _address = ParseRoom(options.Logical ?? options.Physical ?? "0000");
            if (options.Logical is not null)
            {
                var playerName = session?.Profile.Name ?? "Link";
                var messageSpeed = session?.Profile.MessageSpeed ?? 2;
                Stream? OpenStoryDialogue(string key)
                {
                    if (messageSpeed != 2 && TryOpenPack($"{key}-speed-{messageSpeed}", "ordg") is { } variant)
                    {
                        if (verifyGameplayAudio)
                            GD.Print($"ORACLE_STORY_TEXT_SPEED {_game} source={key} setting={messageSpeed + 1}");
                        return variant;
                    }
                    return TryOpenPack(key, "ordg");
                }
                using var fontBytes = TryOpenPack(gameName, "ornf");
                var dialogueFont = fontBytes is null ? null : DialogueFont.Read(fontBytes, _game);
                NativeTextbox? ReadStoryText(ushort line) => ReadNamedStoryText(line) ?? ReadPlainStoryText(line);

                NativeTextbox? ReadNamedStoryText(ushort line)
                {
                    using var named = line == 0 || dialogueFont is null ? null :
                        OpenStoryDialogue($"{gameName}-text-{line:x4}-name-{playerName.Length}");
                    return named is null ? null : ReadTextbox(named, (byte)line, dialogueFont, playerName);
                }

                NativeTextbox? ReadPlainStoryText(ushort line)
                {
                    using var normal = line == 0 ? null : OpenStoryDialogue($"{gameName}-text-{line:x4}");
                    return normal is null ? null : ReadTextbox(normal, (byte)line);
                }
                _logicalAddress = _address;
                using var tilesetBytes = OpenPack(gameName, "orat");
                var tilesets = RoomTilesetCatalog.Read(tilesetBytes, _game);
                var season = landing is { } origin && _game == Game.Seasons
                    ? (Season)origin.Variant : options.RequestedSeason;
                using var companionRegion = options.MountedStart is not null && _game == Game.Ages
                    ? OpenPack("ages-companion-tilesets", "orcx") : null;
                var companionTilesets = companionRegion is null ? null : CompanionRegionTilesets.Read(companionRegion);
                var selection = _game == Game.Ages
                    ? companionTilesets?.Select(_address, 12) ?? tilesets.AgesRoom(_address.Group, _address.Index, options.LayoutSwap)
                    : tilesets.SeasonsRoom(_address.Group, _address.Index, season);
                _address = selection.Layout;
                GD.Print($"LOGICAL_ROOM_OK {_game} {options.Logical} layout={_address} mapping=${selection.Tileset.Mapping:x2}");
                if (options.WalkLogical)
                {
                    using var walk = OpenPack(gameName, "orwk");
                    using var link = OpenPack(gameName, "orlw");
                    using var warps = OpenPack(gameName, "orwp");
                    using var edges = OpenPack(gameName, "orst");
                    using var loadRulesPack = TryOpenPack(gameName, "orlr");
                    var loadRules = loadRulesPack is null ? null : RoomLoadRules.Read(loadRulesPack, _game);
                    var assets = new LogicalRoomAssets(_game, pack, tilesets,
                        (name, extension) => TryOpenPack($"{gameName}-{name}", extension),
                        season, options.LayoutSwap, _logicalAddress.Value, loadRules, companionTilesets, 12);
                    assets.BindProgress(address => session?.Resume?.RoomFlagsAt(address) ??
                        (options.SharedAdultTree && address == options.RescuedTownFlagRoom ? (byte)1 : (byte)0),
                        flag => session?.Resume?.HasStoryFlag(flag) == true || options.StoryFlags.Contains(flag));
                    var initial = (options.DirectSideReward ? assets.AdmitSideView(_logicalAddress.Value) : assets.Admit(_logicalAddress.Value))
                        ?? throw new InvalidOperationException("The selected room is unsupported or lacks its native atlas and property packs.");
                    var warpCatalog = WarpCatalog.Read(warps, _game);
                    using var warpTiles = TryOpenPack(gameName, "orws");
                    var warpSurfaces = warpTiles is null ? null : WarpSurfaces.Read(warpTiles, _game);
                    var (fixtureLanding, openingCheck) = diagnostics.ResolveEntry(initial, warpCatalog, warpSurfaces);
                    var play = new LogicalRoomWalkPreview
                    {
                        Position = landing is null ? new(8, 24) : new(0, ProloguePresentation.HudHeight),
                        TextureFilter = TextureFilterEnum.Nearest,
                    };
                    var linkSprite = LinkWalkSprite.Read(link, _game);
                    play.Initialize(_game, initial, assets.Admit, GroundWalking.Read(walk, _game),
                        OverworldEdges.Read(edges, _game), warpCatalog, linkSprite, options.SpawnTile, assets.AdmitSideView,
                        options.RoomSeed, fixtureLanding, fixtureStart: diagnostics.StartPosition(landing, openingCheck), spawnFacing: options.SpawnFacing);
                    if (session is not null)
                        play.BindSession(session);
                    diagnostics.ConfigureEntryPresentation(play, initial.Ground.Address);
                    using var iceMotion = TryOpenPack(gameName, "oric");
                    if (iceMotion is not null)
                        play.EnableImportedIce(IceMotion.Read(iceMotion, _game));
                    diagnostics.ConfigureRoomFixtureArt(play);
                    using var shieldArt = TryOpenPack($"{gameName}-wooden-shield", "orwd");
                    if (shieldArt is not null)
                        play.LoadWoodenShieldArt(shieldArt);
                    assets.BindProgress(play.RoomFlagsAt, flag => options.StoryFlags.Contains(flag) || play.HasStoryFlag(flag));
                    assets.BindSeason(() => play.SceneSeason);
                    using var approachPack = TryOpenPack(gameName, "orac");
                    if (approachPack is not null)
                        play.EnableApproachCues(RoomApproachCue.Read(approachPack, _game), text =>
                        {
                            using var box = TryOpenPack($"{gameName}-text-{text:x4}", "ordg");
                            return box is null ? null : ReadTextbox(box, (byte)text);
                        });
                    using var tileRulePack = TryOpenPack(gameName, "orbk");
                    var tileRules = tileRulePack is null ? null : BreakableTiles.Read(tileRulePack, _game);
                    using var stoneArt = _game == Game.Ages ? TryOpenPack("ages-bracelet-stone", "orbl") : null;
                    using var liftTileArt = TryOpenPack($"{gameName}-dungeon-pot", "orlu");
                    if (tileRules is not null && (stoneArt is not null || liftTileArt is not null))
                    {
                        play.EnableImportedBracelet(linkSprite, tileRules,
                            stoneArt is null ? null : BraceletArtwork.Read(stoneArt),
                            liftTileArt is null ? null : LiftedTileArtwork.Read(liftTileArt, _game));
                    }
                    using var shovelRules = TryOpenPack(gameName, "orsj");
                    using var shovelArt = TryOpenPack($"{gameName}-shovel-north", "orsk");
                    if (shovelRules is not null && tileRules is not null)
                    {
                        play.EnableImportedShovel(ShovelRules.Read(shovelRules, _game), tileRules,
                            shovelArt is null ? null : ShovelArtwork.Read(shovelArt, _game));
                    }
                    using var bombRules = TryOpenPack(gameName, "orbu");
                    using var bombArt = TryOpenPack($"{gameName}-oracle-bomb", "orbv");
                    if (bombRules is not null && tileRules is not null)
                    {
                        play.EnableImportedBombs(OracleBombRules.Read(bombRules, _game), tileRules,
                            bombArt is null ? null : OracleBombArtwork.Read(bombArt, _game));
                        using var breakEdges = TryOpenPack(gameName, "orbe");
                        if (breakEdges is not null)
                            play.EnableDungeonBreakEdges(DungeonBreakEdges.Read(breakEdges, _game));
                    }
                    using var flipperMotion = TryOpenPack(gameName, "orfi");
                    using var flipperArtwork = TryOpenPack($"{gameName}-flippers-east", "orfw");
                    if (flipperMotion is not null)
                    {
                        play.EnableImportedFlippers(FlipperMotion.Read(flipperMotion, _game),
                            flipperArtwork is null ? null : FlipperArtwork.Read(flipperArtwork, _game));
                        using var diveArt = TryOpenPack($"{gameName}-flipper-diving", "orda");
                        if (diveArt is not null)
                            play.EnableImportedDiving(FlipperDiveArtwork.Read(diveArt, _game));
                        using var depthRules = TryOpenPack(gameName, "orde");
                        if (depthRules is not null)
                        {
                            using var mermaidArt = TryOpenPack($"{gameName}-mermaid", "orma");
                            play.EnableDepthTransitions(UnderwaterSurfaceRules.Read(depthRules, _game),
                                mermaidArt is null ? null : MermaidArtwork.Read(mermaidArt));
                        }
                    }
                    using var featherMotion = TryOpenPack(gameName, "orjm");
                    using var featherArtwork = TryOpenPack($"{gameName}-roc-feather-east", "orjf");
                    if (featherMotion is not null)
                    {
                        play.EnableImportedFeather(FeatherMotion.Read(featherMotion, _game),
                            featherArtwork is null ? null : FeatherArtwork.Read(featherArtwork, _game));
                    }
                    using var pegasusMotion = TryOpenPack(gameName, "orpg");
                    using var pegasusArtwork = TryOpenPack($"{gameName}-pegasus-start", "orpx");
                    if (pegasusMotion is not null)
                    {
                        play.EnableImportedPegasus(PegasusMotion.Read(pegasusMotion, _game),
                            pegasusArtwork is null ? null : PegasusStartArtwork.Read(pegasusArtwork, _game));
                    }
                    diagnostics.ConfigureRewardChecks(play);
                    using var worldMapArt = TryOpenPack($"{gameName}-ordinary-overworld", "orov");
                    if (worldMapArt is not null)
                        play.EnableOverworldMap(worldMapArt);
                    using var galeDestinations = TryOpenPack(gameName, "orgt");
                    using var galeArtwork = TryOpenPack($"{gameName}-gale-travel", "orgv");
                    using var galeRules = TryOpenPack(gameName, "oret");
                    if (worldMapArt is not null && galeDestinations is not null && galeArtwork is not null && galeRules is not null)
                        play.EnableImportedGale(GaleTravelCatalog.Read(galeDestinations, _game), EmberSeedRules.Read(galeRules, _game), galeArtwork);
                    using var dungeonFloors = TryOpenPack(gameName, "ordl");
                    using var dungeonMapRules = TryOpenPack(gameName, "ordm");
                    if (dungeonFloors is not null)
                    {
                        var floors = DungeonLayoutCatalog.Read(dungeonFloors, _game);
                        play.EnableDungeonFloors(floors);
                        if (dungeonMapRules is not null)
                            play.EnableDungeonMap(floors, DungeonMapRules.Read(dungeonMapRules, _game),
                                dungeon => TryOpenPack($"{gameName}-dungeon-{dungeon:x2}", "ordv"));
                    }
                    using var staticDungeonObjects = TryOpenPack(gameName, "orsd");
                    using var minecartRules = TryOpenPack(gameName, "ormc");
                    using var minecartArt = TryOpenPack($"{gameName}-minecart", "ormv");
                    using var railDoorRules = TryOpenPack(gameName, "orrd");
                    if (railDoorRules is not null)
                        play.EnableImportedRailDoors(RailDoorRules.Read(railDoorRules, _game));
                    if (staticDungeonObjects is not null && minecartRules is not null)
                    {
                        using var motion = OpenPack(gameName, "orfl");
                        play.EnableImportedMinecarts(DungeonStaticObjects.Read(staticDungeonObjects, _game),
                            MinecartRules.Read(minecartRules, _game), ActorMotion.Read(motion, _game), minecartArt);
                    }
                    using var equipmentRules = TryOpenPack(gameName, "orem");
                    using var equipmentArt = TryOpenPack($"{gameName}-equipment", "orev");
                    if (equipmentRules is not null && equipmentArt is not null)
                    {
                        play.EnableImportedEquipment(EquipmentMenuRules.Read(equipmentRules, _game), equipmentArt);
                    }
                    using var ringEquipmentRules = TryOpenPack($"{gameName}-ring-equipment", "orer");
                    using var ringEquipmentArt = TryOpenPack($"{gameName}-ring-equipment", "orea");
                    if (ringEquipmentRules is not null && ringEquipmentArt is not null)
                    {
                        using var equipmentHud = TryOpenPack($"{gameName}-hud", "orhb");
                        play.EnableRingEquipment(RingEquipmentRules.Read(ringEquipmentRules, _game), ringEquipmentArt,
                            equipmentHud is null ? null : StatusBarArt.Read(equipmentHud, _game),
                            ring => TryOpenPack($"{gameName}-ring-inventory-{ring:x2}", "orie"));
                    }
                    using var lavaTiming = TryOpenPack($"{gameName}-lava-fall", "orla");
                    using var lavaArt = TryOpenPack($"{gameName}-lava-fall", "orlv");
                    if (lavaTiming is not null)
                        play.EnableImportedLava(LavaFallTiming.Read(lavaTiming, _game),
                            lavaArt is null ? null : LavaFallArtwork.Read(lavaArt, _game));
                    using var itemTerrainPack = TryOpenPack(gameName, "orer");
                    var rangedRules = itemTerrainPack is null ? null : RangedEmberRules.Read(itemTerrainPack, _game);
                    using var boomerangPack = TryOpenPack(gameName, "orbm");
                    using var boomerangArt = TryOpenPack($"{gameName}-boomerang", "orbs");
                    if (boomerangPack is not null && rangedRules is not null)
                    {
                        using var actorMotion = OpenPack(gameName, "orfl");
                        play.EnableImportedBoomerang(BoomerangRules.Read(boomerangPack, _game),
                            ActorMotion.Read(actorMotion, _game), rangedRules.Terrain,
                            boomerangArt is null ? null : BoomerangArtwork.Read(boomerangArt, _game));
                    }
                    using var roomCatalog = TryOpenPack(gameName, "orad");
                    using var objectPack = TryOpenPack(gameName, "orob");
                    using var scriptPack = options.Actors ? OpenPack(gameName, "orsc") : null;
                    var dungeonScripts = scriptPack is null ? null : DungeonScriptCatalog.Read(scriptPack, _game);
                    var entries = roomCatalog is null ? null : RoomEntryCatalog.Read(roomCatalog, _game);
                    var roomObjects = objectPack is null ? null : RoomObjectCatalog.Read(objectPack, _game);
                    var mode = _game == Game.Ages ? (byte)0 : (byte)options.RequestedSeason;
                    using var owlArt = TryOpenPack($"{gameName}-ordinary-owl", "orow");
                    using var owlFlight = TryOpenPack(gameName, "oret");
                    if (owlArt is not null && owlFlight is not null && roomObjects is not null)
                    {
                        using var actorMotion = OpenPack(gameName, "orfl");
                        play.EnableImportedOwls(roomObjects, mode, EmberSeedRules.Read(owlFlight, _game),
                            ActorMotion.Read(actorMotion, _game), owlArt, line =>
                            {
                                using var box = TryOpenPack($"{gameName}-text-{line:x4}", "ordg");
                                return box is null ? null : ReadTextbox(box, (byte)line);
                            });
                    }
                    using var signPack = TryOpenPack(gameName, "orsg");
                    if (signPack is not null)
                    {
                        var signText = new Dictionary<ushort, NativeTextbox?>();
                        play.EnableImportedSigns(SignTextCatalog.Read(signPack, _game), line =>
                        {
                            if (signText.TryGetValue(line, out var cached))
                                return cached;
                            using var box = TryOpenPack($"{gameName}-text-{line:x4}", "ordg");
                            return signText[line] = box is null ? null : ReadTextbox(box, (byte)line);
                        });
                    }
                    using var shopPack = TryOpenPack(gameName, "orhs");
                    using var shopArt = TryOpenPack($"{gameName}-ordinary-shop", "orhq");
                    diagnostics.SeedShop(play);
                    if (roomObjects is not null && shopPack is not null)
                        play.EnableImportedShops(ShopStock.Read(shopPack, _game), roomObjects, mode, shopArt);
                    diagnostics.VerifyShop(play, shopArt is not null);
                    using var ringArtwork = TryOpenPack($"{gameName}-ring-appraisal", "orve");
                    using var ringListArtwork = TryOpenPack($"{gameName}-ring-list", "orbl");
                    using var ringGiftArtwork = TryOpenPack($"{gameName}-ring-gifts", "orrg");
                    if (roomObjects is not null && ringArtwork is not null && ringListArtwork is not null && ringGiftArtwork is not null)
                    {
                        using var ringHud = TryOpenPack($"{gameName}-hud", "orhb");
                        play.EnableImportedRings(roomObjects, mode, ringArtwork,
                            (key, extension) => TryOpenPack($"{gameName}-{key}", extension),
                            ringHud is null ? null : StatusBarArt.Read(ringHud, _game));
                    }
                    diagnostics.ConfigureRingCounter(play);
                    using var seedTreeRules = TryOpenPack(gameName, "orut");
                    using var seedTreeArt = TryOpenPack($"{gameName}-ember-tree", "oruv");
                    if (roomObjects is not null && seedTreeRules is not null && seedTreeArt is not null)
                    {
                        using var actorMotion = OpenPack(gameName, "orfl");
                        play.EnableImportedSeedTrees(SeedTreeRules.Read(seedTreeRules, _game), ActorMotion.Read(actorMotion, _game),
                            roomObjects, mode, seedTreeArt);
                    }
                    diagnostics.ConfigureCompanions(play, roomObjects, mode, companionTilesets);
                    if (roomObjects is not null)
                    {
                        using var treasureSource = TryOpenPack($"{gameName}-flippers-source", "rgba");
                        using var flipperAward = TryOpenPack($"{gameName}-treasure-31", "orti");
                        using var flipperHold = TryOpenPack($"{gameName}-flippers-hold", "orlp");
                        if (treasureSource is not null && flipperAward is not null && flipperHold is not null)
                            play.EnableImportedTreasureSources(roomObjects, mode, options.FixtureDiverEssence, options.FixtureDiverTrade,
                                treasureSource, flipperAward, flipperHold, index =>
                                {
                                    var captureIndex = index == 0x0431 ? 0x0031 : index;
                                    using var box = TryOpenPack($"{gameName}-flippers-text-{captureIndex:x4}", "ordg");
                                    return box is null ? null : ReadTextbox(box, (byte)index);
                                });
                        using var groundArt = TryOpenPack($"{gameName}-heart-piece-ground", "orhp");
                        using var heartTiming = TryOpenPack($"{gameName}-heart-piece", "orhc");
                        if (groundArt is not null && heartTiming is not null)
                        {
                            var heartTexts = Enumerable.Range(1, 4).Select(ordinal =>
                            {
                                using var source = OpenPack($"{gameName}-heart-piece-{ordinal}", "ordg");
                                return ReadTextbox(source, expectedIndex: 0x17);
                            }).ToArray();
                            play.EnableImportedGroundTreasure(roomObjects, mode, GroundTreasureArtwork.Read(groundArt),
                                heartTexts, HeartPieceAwardTiming.Read(heartTiming, _game));
                        }
                        play.EnableFloorSwitches(roomObjects, mode);
                        using var nativeCrystals = TryOpenPack(gameName, "orcs");
                        if (nativeCrystals is not null)
                            play.EnableImportedCrystalSwitches(roomObjects, mode, CrystalSwitchRules.Read(nativeCrystals, _game));
                        play.EnableImportedTorches(roomObjects, mode);
                        diagnostics.ConfigureTorchReveal(play);
                        using var emberRules = TryOpenPack(gameName, "oret");
                        using var emberArt = TryOpenPack($"{gameName}-ember-satchel", "orse");
                        if (emberRules is not null && emberArt is not null)
                        {
                            using var emberMotion = OpenPack(gameName, "orfl");
                            play.EnableImportedEmberSeeds(EmberSeedRules.Read(emberRules, _game),
                                ActorMotion.Read(emberMotion, _game), EmberSeedArtwork.Read(emberArt, _game));
                            if (rangedRules is not null)
                                play.EnableImportedRangedSeeds(rangedRules);
                        }
                        using var spinnerRules = TryOpenPack(gameName, "orsu");
                        using var spinnerArt = TryOpenPack($"{gameName}-dungeon-spinner", "orsv");
                        if (spinnerRules is not null && spinnerArt is not null)
                            play.EnableImportedSpinners(roomObjects, DungeonSpinnerRules.Read(spinnerRules, _game),
                                DungeonSpinnerArtwork.Read(spinnerArt, _game), mode);
                        using var gashaPrompt = TryOpenPack($"{gameName}-text-3900", "ordg");
                        using var gashaCursor = TryOpenPack($"{gameName}-choice-3900", "orcp");
                        using var gashaNoStock = TryOpenPack($"{gameName}-text-3909", "ordg");
                        using var gashaGrowth = TryOpenPack(gameName, "orgg");
                        if (gashaPrompt is not null && gashaCursor is not null && gashaNoStock is not null)
                            play.EnableImportedGashaSoil(roomObjects, mode,
                                NativeChoicePrompt.Read(ReadTextbox(gashaPrompt, 0), gashaCursor),
                                ReadTextbox(gashaNoStock, 9), gashaGrowth is null ? null : GashaGrowthRules.Read(gashaGrowth, _game));
                        using var gashaNut = TryOpenPack($"{gameName}-gasha-nut", "orgn");
                        if (gashaNut is not null)
                            play.EnableGashaNutArtwork(GashaNutArtwork.Read(gashaNut, _game));
                        using var harvestRules = TryOpenPack(gameName, "orgh");
                        using var harvestArt = TryOpenPack($"{gameName}-gasha-harvest", "orha");
                        if (harvestRules is not null && harvestArt is not null &&
                            ReadStoryText(0x3901) is { } pickedNut && ReadStoryText(0x3904) is { } wonRing)
                        {
                            using var motion = OpenPack(gameName, "orfl");
                            ushort[] lines = [0x3903, 0x3905, 0x3906, 0x3907, 0x3908];
                            var rewards = new Dictionary<ushort, NativeTextbox> { [0x3904] = wonRing };
                            var artwork = GashaHarvestArtwork.Read(harvestArt, _game);
                            if (artwork.HasLaterRewards)
                                foreach (var line in lines)
                                    if (ReadStoryText(line) is { } reward)
                                        rewards[line] = reward;
                            using var gashaHeartTiming = TryOpenPack($"{gameName}-gasha-heart", "orhc");
                            var heartTexts = new List<NativeTextbox>();
                            for (var ordinal = 1; ordinal <= 4 && gashaHeartTiming is not null; ordinal++)
                            {
                                using var heartText = TryOpenPack($"{gameName}-gasha-heart-{ordinal}", "ordg");
                                if (heartText is not null)
                                    heartTexts.Add(ReadTextbox(heartText, 3));
                            }
                            play.EnableImportedGashaHarvest(GashaHarvestRules.Read(harvestRules, _game), ActorMotion.Read(motion, _game),
                                artwork, pickedNut, rewards, heartTexts, gashaHeartTiming is null ? null : HeartPieceAwardTiming.Read(gashaHeartTiming, _game));
                        }
                        diagnostics.ConfigureGasha(play);
                        using var switchScripts = TryOpenPack(gameName, "orcx");
                        using var switchArt = TryOpenPack($"{gameName}-breakable-switch", "orca");
                        if (switchScripts is not null && switchArt is not null)
                            play.EnableImportedBreakableSwitches(roomObjects, BreakableSwitchScripts.Read(switchScripts),
                                BreakableSwitchArtwork.Read(switchArt), mode, line =>
                                {
                                    using var source = TryOpenPack($"{gameName}-room-script-{line:x4}", "ordg");
                                    return source is null ? null : ReadTextbox(source, (byte)line);
                                });
                        using var titles = TryOpenPack(gameName, "ordn");
                        if (titles is not null)
                            play.EnableImportedDungeonTitles(roomObjects, DungeonEntryTitles.Read(titles, _game), mode, line =>
                            {
                                using var source = TryOpenPack($"{gameName}-dungeon-title-{line:x4}", "ordg");
                                return source is null ? null : ReadTextbox(source, (byte)line);
                            });
                    }
                    if (entries is not null)
                    {
                        play.EnableDungeonDoors(entries);
                        play.EnableKeyDoorPresentation(line =>
                        {
                            using var box = TryOpenPack($"{gameName}-text-{line:x4}", "ordg");
                            return box is null ? null : ReadTextbox(box, (byte)line);
                        }, kind =>
                        {
                            using var art = TryOpenPack($"{gameName}-door-key-{kind:x2}", "orti");
                            return art is null ? null : TreasureArtwork.Read(art, kind);
                        });
                        play.EnableImportedVerticalWarps(entries);
                        play.EnableTileSequences(entries);
                        using var npcSpawnPack = TryOpenPack(gameName, "orns");
                        var npcSpawns = npcSpawnPack is null ? null : RoomNpcSpawnCatalog.Read(npcSpawnPack, _game);
                        play.EnableNpcTalk(entries, options.StoryFlags, placement =>
                        {
                            var resource = $"{gameName}-npc-{placement.ArtworkKey}";
                            using var npcArt = TryOpenPack(resource, "orna");
                            using var npcText = OpenStoryDialogue(resource);
                            var talk = ReadNamedStoryText(placement.Text) ??
                                (npcText is not null ? ReadTextbox(npcText, (byte)placement.Text) : ReadPlainStoryText(placement.Text));
                            var repeat = placement.RepeatText == 0 ? null : ReadStoryText(placement.RepeatText);
                            var cue = placement.CueDialogue is { } response ? ReadStoryText(response.Text) : null;
                            using var cueArt = placement.CueDialogue?.Motion is null ? null : TryOpenPack($"{resource}-cue-walk", "orna");
                            var cueWalk = cueArt is null ? null : NpcIdleArtwork.Read(cueArt, placement);
                            if (options.SharedAdultTree && new LayoutAddress(placement.Group, placement.Room) == _logicalAddress.Value)
                                return options.AdultTreeState == 4 && talk is not null ? (null, talk, repeat, cue, null) : null;
                            return npcArt is not null && (talk is not null || placement.Text == 0)
                                ? (NpcIdleArtwork.Read(npcArt, placement), talk, repeat, cue, cueWalk) : null;
                        }, npcSpawns);

                        using var floatingImage = TryOpenPack($"{gameName}-music-note", "orfi");
                        if (floatingImage is not null)
                        {
                            using var floatMotion = OpenPack(gameName, "orfl");
                            play.EnableFloatingImages(FloatingImageArtwork.Read(floatingImage, _game), ActorMotion.Read(floatMotion, _game));
                        }

                        using var entryScenes = TryOpenPack(gameName, "orar");
                        if (entryScenes is not null)
                        {
                            var cues = RoomArrivalCue.Read(entryScenes, _game);
                            foreach (var cue in cues)
                            {
                                if (cue.Follower is not { } follower)
                                    continue;
                                var key = follower.ArtworkKey(cue.Room);
                                using var sprites = OpenStartupPack($"{gameName}-follower-{key}", "orfa");
                                play.EnableFollowerArtwork(key, FollowerArtwork.Read(sprites));
                            }
                            play.EnableArrivalCues(cues, ReadStoryText);
                        }

                        using var pushEpisodeBytes = TryOpenPack(gameName, "orpo");
                        if (pushEpisodeBytes is not null)
                        {
                            var episode = RoomPushEpisode.Read(pushEpisodeBytes, _game);
                            var lines = episode.Program.TextIds.Distinct().ToDictionary(line => line,
                                line => ReadStoryText(line) ?? throw new InvalidDataException("A story push episode is missing dialogue."));
                            play.EnablePushEpisode(episode, lines);
                        }

                        if (roomObjects is not null)
                        {
                            using var blockPack = TryOpenPack($"{gameName}-floor-parts", "orba");
                            var art = blockPack is null ? null : FloorPartArtwork.Read(blockPack, _game);
                            using var waterPack = TryOpenPack(gameName, "orhz");
                            var objectWater = waterPack is null ? null : ObjectWaterHazards.Read(waterPack, _game);
                            play.EnableFloorBlocks(entries, roomObjects, mode, dungeonScripts, art, objectWater);
                            diagnostics.ConfigureBlockWater(play, objectWater is not null);
                            using var movingMetatile = TryOpenPack($"{gameName}-repeat-statue", "orqa");
                            if (movingMetatile is not null)
                                play.LoadMovingMetatileArt(movingMetatile);
                            using var puzzlePuff = TryOpenPack($"{gameName}-statue-puff", "orqa");
                            if (puzzlePuff is not null)
                                play.LoadRoomPuffArt(puzzlePuff);
                        }
                    }
                    if (warpSurfaces is not null)
                        play.EnableTileDoorways(warpSurfaces);
                    if (options.Actors)
                    {
                        using var dropRules = OpenPack(gameName, "orir");
                        var itemDrops = ItemDropRules.Read(dropRules, _game);
                        if (entries is null || roomObjects is null)
                            throw new InvalidDataException("Room actors require the native room and object packs.");
                        using var motion = OpenPack(gameName, "orfl");
                        using var surfaces = TryOpenPack(gameName, "orsp");
                        using var stalfosArt = TryOpenPack($"{gameName}-stalfos", "orsa");
                        using var fixedStalfosArt = stalfosArt is null && _game == Game.Ages ? TryOpenPack("ages-stalfos", "orst") : null;
                        var stalfosArtwork = stalfosArt is not null ? StalfosArtwork.Read(stalfosArt)
                            : fixedStalfosArt is not null ? FixedStalfos(StalfosCapture.Read(fixedStalfosArt)) : null;
                        using var keese = _game == Game.Ages ? OpenPack("ages-keese", "orke") : OpenPack("seasons-first-sword", "orfk");
                        using var gelArt = _game == Game.Ages ? TryOpenPack("ages-gels", "orge") : null;
                        var (poses, body) = _game == Game.Ages
                            ? AgesActors(KeeseArtwork.Read(keese)) : SeasonsActors(FixedKeeseCapture.Read(keese));
                        foreach (var (kind, pixels) in ReadGroundDropArt(gameName))
                            play.EnableGroundItemDrop(kind, pixels);
                        using var enemyDoors = TryOpenPack(gameName, "ores");
                        if (enemyDoors is not null)
                            play.EnableDungeonDoors(entries, DungeonShutterRules.Read(enemyDoors), roomObjects, mode);
                        using var darknutArt = _game == Game.Seasons ? TryOpenPack("seasons-temple-darknut", "orde") : null;
                        var darknut = darknutArt is null ? null : DarknutCapture.Read(darknutArt);
                        using var redDarknutArt = _game == Game.Seasons ? TryOpenPack("seasons-darknut-red", "ordv") : null;
                        var redDarknut = redDarknutArt is null ? null : DarknutCapture.ReadVariantPoses(redDarknutArt, subtype: 0);
                        using var archerArt = _game == Game.Ages ? TryOpenPack("ages-masked-moblin", "ormb") : null;
                        using var arrowArt = _game == Game.Ages ? TryOpenPack("ages-enemy-arrows", "orar") : null;
                        using var swordMoblinArt = TryOpenPack($"{gameName}-sword-moblin", "orsm");
                        using var redMoblinArt = _game == Game.Ages ? TryOpenPack("ages-sword-moblin-red", "orsm") : null;
                        using var tektiteArt = _game == Game.Ages ? TryOpenPack("ages-tektite", "ortk") : null;
                        using var moldormArt = _game == Game.Ages ? TryOpenPack("ages-moldorm", "ormo") : null;
                        using var octorokArt = TryOpenPack($"{gameName}-ground-octorok", "orok");
                        using var bladeTrapArt = TryOpenPack($"{gameName}-blue-blade-trap", "orbt");
                        using var beetleArt = TryOpenPack($"{gameName}-spiked-beetle", "orbe");
                        using var polsArt = TryOpenPack($"{gameName}-pols-voice", "orpv");
                        using var defeatArt = TryOpenPack(_game == Game.Ages ? "ages-enemy-defeat" : "seasons-temple-defeat", "ordp");
                        if (defeatArt is not null)
                            play.LoadEnemyDefeatArt(DeathPuffArtwork.Read(defeatArt, _game));
                        var motionData = ActorMotion.Read(motion, _game);
                        var archerData = archerArt is not null && arrowArt is not null ? CardinalArcherCapture.Read(archerArt) : null;
                        play.EnableImportedActors(roomObjects, motionData, poses, body, mode,
                            dungeonScripts!, surfaces is null ? null : EnemySpawnSurfaces.Read(surfaces, _game),
                            stalfosArtwork,
                            options.DefeatedMask,
                            gelArt is null ? null : GelArtwork.Read(gelArt), itemDrops, darknut, redDarknut,
                            archerData,
                            arrowArt is null ? null : EnemyArrowCapture.Read(arrowArt),
                            swordMoblinArt is null ? null : SwordMoblinResources.Read(swordMoblinArt, _game),
                            tektiteArt is null ? null : TektiteResources.Read(tektiteArt, _game),
                            redMoblinArt is null ? null : SwordMoblinResources.Read(redMoblinArt, _game),
                            moldormArt is null ? null : MoldormResources.Read(moldormArt, _game),
                            octorokArt is null ? null : GroundOctorokArtwork.Read(octorokArt, _game),
                            bladeTrapArt is null ? null : BlueBladeTrapArtwork.Read(bladeTrapArt, _game),
                            beetleArt is null ? null : SpikedBeetleArtwork.Read(beetleArt, _game),
                            polsArt is null ? null : PolsVoiceArtwork.Read(polsArt, _game));
                        play.EnableItemDropRules(itemDrops);
                        diagnostics.ConfigureEncounter(play, entries, motionData, archerData, itemDrops, openingCheck);
                        using var rupeeCatalog = _game == Game.Ages ? TryOpenPack(gameName, "orur") : null;
                        if (rupeeCatalog is not null)
                            play.EnableImportedSideRewards(roomObjects, dungeonScripts!, RupeeTreasureCatalog.Read(rupeeCatalog), mode, text =>
                            {
                                using var textResource = TryOpenPack($"{gameName}-text-{text:x4}", "ordg") ??
                                    (_game == Game.Ages && text == 5 ? TryOpenPack("ages-maku-rupee", "ordg") : null);
                                return textResource is null ? null : ReadTextbox(textResource, text);
                            }, graphics =>
                            {
                                if (_game != Game.Ages || graphics != 0x2b)
                                    return null;
                                using var artResource = TryOpenPack("ages-maku-rupee", "orrp");
                                return artResource is null ? null : RupeeRewardCapture.Read(artResource).Picture;
                            });
                        using var holdPose = TryOpenPack($"{gameName}-link-hold-two-hands", "orlp");
                        play.EnableImportedChests(entries, text =>
                        {
                            using var box = TryOpenPack($"{gameName}-text-{text:x4}", "ordg");
                            return box is null ? null : ReadTextbox(box, (byte)text);
                        }, graphics =>
                        {
                            using var art = TryOpenPack($"{gameName}-treasure-{graphics:x2}", "orti");
                            return art is null ? null : TreasureArtwork.Read(art, graphics);
                        }, holdPose is null ? null : HeldItemPose.Read(holdPose));

                        static StalfosArtwork FixedStalfos(StalfosCapture capture) => new(capture.Contact, capture.Poses.ToArray());
                        static (byte[][], BodyContact) AgesActors(KeeseArtwork capture) => (capture.Poses, capture.Contact);
                        static (byte[][], BodyContact) SeasonsActors(FixedKeeseCapture capture) => (capture.Poses, capture.Contact);
                    }
                    using var ordinarySword = TryOpenPack($"{gameName}-link-swing", "orsw");
                    if (ordinarySword is not null)
                        play.LoadSword(LinkSwordArtwork.Read(ordinarySword, _game));
                    using var spinArt = TryOpenPack($"{gameName}-sword-spin", "orqv");
                    if (spinArt is not null)
                        play.EnableSwordSpin(SwordSpinArtwork.Read(spinArt, _game));
                    using var breakable = TryOpenPack(gameName, "orbk");
                    if (breakable is not null)
                        play.EnableSwordTerrain(BreakableTiles.Read(breakable, _game));
                    var debrisSeason = _game == Game.Ages ? Season.Spring : season;
                    var greenDebrisName = _game == Game.Ages ? "ages-cut-grass" : "seasons-cut-grass-spring";
                    using var greenDebris = TryOpenPack(greenDebrisName, "ordb");
                    if (greenDebris is not null)
                        play.EnableGrassDebris(GrassDebrisArtwork.Read(greenDebris, _game, Season.Spring), seasonal: false);
                    if (debrisSeason is Season.Autumn or Season.Winter)
                    {
                        using var seasonalDebris = TryOpenPack($"seasons-cut-grass-{debrisSeason.ToString().ToLowerInvariant()}", "ordb");
                        if (seasonalDebris is not null)
                            play.EnableGrassDebris(GrassDebrisArtwork.Read(seasonalDebris, _game, debrisSeason), seasonal: true);
                    }
                    diagnostics.ApplyLoadouts(play, fixtureLanding, openingCheck);
                    diagnostics.ActivateReplays(play);
                    if (prologue is not null)
                    {
                        _startupPlay = true;
                        QueueRedraw();
                        using var status = OpenStartupPack($"{gameName}-hud", "orhb");
                        play.UseStartupPresentation(StatusBarArt.Read(status, _game), fromOpening: session?.Resume is null);
                        play.UseStartupEntryBadge(() => TryOpenPack(gameName, "oreb"), selection.Tileset.Flags, season,
                            resuming: session?.Resume is not null);
                        if (session?.Resume is null && TryOpenPack(gameName, "orht") is { } scrollTimings)
                        {
                            using (scrollTimings)
                                play.EnableOpeningScrollTimings(RoomScrollTimings.Read(scrollTimings, _game));
                        }
                        if (session is not null && TryOpenPack($"{gameName}-save-menu", "orsm") is { } menuBytes)
                        {
                            using (menuBytes)
                                play.EnableSaveMenu(SaveMenuArt.Read(menuBytes), () =>
                                {
                                    play.QueueFree();
                                    OpenSafely(() => StartGame(session.Game, verifyAudio: false));
                                });
                        }
                        if (session?.Resume is not null)
                            GD.Print($"ORACLE_STARTUP_RESUMED {_game} {options.Logical}");
                        using var sceneBytes = session?.Resume is null ? TryOpenPack(gameName, "orcp") : null;
                        if (sceneBytes is not null)
                        {
                            var scene = RoomPresentation.Read(sceneBytes, _game);
                            var lines = scene.TextIds.ToDictionary(line => line, line => ReadStoryText(line)
                                ?? throw new InvalidDataException($"Missing native scene text ${line:x4}."));
                            using var lightningBytes = TryOpenPack(gameName, "orlt");
                            var lightning = lightningBytes is null ? null : SceneLightningArtwork.Read(lightningBytes, _game);
                            var backdrops = Enumerable.Range(0, scene.BackdropCount).Select(index =>
                            {
                                using var source = OpenStartupPack($"{gameName}-stage-{scene.Room.Group:x2}{scene.Room.Index:x2}-{index:x2}", "orsb");
                                return StageBackdrop.Read(source);
                            }).ToArray();
                            play.EnableRoomPresentation(scene, lines, lightning, backdrops);
                        }
                        GD.Print($"ORACLE_STARTUP_PLAYABLE {_game} {options.Logical}");
                    }
                    using var gameplayMusic = TryOpenPack($"{gameName}-room-music", "ormu");
                    if (gameplayMusic is not null)
                        play.EnableAudio(RoomMusicCatalog.Read(gameplayMusic, _game),
                            id => TryOpenPack($"{gameName}-sound-{id:x2}", "orau"), verifyGameplayAudio,
                            prologue is not null && session?.Resume is null ? roomObjects : null, mode,
                            id => TryOpenPack($"{gameName}-music-{id:x2}", "orav"),
                            id => TryOpenPack($"{gameName}-effect-{id:x2}", "orfx"));
                    else if (verifyGameplayAudio)
                        throw new InvalidDataException("Generate the native gameplay audio packs before checking playback.");
                    textboxAudio = play.PlayTextboxCommand;
                    AddChild(play);
                    if (options.CheckLayout)
                        GetTree().Quit();
                    return;
                }
                if (options.Assembled)
                {
                    var layout = pack.Get(_address);
                    var key = (selection.Tileset.Flags & 0x20) != 0
                        ? TilesetAtlas.SideViewKey(selection.Tileset) : TilesetAtlas.Key(selection.Tileset);
                    using var atlasBytes = OpenPack($"{gameName}-atlas-{key}", "orta");
                    var atlas = TilesetAtlas.Read(atlasBytes, _game, selection.Tileset);
                    var pixels = atlas.RenderRgb(layout);
                    using var image = Image.CreateFromData(layout.Width * 16, layout.Height * 16, false, Image.Format.Rgb8, pixels);
                    _background = ImageTexture.CreateFromImage(image);
                    _assembledBackground = true;
                    TextureFilter = TextureFilterEnum.Nearest;
                    GD.Print($"TILESET_ATLAS_OK {_game} layout={_address} key={key} {Convert.ToHexString(SHA256.HashData(pixels)).ToLowerInvariant()}");
                }
            }
        }
        else
        {
            using var admissionBytes = OpenPack(gameName, "orad");
            var catalog = RoomEntryCatalog.Read(admissionBytes, _game);
            var resolved = (_game, options.Entry) switch
            {
                (Game.Ages, "maku") => catalog.MakuTree(options.RescuedTree, options.LayoutSwap),
                (Game.Seasons, "temple") => catalog.TempleRemains(options.RequestedSeason, options.TempleLava),
                (Game.Seasons, "first-sword") => catalog.FirstSwordChamber(),
                _ => throw new ArgumentException($"Unsupported entry '{options.Entry}' for {_game}."),
            };
            _address = resolved.Layout;
            GD.Print($"ENTRY_OK {_game} {options.Entry} layout={_address} mapping=${resolved.Tileset.Mapping:x2} graphics=${resolved.Tileset.Graphics:x2} palette=${resolved.Tileset.Palette:x2}");
            if (options.PrintedBackground || options.Preview)
            {
                _background = LoadBackground(gameName, resolved);
                TextureFilter = TextureFilterEnum.Nearest;
            }
            if (options.Preview)
            {
                if (resolved.Variant != 0)
                    throw new ArgumentException("Walking starts are verified only for the default entrance variants.");
                using var walkBytes = OpenPack(gameName, "orwk");
                using var roomBytes = OpenPack($"{gameName}-collision-{resolved.Variant}", "orcl");
                var walking = GroundWalking.Read(walkBytes, _game);
                var collision = RoomCollision.Read(roomBytes, _game, resolved);
                var origin = new Vector2(8, 24);
                if (options.PreviewBoundary)
                {
                    var probe = new BoundaryProbe { Position = origin };
                    probe.Initialize(_game, resolved, walking, collision, options.CheckBoundary);
                    AddChild(probe);
                }
                else
                {
                    var walkPreview = new RoomWalkPreview { Position = origin };
                    walkPreview.Initialize(_game, walking, collision, options.CheckRoomWalk, options.ShowProbes);
                    AddChild(walkPreview);
                }
            }
        }
        _layout = pack.Get(_address);

        if (options.CheckLayout)
        {
            GD.Print($"LAYOUT_OK {_game} {_address} {_layout.Width}x{_layout.Height} stride={_layout.Stride} count={pack.Count}");
            GetTree().Quit();
        }
    }

    private static LayoutAddress ParseRoom(string value)
    {
        if (value.Length != 4 || !ushort.TryParse(value, NumberStyles.AllowHexSpecifier,
                CultureInfo.InvariantCulture, out var id))
            throw new ArgumentException("Expected a four-digit hexadecimal room address, GGII.");
        return new((byte)(id >> 8), (byte)id);
    }

    public override void _Draw()
    {
        if (_startupPlay)
        {
            DrawRect(HandheldDisplay.Bounds, Colors.Black);
            return;
        }
        if (_layout is not { } layout)
            return;

        var title = _background is null ? "metatile IDs" : _assembledBackground ? "tileset atlas" : "static background";
        var address = _logicalAddress is { } logical ? $"{logical} → {_address}" : _address.ToString();
        DrawString(ThemeDB.FallbackFont, new Vector2(8, 16), $"{_game} {address} • {title}", fontSize: 12);
        if (_background is not null)
        {
            DrawTexture(_background, new Vector2(8, 24));
            return;
        }
        for (var y = 0; y < layout.Height; y++)
        for (var x = 0; x < layout.Width; x++)
        {
            var value = layout.TileAt(x, y);
            var shade = 0.2f + ((value & 31) / 31f * 0.4f);
            var origin = new Vector2(8 + x * 16, 24 + y * 16);
            DrawRect(new Rect2(origin, new Vector2(15, 15)), new Color(shade, shade, shade));
            DrawString(ThemeDB.FallbackFont, origin + new Vector2(1, 11), value.ToString("X2"), fontSize: 8);
        }
    }

    private ImageTexture LoadBackground(string gameName, RoomEntry entry)
    {
        using var capture = OpenPack($"{gameName}-bg-{entry.Variant}", "orbg");
        var background = RoomBackground.Read(capture, _game, entry);
        var pixels = background.RenderRgb();
        using var image = Image.CreateFromData(background.PixelWidth, background.PixelHeight, false, Image.Format.Rgb8, pixels);
        GD.Print($"BG_OK {_game} {entry.Layout} {Convert.ToHexString(SHA256.HashData(pixels)).ToLowerInvariant()}");
        return ImageTexture.CreateFromImage(image);
    }

    private IEnumerable<(byte Kind, byte[] Pixels)> ReadGroundDropArt(string gameName)
    {
        foreach (var (kind, artName) in new (byte, string)[] { (1, "heart"), (2, "rupee-one"), (3, "rupee-five") })
        {
            using var dropArt = TryOpenPack($"{gameName}-ground-{artName}", "orip");
            if (dropArt is not null)
                yield return (kind, GroundDropArtwork.Read(dropArt, _game, kind));
        }
    }

    private static MemoryStream OpenPack(string name, string extension)
        => TryOpenPack(name, extension) ?? throw new IOException($"Could not open res://assets/oracle/{name}.{extension}. Run the source importer first.");

    private static MemoryStream OpenStartupPack(string name, string extension)
        => TryOpenPack(name, extension) ?? throw new IOException(
            $"Missing startup asset {name}.{extension}. See README → Play from the original opening for the startup capture commands.");

    private static MemoryStream? TryOpenPack(string name, string extension)
    {
        var path = $"res://assets/oracle/{name}.{extension}";
        if (!Godot.FileAccess.FileExists(path))
            return null;
        using var file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
        if (file is null)
            throw new IOException($"Could not read {path}.");
        return new MemoryStream(file.GetBuffer((long)file.GetLength()), writable: false);
    }

}

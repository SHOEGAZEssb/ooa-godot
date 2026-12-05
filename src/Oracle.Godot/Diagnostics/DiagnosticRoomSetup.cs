using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Scenario-only room setup. This never assembles a playable room.</summary>
internal sealed class DiagnosticRoomSetup(RoomOpeningOptions options, Game game,
    Func<string, string, MemoryStream> open,
    Func<string, string, MemoryStream?> tryOpen,
    Func<string, string, MemoryStream> openStartup)
{
    private readonly string gameName = game.ToString().ToLowerInvariant();

    internal (DirectRoomLanding?, EncounterOpeningCapture?) ResolveEntry(LogicalRoomVisual initial, WarpCatalog warpCatalog, WarpSurfaces? warpSurfaces)
    {
        DirectRoomLanding? fixtureLanding = null;
        if (options.SharedMakuRescue)
        {
            using var startCatalog = open(gameName, "orad");
            var start = RoomEntryCatalog.Read(startCatalog, game).TileArrivalsTo(initial.Ground.Address).Single();
            fixtureLanding = new(start.DestinationTile, start.ArrivalFacing);
        }
        if (options.FixtureWarpArrival is byte index)
        {
            var address = initial.Ground.Address;
            if (warpSurfaces is null || game == Game.Seasons && address.Group == 2 ||
                warpCatalog.Resolve(new(address.Group, index, 0)) is not { Tile: < 0xf0, Kind: 1 or 4 } arrival ||
                arrival.Room != address.Index ||
                DirectRoomLanding.FromTiles(arrival.Tile, new(initial.Layout, initial.CollisionIndex), warpSurfaces) is not { } warpLanding)
                throw new ArgumentException("The selected warp record does not land at an explicit tile in this room.");
            fixtureLanding = warpLanding;
        }
        EncounterOpeningCapture? openingCheck = null;
        if (options.CheckEncounterOpening || options.CheckEncounterDelayed)
        {
            using var capture = open(options.CheckEncounterDelayed ? "ages-rescue-opening-delayed" : "ages-rescue-opening", "orri");
            openingCheck = EncounterOpeningCapture.Read(capture);
        }
        return (fixtureLanding, openingCheck);
    }

    internal (WalkingPosition Position, int Facing)? StartPosition(EncounterOpeningCapture? openingCheck)
    {
        return options.MountedStart ?? options.SeedTreeFixture ?? (openingCheck is not null ? (openingCheck.InitialPosition, openingCheck.InitialFacing) :
            options.FixtureShop ? (new WalkingPosition(0x8000, 0x3800), 0) :
            options.OrdinaryTemplePreview ? (new WalkingPosition(0x9680, 0x3880), 1) :
            options.SharedStairFixture ? (options.PitStart ? new WalkingPosition(0x9880, 0x8280) : new WalkingPosition(0x9600, 0x2800), 1) :
            options.SharedBracelet ? (new WalkingPosition(0x7800, 0x4200), 0) :
            options.DirectSideReward ? (options.CheckLadderStart ? new WalkingPosition(0x2800, 0x0800) : new WalkingPosition(0x6800, 0x4900), options.CheckLadderStart ? 2 : 1) :
            options.SharedAdultTree ? (new WalkingPosition(0x5000, 0x6800), 2) : null);
    }

    internal void ApplyInitialState(LogicalRoomWalkPreview play, LayoutAddress address)
    {
        if (options.FollowerFixture is not null)
        {
            var artworkKey = $"{address.Group:x2}{address.Index:x2}-{options.FollowerFixture.ToLowerInvariant()}";
            using var companion = openStartup($"{gameName}-follower-{artworkKey}", "orfa");
            play.SeedFollowerFixture(artworkKey, FollowerArtwork.Read(companion));
        }
        if (options.RoomInput is not null)
        {
            using var input = File.OpenRead(options.RoomInput);
            play.LoadInputReplay(input);
        }
        if (options.FixtureDiverEssence)
            play.SeedFixtureEssence(3);
        if (options.FixtureDiverTrade)
            play.SeedFixtureQuestTreasure(QuestTreasure.MastersPlaque);
    }

    internal void ConfigureRoomFixtureArt(LogicalRoomWalkPreview play)
    {
        if (options.AdultTreeState is byte spriteState)
        {
            play.SeedRoomFlags(options.RescuedTownFlagRoom, 1);
            play.EnableRoomSprite(address =>
            {
                using var source = tryOpen($"{gameName}-{RoomSpriteArtwork.ResourceKey(address, spriteState)}", "orra");
                return source is null ? null : RoomSpriteArtwork.Read(source, address, spriteState);
            });
        }
    }

    internal void ConfigureRewardChecks(LogicalRoomWalkPreview play)
    {
        if (options.SharedStairFixture)
            play.SeedStairRewardFixture();
        if (options.CheckSharedReward)
        {
            using var pushProof = open("ages-maku-push", "orpb");
            play.EnableRewardRouteCheck(MakuPushCapture.Read(pushProof), options.ShowcaseSharedReward);
        }
    }

    internal void SeedShop(LogicalRoomWalkPreview play)
    {
        if (options.FixtureShop)
            play.SeedShopFixture();
    }

    internal void VerifyShop(LogicalRoomWalkPreview play, bool hasArtwork)
    {
        if (options.FixtureShop && (!hasArtwork || !play.HasShop))
            throw new InvalidDataException("A shop fixture requires a native ordinary shop with imported shelf art.");
    }

    internal void ConfigureRingCounter(LogicalRoomWalkPreview play)
    {
        if (options.RingAppraisalFixture || options.DuplicateRingFixture)
            play.SeedRingCounterFixture(options.DuplicateRingFixture);
    }

    internal void ConfigureCompanions(LogicalRoomWalkPreview play, RoomObjectCatalog? roomObjects, byte mode, CompanionRegionTilesets? companionTilesets)
    {
        if (options.SeedTreeFixture.HasValue && !play.HasSeedTree)
            throw new InvalidDataException("This seed-tree fixture needs an admitted Ember tree and native seed artwork.");
        if ((options.FixtureDimitri || options.MountedStart is not null) && roomObjects is not null)
        {
            using var presets = open($"{gameName}-companion-presets", "orcj");
            using var companionMotion = open(gameName, "orfl");
            using var companionHazards = open(gameName, "orhz");
            using var companionArt = open($"{gameName}-dimitri", "orcm");
            using var mountedWarpRules = options.MountedStart is null ? null : open($"{gameName}-mounted-warp-rules", "ormw");
            play.EnableCompanionFixture(CompanionPresets.Read(presets, game), roomObjects, mode,
                ActorMotion.Read(companionMotion, game), ObjectWaterHazards.Read(companionHazards, game), companionArt,
                mountedWarpRules is null ? null : MountedWarpCatalog.Read(mountedWarpRules, game), companionTilesets);
        }
    }

    internal void ConfigureTorchReveal(LogicalRoomWalkPreview play)
    {
        if (options.FixtureTorchReveal is not null)
            play.SetTorchRevealFixture(options.FixtureTorchReveal);
    }

    internal void ConfigureGasha(LogicalRoomWalkPreview play)
    {
        if (options.FixtureGashaGrowth is not null)
            play.SeedGashaGrowthFixture(options.Plot, options.Kills);
        if (options.FixtureGashaRepeat is not null)
            play.SeedGashaRepeatFixture(options.GashaMaturity);
        if (options.StockOfGashaSeeds != 0)
            play.SeedGashaFixture(options.StockOfGashaSeeds);
    }

    internal void ConfigureBlockWater(LogicalRoomWalkPreview play, bool hasWaterRules)
    {
        if (options.BlockWaterFixture is { } waterFixture)
        {
            if (game != Game.Ages || !hasWaterRules ||
                !byte.TryParse(waterFixture, System.Globalization.NumberStyles.HexNumber, null, out var fixtureWaterTile))
                throw new ArgumentException("The diagnostic water fixture needs an Ages room and a hex tile.");
            play.SeedWaterFixture(fixtureWaterTile);
        }
    }

    internal void ConfigureEncounter(LogicalRoomWalkPreview play, RoomEntryCatalog entries, ActorMotion motionData, CardinalArcherCapture? archerData, ItemDropRules itemDrops, EncounterOpeningCapture? openingCheck)
    {
        if (options.FixtureEncounter)
        {
            if (archerData is null)
                throw new InvalidDataException("This encounter fixture requires the archer motion and artwork packs.");
            play.EnableImportedEncounters(entries, motionData, archerData.Body, itemDrops, options.StoryFlags,
                room => tryOpen($"{gameName}-{EncounterOpeningArtwork.ResourceKey(room)}", "oroa"),
                room => tryOpen($"{gameName}-{EncounterObserverArtwork.ResourceKey(room)}", "orvo"),
                (room, line) => tryOpen($"{gameName}-{EncounterOpeningArtwork.TextResourceKey(room, line)}", "ordg"),
                requireOpening: options.SharedMakuRescue);
            if (openingCheck is not null)
            {
                using var continuity = options.CheckEncounterContinuous ? open("ages-rescue-continuous", "orrc") : null;
                using var observer = options.CheckEncounterContinuous ? open("ages-rescue-sprout", "orsp") : null;
                using var revisit = options.CheckEncounterRevisit ? open("ages-rescue-revisit", "orrv") : null;
                play.EnableEncounterOpeningCheck(openingCheck,
                    continuity is null ? null : ContinuousRescueCapture.Read(continuity),
                    observer is null ? null : EncounterObserverCapture.Read(observer),
                    revisit is null ? null : RoomRevisitCapture.Read(revisit), options.ShowcaseEncounterObserver, options.ShowcaseEncounterRevisit);
            }
        }
    }

    internal void ApplyLoadouts(LogicalRoomWalkPreview play, DirectRoomLanding? fixtureLanding, EncounterOpeningCapture? openingCheck) =>
        DiagnosticRoomLoadouts.Apply(options, play, game, tryOpen,
            options.SpawnFacing ?? openingCheck?.InitialFacing ??
            (options.SharedMakuRescue ? fixtureLanding?.Facing : null) ??
            (options.OrdinaryTemplePreview ? 1 : options.FixtureEncounter ? 2 : 0));

    internal void ActivateReplays(LogicalRoomWalkPreview play)
    {
        if (options.DirectSideReward)
            play.StartSideViewRoom(options.CheckLadderStart ? (byte)0 : (byte)0x10, options.CheckLadderStart);
        if (options.ReplayArrow)
            play.PauseOnFirstArrow();
        if (options.ReplayTektite)
            play.PauseOnTektiteLeap();
        if (options.ReplayOverlap)
            play.ReplayPartOverlap();
        if (options.ReplaySideContact || options.ReplaySideSword)
            play.ReplaySideContact(sword: options.ReplaySideSword);
    }
}

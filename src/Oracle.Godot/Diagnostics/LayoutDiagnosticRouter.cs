using Godot;
using Oracle.Core;
using static Oracle.Desktop.LaunchArguments;

namespace Oracle.Desktop;

internal readonly record struct DiagnosticRoomOptions(
    bool ShowcaseSharedReward, bool CheckSharedReward, bool PitStart,
    bool SharedStairFixture, bool CheckLadderStart, bool DirectSideReward,
    bool SharedBracelet, bool SharedMakuRescue, bool SharedAdultTree,
    byte? AdultTreeState, bool OrdinaryTemplePreview);

internal sealed record DiagnosticRoomLaunch(string[] Arguments, DiagnosticRoomOptions Options);

/// <summary>Routes opt-in previews and replays without owning normal game startup.</summary>
internal sealed class LayoutDiagnosticRouter(Game game, Action<Node> addPreview,
    Func<string, string, MemoryStream> openPack, Func<string, RoomEntry, ImageTexture> loadBackground,
    Func<Stream, byte, NativeTextbox> readTextbox, Func<string, IEnumerable<(byte Kind, byte[] Pixels)>> readGroundDropArt)
{
    internal DiagnosticRoomLaunch? Open(string[] args)
    {
        var gameName = game.ToString().ToLowerInvariant();
        var checkSwordChest = args.Contains("--check-first-sword");
        var replaySwordChest = args.Contains("--replay-first-sword");
        var replaySwordReturn = args.Contains("--replay-first-sword-return");
        var replaySwordEquip = args.Contains("--replay-first-sword-equipped");
        var replaySwordEntrance = args.Contains("--replay-first-sword-entry");
        var replaySwordKeese = args.Contains("--replay-first-sword-keese");
        if (replaySwordKeese || checkSwordChest || replaySwordChest || replaySwordReturn || replaySwordEquip || replaySwordEntrance || args.Contains("--first-sword"))
        {
            if (game != Game.Seasons)
                throw new ArgumentException("The first-sword chamber preview is Seasons only.");
            using var admission = openPack(gameName, "orad");
            var catalog = RoomEntryCatalog.Read(admission, game);
            var room = catalog.FirstSwordChamber();
            using var swordLayoutBytes = openPack(gameName, "orly");
            using var walkBytes = openPack(gameName, "orwk");
            using var collisionBytes = openPack($"{gameName}-collision-{room.Variant}", "orcl");
            using var terrainBytes = openPack($"{gameName}-terrain-{room.Variant}", "ortr");
            using var capture = openPack("seasons-first-sword", "orsf");
            using var dialog = openPack("seasons-first-sword", "ordg");
            using var link = openPack(gameName, "orlw");
            var recipe = catalog.ScriptedChest ?? throw new InvalidDataException("Missing the native scripted chest.");
            var destination = catalog.FirstSwordReturn();
            using var destinationCollision = openPack($"{gameName}-collision-{destination.Variant}", "orcl");
            using var destinationTerrain = openPack($"{gameName}-terrain-{destination.Variant}", "ortr");
            using var returnProof = openPack("seasons-first-sword", "orsr");
            using var equipmentProof = openPack("seasons-first-sword", "oreq");
            using var swordArtwork = openPack("seasons-link-swing", "orsw");
            var entrance = catalog.FirstSwordEntranceRoom();
            var doorway = catalog.FirstSwordEntrance ?? throw new InvalidDataException("Missing the native cave entry.");
            using var entranceCollision = openPack($"{gameName}-collision-{entrance.Variant}", "orcl");
            using var entranceTerrain = openPack($"{gameName}-terrain-{entrance.Variant}", "ortr");
            using var doorwayProof = openPack("seasons-first-sword", "orde");
            using var enemyMotion = openPack(gameName, "orfl");
            using var keeseProof = openPack("seasons-first-sword", "orfk");
            using var objectBytes = openPack(gameName, "orob");
            var objects = RoomObjectCatalog.Read(objectBytes, game);
            var cave = new DoorwayPreviewSetup(entrance, RoomCollision.Read(entranceCollision, game, entrance),
                RoomTerrain.Read(entranceTerrain, game, entrance), loadBackground(gameName, entrance), doorway, DoorwayCapture.Read(doorwayProof),
                ActorMotion.Read(enemyMotion, game), objects.FixedEnemies(4, entrance.Layout.Index, 0x32, 0).ToArray(),
                FixedKeeseCapture.Read(keeseProof));
            var node = new ScriptedChestPreview { Position = new Vector2(8, 24), TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
            node.Initialize(game, room, GroundWalking.Read(walkBytes, game), RoomCollision.Read(collisionBytes, game, room),
                RoomTerrain.Read(terrainBytes, game, room), LayoutPack.Read(swordLayoutBytes, game).Get(room.Layout), recipe,
                ScriptedChestCapture.Read(capture), readTextbox(dialog, (byte)recipe.Text), LinkWalkSprite.Read(link, game),
                loadBackground(gameName, room), "Hero's Cave • First sword", checkSwordChest, replaySwordChest, replaySwordReturn,
                destination, RoomCollision.Read(destinationCollision, game, destination),
                RoomTerrain.Read(destinationTerrain, game, destination), loadBackground(gameName, destination),
                TreasureReturnCapture.Read(returnProof), EquipReturnCapture.Read(equipmentProof),
                LinkSwordArtwork.Read(swordArtwork, game), replaySwordEquip,
                cave, replaySwordEntrance, replaySwordKeese);
            addPreview(node);
            return null;
        }

        if (args.Contains("--check-walk"))
        {
            using var walkBytes = openPack(gameName, "orwk");
            var probe = new WalkingProbe();
            probe.Initialize(game, GroundWalking.Read(walkBytes, game));
            addPreview(probe);
            return null;
        }

        var checkRewardRoute = args.Contains("--check-maku-reward-route");
        var checkPush = args.Contains("--check-maku-push");
        var showcaseSharedReward = args.Contains("--replay-shared-stair-reward");
        var checkSharedReward = showcaseSharedReward || args.Contains("--check-shared-stair-route");
        var pitStart = args.Contains("--maku-pit");
        var playSharedReward = args.Contains("--maku-push") || pitStart;
        var sharedStairFixture = checkSharedReward || playSharedReward;
        if (sharedStairFixture)
        {
            if (game != Game.Ages || checkPush || checkRewardRoute || args.Any(arg =>
                arg.StartsWith("--entry=", StringComparison.Ordinal) || arg.StartsWith("--room=", StringComparison.Ordinal) ||
                arg.StartsWith("--logical-room=", StringComparison.Ordinal) || arg.StartsWith("--spawn-tile=", StringComparison.Ordinal)))
                throw new ArgumentException("The shared stair fixture starts in Ages Maku Road without another room or replay.");
            args = [.. args, "--logical-room=0409", "--play-room", "--room-actors"];
        }
        if (checkPush || checkRewardRoute)
        {
            if (game != Game.Ages)
                throw new ArgumentException("The Maku Road pushblock fixture is available in Ages only.");
            using var admissionBytes = openPack(gameName, "orad");
            var catalog = RoomEntryCatalog.Read(admissionBytes, game);
            var pushRoom = catalog.MakuPushRoom();
            using var walking = openPack(gameName, "orwk");
            using var collision = openPack($"ages-collision-{pushRoom.Variant}", "orcl");
            using var sprite = openPack(gameName, "orlw");
            using var capture = openPack("ages-maku-push", "orpb");
            using var terrain = openPack($"ages-terrain-{pushRoom.Variant}", "ortr");
            var motion = GroundWalking.Read(walking, game);
            var puzzleCollision = RoomCollision.Read(collision, game, pushRoom);
            var puzzleTerrain = RoomTerrain.Read(terrain, game, pushRoom);
            using var layouts = openPack(gameName, "orly");
            var layout = LayoutPack.Read(layouts, game).Get(pushRoom.Layout);
            var blockStairs = LoadBlockStairs(gameName);
            var rule = blockStairs(pushRoom.Layout.Index)?.Rule
                ?? throw new InvalidDataException("Missing the native block and stair triggers.");
            var rewardRoom = catalog.MakuRupeeRoom();
            var passage = LoadSideViewStairLink(gameName, new(4, pushRoom.Layout.Index), pushRoom.Tileset, rule,
                new(6, rewardRoom.Layout.Index));
            var ground = new LogicalRoomGround(passage.Source, pushRoom.Tileset, puzzleCollision, puzzleTerrain);
            var blocks = catalog.FloorBlocksIn(layout).ToArray();
            var drawDestination = blocks.Single(block => block.Source == rule.Block).DestinationFor(ScreenEdge.Right);
            var walk = new StairPuzzleWalk(ground, layout, motion, blocks,
                () => blockStairs(pushRoom.Layout.Index)
                    ?? throw new InvalidDataException("Rebuild the room script pack to load the native staircase script."), passage,
                new(0x9600, 0x2800), (int)ScreenEdge.Right, roomFlags: 0x10);
            var probe = new MakuPushProbe { Position = new Vector2(8, 24), TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
            var pushCapture = MakuPushCapture.Read(capture);
            probe.Initialize(walk, drawDestination, pushCapture, LinkWalkSprite.Read(sprite, game),
                loadBackground(gameName, pushRoom), loadBackground(gameName, rewardRoom));
            if (checkRewardRoute)
            {
                using var rewardCollision = openPack($"ages-collision-{rewardRoom.Variant}", "orcl");
                using var rewardTerrain = openPack($"ages-terrain-{rewardRoom.Variant}", "ortr");
                using var itemBytes = openPack("ages-maku-rupee", "orrp");
                using var textBytes = openPack("ages-maku-rupee", "ordg");
                var item = RupeeRewardCapture.Read(itemBytes);
                var pickup = LoadNativeRupeePickup(gameName, passage.Destination);
                var text = readTextbox(textBytes, pickup.Treasure.Text);
                var chamber = new SideRoomRewardWalk(motion, RoomCollision.Read(rewardCollision, game, rewardRoom),
                    RoomTerrain.Read(rewardTerrain, game, rewardRoom), passage.Entrance.Position, passage.Entrance.Facing,
                    new GroundRupeeReward(pickup.Position, pickup.Treasure.Amount, initialFlags: 0));
                probe.Connect(new SideRoomRewardRoute(walk, new RoomRewardSession(chamber, text)), item, checkRewardRoute);
            }
            addPreview(probe);
            return null;
        }

        var checkRupee = args.Contains("--check-maku-rupee");
        var checkLadderStart = args.Contains("--maku-reward-ladders");
        var directSideReward = args.Contains("--maku-rupee") || checkLadderStart;
        if (directSideReward)
        {
            if (game != Game.Ages || checkRupee || args.Any(arg =>
                arg.StartsWith("--entry=", StringComparison.Ordinal) || arg.StartsWith("--room=", StringComparison.Ordinal) ||
                arg.StartsWith("--logical-room=", StringComparison.Ordinal) || arg.StartsWith("--spawn-tile=", StringComparison.Ordinal)))
                throw new ArgumentException("The side reward preview starts in Ages Maku Road without another room or replay.");
            args = [.. args, "--logical-room=0605", "--play-room", "--room-actors"];
        }
        if (checkRupee)
        {
            if (game != Game.Ages)
                throw new ArgumentException("The Maku Road reward fixture is available in Ages only.");
            using var admissionBytes = openPack(gameName, "orad");
            var rewardRoom = RoomEntryCatalog.Read(admissionBytes, game).MakuRupeeRoom();
            using var walking = openPack(gameName, "orwk");
            using var collision = openPack($"ages-collision-{rewardRoom.Variant}", "orcl");
            using var sprite = openPack(gameName, "orlw");
            using var rewardBytes = openPack("ages-maku-rupee", "orrp");
            using var textBytes = openPack("ages-maku-rupee", "ordg");
            var capture = RupeeRewardCapture.Read(rewardBytes);
            var pickup = LoadNativeRupeePickup(gameName, new(6, rewardRoom.Layout.Index));
            using var terrain = openPack($"ages-terrain-{rewardRoom.Variant}", "ortr");
            var walk = new SideRoomRewardWalk(GroundWalking.Read(walking, game),
                RoomCollision.Read(collision, game, rewardRoom), RoomTerrain.Read(terrain, game, rewardRoom),
                new(0x6800, 0x4900), 1, new GroundRupeeReward(pickup.Position, pickup.Treasure.Amount, 0x10));
            var probe = new MakuRupeeProbe { Position = new Vector2(8, 24), TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
            probe.Initialize(walk, LinkWalkSprite.Read(sprite, game), capture,
                readTextbox(textBytes, pickup.Treasure.Text), loadBackground(gameName, rewardRoom), check: true, fromStair: false);
            addPreview(probe);
            return null;
        }

        var checkBracelet = args.Contains("--check-maku-bracelet");
        var checkThrow = args.Contains("--check-maku-bracelet-throw");
        var sharedBracelet = args.Contains("--maku-bracelet");
        if (sharedBracelet)
        {
            if (game != Game.Ages || checkBracelet || checkThrow || args.Any(arg =>
                arg.StartsWith("--entry=", StringComparison.Ordinal) || arg.StartsWith("--room=", StringComparison.Ordinal) ||
                arg.StartsWith("--logical-room=", StringComparison.Ordinal) || arg.StartsWith("--spawn-tile=", StringComparison.Ordinal)))
                throw new ArgumentException("The playable Ages bracelet fixture starts in Maku Road without another room or replay.");
            args = [.. args, "--logical-room=0403", "--play-room", "--fixture-bracelet"];
        }
        if (checkBracelet || checkThrow)
        {
            if (game != Game.Ages)
                throw new ArgumentException("The Power Bracelet lift fixture is available in Ages only.");
            using var admissionBytes = openPack(gameName, "orad");
            var braceletRoom = RoomEntryCatalog.Read(admissionBytes, game).MakuPath(MakuWalk.NorthPathRoom);
            using var walking = openPack(gameName, "orwk");
            using var collision = openPack($"ages-collision-{braceletRoom.Variant}", "orcl");
            using var sprite = openPack(gameName, "orlw");
            using var capture = openPack("ages-maku-bracelet", "orbr");
            using var throwBytes = openPack("ages-maku-bracelet-throw", "orbt");
            var throwCapture = MakuBraceletThrowCapture.Read(throwBytes);
            var link = LinkWalkSprite.Read(sprite, game);
            var braceletCapture = MakuBraceletCapture.Read(capture);
            var lift = new BraceletLift(GroundWalking.Read(walking, game),
                RoomCollision.Read(collision, game, braceletRoom), link, throwCapture.Metatiles,
                braceletRoom.Layout.Index, MakuBraceletCapture.Start, braceletCapture.Placement);
            var probe = new MakuBraceletProbe { Position = new Vector2(8, 24), TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
            probe.Initialize(lift, link, braceletCapture, throwCapture,
                loadBackground(gameName, braceletRoom), checkBracelet, checkThrow);
            addPreview(probe);
            return null;
        }

        var checkPath = args.Contains("--check-maku-path");
        if (checkPath || args.Contains("--maku-path"))
        {
            if (game != Game.Ages)
                throw new ArgumentException("The Maku Path is available in Ages only.");
            using var admissionBytes = openPack(gameName, "orad");
            var pathEntry = RoomEntryCatalog.Read(admissionBytes, game).MakuPath();
            using var walking = openPack(gameName, "orwk");
            using var collision = openPack($"ages-collision-{pathEntry.Variant}", "orcl");
            using var sprite = openPack(gameName, "orlw");
            using var edges = openPack(gameName, "orst");
            using var warps = openPack(gameName, "orwp");
            using var terrain = openPack($"ages-terrain-{pathEntry.Variant}", "ortr");
            var ground = new LogicalRoomGround(pathEntry.Layout, pathEntry.Tileset,
                RoomCollision.Read(collision, game, pathEntry), RoomTerrain.Read(terrain, game, pathEntry));
            var walk = new LogicalRoomWalk(GroundWalking.Read(walking, game), OverworldEdges.Read(edges, game),
                WarpCatalog.Read(warps, game), _ => null, ground, new(0x7800, 0x9500));
            var probe = new MakuPathProbe { Position = new Vector2(8, 24), TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
            probe.Initialize(walk, LinkWalkSprite.Read(sprite, game), loadBackground(gameName, pathEntry), checkPath);
            addPreview(probe);
            return null;
        }

        var sharedMakuRescue = args.Contains("--maku-rescue");
        var sharedAdultTree = args.Contains("--maku-tree-shared");
        byte? adultTreeState = null;
        if (sharedAdultTree)
        {
            if (game != Game.Ages || args.Any(arg => arg.StartsWith("--entry=", StringComparison.Ordinal) ||
                    arg.StartsWith("--room=", StringComparison.Ordinal) || arg.StartsWith("--logical-room=", StringComparison.Ordinal)))
                throw new ArgumentException("The shared adult Tree starts at its Ages present-day entrance.");
            adultTreeState = Option(args, "--maku-state=") switch
            {
                null or "4" => (byte)4,
                "7" => (byte)7,
                _ => throw new ArgumentException("Choose Maku Tree state 4 or 7."),
            };
            args = [.. args, "--logical-room=0038", "--play-room"];
        }

        var gelLoot = args.Contains("--check-maku-gel-loot-route") ? GelLootReplay.CheckRoute
            : args.Contains("--replay-maku-gel-heart") ? GelLootReplay.ShowHeart
            : args.Contains("--check-maku-gel-loot") ? GelLootReplay.CheckRupee
            : args.Contains("--replay-maku-gel-loot") ? GelLootReplay.ShowRupee
            : GelLootReplay.None;
        var showcaseGelLoot = gelLoot != GelLootReplay.None;
        var showcaseObserver = args.Contains("--replay-maku-rescue-sprout");
        var showcaseFarewell = args.Contains("--replay-maku-rescue-exit");
        var showcaseGate = args.Contains("--replay-maku-rescue-gate");
        var showcaseRevisit = args.Contains("--replay-maku-rescue-revisit");
        var rescueRevisit = showcaseRevisit || args.Contains("--check-maku-rescue-revisit");
        var continuousRescue = rescueRevisit || showcaseObserver || showcaseFarewell || showcaseGate || args.Contains("--check-maku-rescue-continuous") || args.Contains("--replay-maku-rescue-continuous");
        var delayedIntro = args.Contains("--check-maku-rescue-intro-delayed");
        var rescueIntro = continuousRescue || delayedIntro || args.Contains("--check-maku-rescue-intro") || args.Contains("--replay-maku-rescue-intro");
        var rescueExit = continuousRescue || args.Contains("--check-maku-rescue-exit");
        var rescueGate = rescueExit || args.Contains("--check-maku-rescue-gate");
        var rescueBattle = rescueGate || args.Contains("--check-maku-rescue-battle") || args.Contains("--replay-maku-rescue-battle");
        var arrowScenario = args.Contains("--check-maku-arrow-hit") ? 1 :
            args.Contains("--check-maku-arrow-deflect") || args.Contains("--replay-maku-arrow-deflect") ? 2 :
            args.Contains("--check-maku-arrows") || args.Contains("--replay-maku-arrows") ? 0 : -1;
        var makuReplay = rescueBattle || args.Contains("--check-maku-moblin-sword") || args.Contains("--replay-maku-moblin-sword") ? MakuReplay.PastMoblinSword
            : rescueIntro || arrowScenario >= 0 || args.Contains("--check-maku-masked-moblin") || args.Contains("--replay-maku-masked-moblin") ? MakuReplay.PastMoblin
            : args.Contains("--check-maku-south-gate") || args.Contains("--replay-maku-south-gate") ? MakuReplay.PastSouthGate
            : args.Contains("--check-maku-saved-sprout") || args.Contains("--replay-maku-saved-sprout") ? MakuReplay.PastSprout
            : args.Contains("--check-maku-past-tree") || args.Contains("--replay-maku-past-tree") ? MakuReplay.PastTree
            : args.Contains("--check-maku-heart-piece") || args.Contains("--replay-maku-heart-piece") ? MakuReplay.PastHeartPiece
            : args.Contains("--check-maku-stalfos-east") || args.Contains("--replay-maku-stalfos-east") ? MakuReplay.PastStalfosEast
            : args.Contains("--check-maku-stalfos") || args.Contains("--replay-maku-stalfos") ? MakuReplay.PastStalfos
            : args.Contains("--check-maku-north-switch") || args.Contains("--replay-maku-north-switch") ? MakuReplay.PastNorthSwitch
            : args.Contains("--check-maku-connected-rupees") || args.Contains("--replay-maku-connected-rupees") ? MakuReplay.PastConnectedRupees
            : args.Contains("--check-maku-west-stairs") || args.Contains("--replay-maku-west-stairs") ? MakuReplay.PastWestStairs
            : args.Contains("--check-maku-key-door") || args.Contains("--replay-maku-key-door") ? MakuReplay.PastKeyDoor
            : args.Contains("--check-maku-chest-return") || args.Contains("--replay-maku-chest-return") ? MakuReplay.PastChestReturn
            : args.Contains("--check-maku-chest-key") || args.Contains("--replay-maku-chest-key") ? MakuReplay.PastChestKey
            : args.Contains("--check-maku-pressure-chest") || args.Contains("--replay-maku-pressure-chest") ? MakuReplay.PastPressureReveal
            : args.Contains("--check-maku-gel-clear") || args.Contains("--replay-maku-gel-clear") || showcaseGelLoot ? MakuReplay.PastGelClear
            : args.Contains("--check-maku-gel-sword") || args.Contains("--replay-maku-gel-sword") ? MakuReplay.PastGelSword
            : args.Contains("--check-maku-gel-latch") || args.Contains("--replay-maku-gel-latch") ? MakuReplay.PastGelLatch
            : args.Contains("--check-maku-gels") || args.Contains("--replay-maku-gels") ? MakuReplay.PastGel
            : args.Contains("--check-maku-east") || args.Contains("--replay-maku-east") ? MakuReplay.PastEast
            : args.Contains("--check-maku-keese-sword") ? MakuReplay.PastKeeseSword
            : args.Contains("--check-maku-keese-contact") ? MakuReplay.PastKeeseContact
            : args.Contains("--check-maku-keese") ? MakuReplay.PastKeese
            : args.Contains("--check-maku-past-shutter") ? MakuReplay.PastShutter
            : args.Contains("--check-maku-past-interior") ? MakuReplay.PastInterior
            : args.Contains("--check-maku-past-road") ? MakuReplay.PastDoorway
            : args.Contains("--check-maku-road-exit") ? MakuReplay.RoadExit
            : args.Contains("--replay-maku-road") ? MakuReplay.RoadNorth
            : args.Contains("--check-maku-road") ? MakuReplay.Road
            : args.Contains("--check-maku-dungeon") ? MakuReplay.Dungeon
            : args.Contains("--check-maku-doorway") ? MakuReplay.Doorway
            : args.Contains("--check-maku-crossing") ? MakuReplay.Tree
            : MakuReplay.None;
        if (sharedMakuRescue)
        {
            if (game != Game.Ages || makuReplay != MakuReplay.None || args.Any(arg =>
                arg.StartsWith("--entry=", StringComparison.Ordinal) || arg.StartsWith("--room=", StringComparison.Ordinal) ||
                arg.StartsWith("--logical-room=", StringComparison.Ordinal) || arg.StartsWith("--spawn-tile=", StringComparison.Ordinal) ||
                arg.StartsWith("--fixture-", StringComparison.Ordinal) || arg is "--layout-swap" or "--maku-past-road" or "--maku-crossing"))
                throw new ArgumentException("The playable Maku rescue starts at the Ages stair arrival, without another room or replay.");
            args = [.. args, "--logical-room=0138", "--play-room", "--room-actors", "--fixture-encounter", "--fixture-sword"];
        }
        var swordPreview = makuReplay is MakuReplay.PastKeeseSword or MakuReplay.PastGelSword or MakuReplay.PastGelClear or MakuReplay.PastPressureReveal or MakuReplay.PastChestKey or MakuReplay.PastChestReturn or MakuReplay.PastKeyDoor or MakuReplay.PastWestStairs or MakuReplay.PastConnectedRupees or MakuReplay.PastNorthSwitch or MakuReplay.PastStalfos or MakuReplay.PastStalfosEast or MakuReplay.PastHeartPiece or MakuReplay.PastTree or MakuReplay.PastSprout or MakuReplay.PastSouthGate or MakuReplay.PastMoblin or MakuReplay.PastMoblinSword ||
            args.Contains("--maku-sword") || args.Contains("--maku-keese-sword");
        var pastRoad = swordPreview || MakuCrossingProbe.IsPastReplay(makuReplay) || args.Contains("--maku-past-road");
        if (makuReplay != MakuReplay.None || args.Contains("--maku-crossing") || pastRoad)
        {
            if (game != Game.Ages)
                throw new ArgumentException("The Maku Road passage is available in Ages only.");
            using var admissionBytes = openPack(gameName, "orad");
            var catalog = RoomEntryCatalog.Read(admissionBytes, game);
            var lynna = pastRoad ? catalog.PastMakuGate(inside: false) : catalog.MakuPassage(MakuWalk.TownRoom);
            var road = new Dictionary<byte, RoomCollision>();
            using var walkingPack = openPack(gameName, "orwk");
            var movement = GroundWalking.Read(walkingPack, game);
            var rooms = new Dictionary<byte, Texture2D> { [MakuWalk.TownRoom] = loadBackground(gameName, lynna) };
            RoomCollision? treeCollision = null;
            RoomTerrain? treeTerrain = null;
            var dungeonTerrain = new Dictionary<byte, RoomTerrain>();
            TileWarpReplay? treeReplay = null;
            TileSequenceReplay? tileReplay = null;
            NpcDialogue? roomNpc = null;
            NpcIdleArtwork? npcArt = null;
            NpcTalkReplay? npcReplay = null;
            MakuTreeArtwork? artwork = null;
            NpcDialogue? advice = null;
            ShutterCapture? shutter = null;
            PressureRevealArtwork? pressureArt = null;
            NativeTextbox? chestText = null;
            ChestArtwork? chestArt = null;
            ChestReturnReplay? chestReturn = null;
            KeyDoorReplay? keyDoor = null;
            WestStairReplay? westStairs = null;
            ConnectedRupeeReplay? connectedRupees = null;
            NorthSwitchReplay? northSwitch = null;
            StalfosCapture? stalfos = null;
            CardinalArcherCapture? archer = null;
            EnemyArrowCapture? arrows = null;
            EncounterDialogueCapture? rescueReplay = null;
            EncounterAftermathCapture? aftermathReplay = null;
            RoomDepartureCapture? departureReplay = null;
            EncounterOpeningCapture? openingCapture = null;
            EncounterOpeningArtwork? openingArt = null;
            ContinuousRescueCapture? continuousReplay = null;
            RoomRevisitCapture? revisitReplay = null;
            EncounterObserverCapture? observerReplay = null;
            Dictionary<ushort, NativeTextbox>? battleText = null;
            StalfosEastReplay? stalfosEast = null;
            GroundTreasureReplay? heartReplay = null;
            GroundTreasureArtwork? heartArt = null;
            NativeTextbox? heartText = null;
            RupeeRewardCapture? rewardArt = null;
            SideRoomPassage? sidePassage = null;
            byte[]? stairTile = null;
            IEnumerable<byte[]>? revealPuffArt = null;
            Func<byte, RoomTileState, RoomRewardScripts?>? triggerRewards = null;
            Func<byte, BlockStairAdmission?>? blockStairs = null;
            Func<byte, TriggerShutterPlacement[]>? triggerGates = null;
            IReadOnlyDictionary<byte, byte[]>? shutterTiles = null;
            var floorBlocks = new Dictionary<byte, (RoomTerrain, BlockPushRule[])>();
            KeeseArtwork? keese = null;
            ActorMotion? actorMotion = null;
            GelArtwork? gels = null;
            var roomLayouts = new Dictionary<byte, RoomLayout>();
            RoomObjectCatalog? pastObjects = null;
            Func<byte, int, bool>? spawnAllowed = null;
            var enemyShutters = new Dictionary<byte, ShutterPlacement[]>();
            var keyDoors = new Dictionary<byte, DungeonKeyDoorPlacement[]>();
            var entryShutters = new Dictionary<byte, EntryShutterPlacement[]>();
            LinkSwordArtwork? sword = null;
            DeathPuffArtwork? puff = null;
            if (pastRoad)
            {
                var pastTree = catalog.PastMakuTree();
                rooms.Add(MakuWalk.TreeRoom, loadBackground(gameName, pastTree));
                treeCollision = LoadCollision(pastTree);
                treeTerrain = LoadTerrain(pastTree);
                if (makuReplay is MakuReplay.PastTree or MakuReplay.PastSprout or MakuReplay.PastSouthGate or MakuReplay.PastMoblin or MakuReplay.PastMoblinSword)
                {
                    using var routeBytes = openPack("ages-past-tree-route", "orpt");
                    treeReplay = TileWarpReplay.Read(routeBytes);
                }
                if (Godot.FileAccess.FileExists("res://assets/oracle/ages-saved-sprout.orna") &&
                    Godot.FileAccess.FileExists("res://assets/oracle/ages-saved-sprout.ordg"))
                {
                    var placement = catalog.NpcTalkIn(1, MakuWalk.TreeRoom).Single();
                    using var actorBytes = openPack("ages-saved-sprout", "orna");
                    using var talkBytes = openPack("ages-saved-sprout", "ordg");
                    npcArt = NpcIdleArtwork.Read(actorBytes, placement);
                    roomNpc = new(placement, readTextbox(talkBytes, (byte)placement.Text));
                }
                if ((rescueRevisit) && roomNpc is null)
                    throw new IOException("Generate the original saved Sprout animation and textbox first.");
                if (makuReplay is MakuReplay.PastMoblin or MakuReplay.PastMoblinSword)
                {
                    using var actorBytes = openPack("ages-masked-moblin", "ormb");
                    archer = CardinalArcherCapture.Read(actorBytes);
                    using var arrowBytes = openPack("ages-enemy-arrows", "orar");
                    arrows = EnemyArrowCapture.Read(arrowBytes);
                    if (rescueBattle)
                    {
                        var dialogue = catalog.EncounterIn(1, MakuWalk.TreeRoom)?.Dialogue
                            ?? throw new InvalidDataException("Missing rescue battle dialogue.");
                        if (!continuousRescue)
                        {
                            using var proofBytes = openPack("ages-rescue-battle", "orbd");
                            rescueReplay = EncounterDialogueCapture.Read(proofBytes);
                            rescueReplay.VerifyController(dialogue);
                        }
                        using var warningBytes = openPack("ages-rescue-warning", "ordg");
                        using var clearBytes = openPack("ages-rescue-clear", "ordg");
                        battleText = new()
                        {
                            [dialogue.LastEnemyText] = readTextbox(warningBytes, (byte)dialogue.LastEnemyText),
                            [dialogue.ClearedText] = readTextbox(clearBytes, (byte)dialogue.ClearedText)
                        };
                        if (rescueGate)
                        {
                            var aftermath = catalog.EncounterIn(1, MakuWalk.TreeRoom)?.Aftermath
                                ?? throw new InvalidDataException("Missing rescue aftermath recipe.");
                            if (!continuousRescue)
                            {
                                using var aftermathBytes = openPack("ages-rescue-gate", "orrg");
                                aftermathReplay = EncounterAftermathCapture.Read(aftermathBytes);
                            }
                            using var thanksBytes = openPack("ages-rescue-thanks", "ordg");
                            using var farewellBytes = openPack("ages-rescue-farewell", "ordg");
                            battleText[aftermath.ThanksText] = readTextbox(thanksBytes, (byte)aftermath.ThanksText);
                            battleText[aftermath.FarewellText] = readTextbox(farewellBytes, (byte)aftermath.FarewellText);
                            if (rescueExit)
                            {
                                var departure = catalog.EncounterIn(1, MakuWalk.TreeRoom)?.Departure
                                    ?? throw new InvalidDataException("Missing rescue departure recipe.");
                                if (!continuousRescue)
                                {
                                    using var departureBytes = openPack("ages-rescue-exit", "orre");
                                    departureReplay = RoomDepartureCapture.Read(departureBytes);
                                }
                                using var goodbyeBytes = openPack("ages-rescue-departure", "ordg");
                                var line = departure.TextIds.Single();
                                battleText[line] = readTextbox(goodbyeBytes, (byte)line);
                            }
                        }
                    }
                    if (rescueIntro)
                    {
                        var opening = catalog.EncounterIn(1, MakuWalk.TreeRoom)?.Opening
                            ?? throw new InvalidDataException("Missing rescue opening recipe.");
                        var encounterRoom = new LayoutAddress(1, MakuWalk.TreeRoom);
                        using var openingArtBytes = openPack($"{gameName}-{EncounterOpeningArtwork.ResourceKey(encounterRoom)}", "oroa");
                        openingArt = EncounterOpeningArtwork.Read(openingArtBytes, encounterRoom);
                        if (rescueIntro)
                        {
                            using var openingBytes = openPack(delayedIntro ? "ages-rescue-opening-delayed" : "ages-rescue-opening", "orri");
                            openingCapture = EncounterOpeningCapture.Read(openingBytes);
                        }
                        battleText ??= new();
                        foreach (var line in opening.Program.TextIds.Distinct())
                        {
                            using var textBytes = openPack($"{gameName}-{EncounterOpeningArtwork.TextResourceKey(encounterRoom, line)}", "ordg");
                            battleText[line] = readTextbox(textBytes, (byte)line);
                        }
                        if (continuousRescue)
                        {
                            using var continuityBytes = openPack("ages-rescue-continuous", "orrc");
                            continuousReplay = ContinuousRescueCapture.Read(continuityBytes);
                            if (rescueRevisit)
                            {
                                using var revisitBytes = openPack("ages-rescue-revisit", "orrv");
                                revisitReplay = RoomRevisitCapture.Read(revisitBytes);
                            }
                        }
                        if (continuousRescue)
                        {
                            using var observerBytes = openPack("ages-rescue-sprout", "orsp");
                            observerReplay = EncounterObserverCapture.Read(observerBytes);
                        }
                    }
                    // The isolated combat fixtures do not populate the ordinary NPCs.
                    if (!continuousRescue)
                        (roomNpc, npcArt) = (null, null);
                }
                if (makuReplay == MakuReplay.PastSprout)
                {
                    if (roomNpc is null)
                        throw new IOException("Generate the original saved Sprout animation and textbox first.");
                    using var talkRoute = openPack("ages-saved-sprout-route", "ornt");
                    npcReplay = NpcTalkReplay.Read(talkRoute);
                }
                AddDungeon(MakuWalk.PastPathRoom, catalog.PastMakuGate(inside: true));
                var interior = catalog.PastMakuInterior();
                AddDungeon(interior.Layout.Index, interior);
                var keeseRoom = catalog.PastMakuInterior(0x0a);
                AddDungeon(keeseRoom.Layout.Index, keeseRoom);
                var east = catalog.PastMakuInterior(0x0b);
                AddDungeon(east.Layout.Index, east);
                var north = catalog.PastMakuInterior(0x08);
                AddDungeon(north.Layout.Index, north);
                var west = catalog.PastMakuInterior(0x09);
                AddDungeon(west.Layout.Index, west);
                var stalfosRoom = catalog.PastMakuInterior(6);
                AddDungeon(stalfosRoom.Layout.Index, stalfosRoom);
                using var roadLayoutBytes = openPack(gameName, "orly");
                var layout = LayoutPack.Read(roadLayoutBytes, game);
                var eastOfStalfos = catalog.PastMakuInterior(7);
                AddDungeon(eastOfStalfos.Layout.Index, eastOfStalfos);
                using var doorTemplateBytes = openPack(gameName, "ores");
                using var doorObjectBytes = openPack(gameName, "orob");
                var doorTemplates = DungeonShutterRules.Read(doorTemplateBytes);
                pastObjects = RoomObjectCatalog.Read(doorObjectBytes, game);
                triggerGates = index => doorTemplates.TriggerGatesIn(new(4, index), pastObjects.Select(4, index)).ToArray();
                using var triggerScriptBytes = openPack(gameName, "orsc");
                using var triggerTilesetBytes = openPack(gameName, "orat");
                var triggerScripts = DungeonScriptCatalog.Read(triggerScriptBytes, game);
                var triggerTilesets = RoomTilesetCatalog.Read(triggerTilesetBytes, game);
                using var spawnPack = openPack(gameName, "orsp");
                var spawnSurfaces = EnemySpawnSurfaces.Read(spawnPack, game);
                spawnAllowed = (room, tile) => spawnSurfaces.CanSpawn(triggerTilesets.AgesRoom(4, room).CollisionIndex,
                    roomLayouts[room], road[room], tile);
                blockStairs = room =>
                {
                    var selected = triggerTilesets.AgesRoom(4, room);
                    return pastObjects.BlockStairIn(new(4, room), layout.Get(selected.Layout), triggerScripts, selected.DungeonIndex);
                };
                triggerRewards = (room, tiles) =>
                {
                    var selected = triggerTilesets.AgesRoom(4, room);
                    var objects = pastObjects.Select(4, room).ToArray();
                    if (!objects.Any(record => record is { Kind: RoomObjectKind.TilePart, Id: 0x09 }) ||
                        !objects.Any(record => record is { Kind: RoomObjectKind.PositionedInteraction } &&
                            triggerScripts.Supports(new(record.Id, record.Subtype, selected.DungeonIndex))))
                        return null;
                    using var data = openPack($"ages-metatiles-{MetatileProperties.Key(selected)}", "ormt");
                    return RoomRewardScripts.AdmitTriggerRewards(triggerScripts, objects, tiles,
                        MetatileProperties.Read(data, game, selected), selected.DungeonIndex);
                };
                foreach (var admittedRoom in new[] { interior, keeseRoom, east, north, west, stalfosRoom, eastOfStalfos })
                {
                    var roomLayout = layout.Get(admittedRoom.Layout);
                    roomLayouts.Add(admittedRoom.Layout.Index, roomLayout);
                    var entrances = catalog.EntryShuttersIn(roomLayout).ToArray();
                    if (entrances.Length != 0)
                        entryShutters.Add(admittedRoom.Layout.Index, entrances);
                    var locks = catalog.KeyDoorsIn(roomLayout).ToArray();
                    if (locks.Length != 0)
                        keyDoors.Add(admittedRoom.Layout.Index, locks);
                    var roomAddress = new LayoutAddress(4, admittedRoom.Layout.Index);
                    var doors = doorTemplates.In(roomAddress, pastObjects.Select(roomAddress.Group, roomAddress.Index)).ToArray();
                    if (doors.Length != 0)
                        enemyShutters.Add(roomAddress.Index, doors);
                    var rules = catalog.FloorBlocksIn(roomLayout).ToArray();
                    if (rules.Length > 0)
                        floorBlocks.Add(admittedRoom.Layout.Index, (LoadTerrain(admittedRoom), rules));
                }
                using var flightBytes = openPack(gameName, "orfl");
                using var keeseBytes = openPack("ages-keese", "orke");
                using var gelBytes = openPack("ages-gels", "orge");
                actorMotion = ActorMotion.Read(flightBytes, game);
                gels = GelArtwork.Read(gelBytes);
                keese = KeeseArtwork.Read(keeseBytes);
                if (swordPreview)
                {
                    using var swordBytes = openPack("ages-link-swing", "orsw");
                    using var puffBytes = openPack("ages-enemy-defeat", "ordp");
                    sword = LinkSwordArtwork.Read(swordBytes, Game.Ages);
                    puff = DeathPuffArtwork.Read(puffBytes, Game.Ages);
                }
                using var shutterBytes = openPack("ages-maku-shutter", "orgw");
                shutter = ShutterCapture.Read(shutterBytes);
                using var doorBytes = openPack("ages-dungeon-shutters", "orsh");
                shutterTiles = ShutterArtwork.Read(doorBytes);
                using var pressureBytes = openPack("ages-pressure-chest", "orpc");
                pressureArt = PressureRevealArtwork.Read(pressureBytes);
                if (catalog.ChestIn(4, 8) is { } chest &&
                    Godot.FileAccess.FileExists("res://assets/oracle/ages-small-key.orct") &&
                    Godot.FileAccess.FileExists("res://assets/oracle/ages-small-key.ordg"))
                {
                    using var chestArtBytes = openPack("ages-small-key", "orct");
                    using var chestTextBytes = openPack("ages-small-key", "ordg");
                    chestText = readTextbox(chestTextBytes, chest.Text);
                    chestArt = ChestArtwork.Read(chestArtBytes);
                }
                if (Godot.FileAccess.FileExists("res://assets/oracle/ages-key-door.orkd"))
                {
                    using var keyDoorBytes = openPack("ages-key-door", "orkd");
                    keyDoor = KeyDoorReplay.Read(keyDoorBytes, shutterTiles[0xa0]);
                }
                if (makuReplay is (MakuReplay.PastKeyDoor or MakuReplay.PastWestStairs or MakuReplay.PastConnectedRupees or MakuReplay.PastNorthSwitch or MakuReplay.PastStalfos or MakuReplay.PastStalfosEast or MakuReplay.PastHeartPiece or MakuReplay.PastTree or MakuReplay.PastSprout or MakuReplay.PastSouthGate or MakuReplay.PastMoblin or MakuReplay.PastMoblinSword) && keyDoor is null)
                    throw new IOException("Generate the original key-door replay pack first.");
                if (makuReplay is MakuReplay.PastChestReturn or MakuReplay.PastKeyDoor or MakuReplay.PastWestStairs or MakuReplay.PastConnectedRupees or MakuReplay.PastNorthSwitch or MakuReplay.PastStalfos or MakuReplay.PastStalfosEast or MakuReplay.PastHeartPiece or MakuReplay.PastTree or MakuReplay.PastSprout or MakuReplay.PastSouthGate or MakuReplay.PastMoblin or MakuReplay.PastMoblinSword)
                {
                    using var returnBytes = openPack("ages-chest-return", "orcr");
                    chestReturn = ChestReturnReplay.Read(returnBytes);
                }
                using var floorArt = openPack("ages-floor-parts", "orba");
                revealPuffArt = FloorPartArtwork.Read(floorArt, game).RevealPuffRgba;
                if (makuReplay == MakuReplay.PastSouthGate || rescueGate)
                {
                    using var tileBytes = openPack("ages-south-gate", "orgt");
                    var recipe = catalog.TileSequenceIn(1, MakuWalk.TreeRoom)
                        ?? throw new InvalidDataException("Missing the native proof's timed tile sequence.");
                    tileReplay = TileSequenceReplay.Read(tileBytes, recipe, revealPuffArt);
                }
                if (blockStairs(west.Layout.Index) is { } stair)
                {
                    using var westAtlas = openPack($"ages-atlas-{TilesetAtlas.Key(west.Tileset)}", "orta");
                    stairTile = TilesetAtlas.Read(westAtlas, game, west.Tileset).RenderMetatileRgb(stair.Rule.RevealedTile);
                }
                if (makuReplay is MakuReplay.None or MakuReplay.PastConnectedRupees or MakuReplay.PastNorthSwitch or MakuReplay.PastStalfos or MakuReplay.PastStalfosEast or MakuReplay.PastHeartPiece or MakuReplay.PastTree or MakuReplay.PastSprout or MakuReplay.PastSouthGate or MakuReplay.PastMoblin or MakuReplay.PastMoblinSword)
                {
                    var rewardRoom = catalog.MakuRupeeRoom();
                    using var itemBytes = openPack("ages-maku-rupee", "orrp");
                    using var rewardBoxBytes = openPack("ages-maku-rupee", "ordg");
                    rewardArt = RupeeRewardCapture.Read(itemBytes);
                    var stairRule = blockStairs(west.Layout.Index)?.Rule
                        ?? throw new InvalidDataException("Missing the native block and stair triggers.");
                    var passage = LoadSideViewStairLink(gameName, new(4, west.Layout.Index), west.Tileset, stairRule,
                        new(6, rewardRoom.Layout.Index));
                    var pickup = LoadNativeRupeePickup(gameName, passage.Destination);
                    var rewardText = readTextbox(rewardBoxBytes, pickup.Treasure.Text);
                    var chamber = new LogicalRoomGround(passage.Destination, rewardRoom.Tileset,
                        LoadCollision(rewardRoom), LoadTerrain(rewardRoom));
                    sidePassage = new(passage, chamber, new(pickup, rewardText));
                    rooms.Add(rewardRoom.Layout.Index, loadBackground(gameName, rewardRoom));
                    if (makuReplay is MakuReplay.PastConnectedRupees or MakuReplay.PastNorthSwitch or MakuReplay.PastStalfos or MakuReplay.PastStalfosEast or MakuReplay.PastHeartPiece or MakuReplay.PastTree or MakuReplay.PastSprout or MakuReplay.PastSouthGate or MakuReplay.PastMoblin or MakuReplay.PastMoblinSword)
                    {
                        using var connectedBytes = openPack("ages-connected-rupees", "orrr");
                        connectedRupees = ConnectedRupeeReplay.Read(connectedBytes);
                    }
                    if (makuReplay is MakuReplay.PastNorthSwitch or MakuReplay.PastStalfos or MakuReplay.PastStalfosEast or MakuReplay.PastHeartPiece or MakuReplay.PastTree or MakuReplay.PastSprout or MakuReplay.PastSouthGate or MakuReplay.PastMoblin or MakuReplay.PastMoblinSword)
                    {
                        using var northSwitchBytes = openPack("ages-north-switch", "orns");
                        northSwitch = NorthSwitchReplay.Read(northSwitchBytes, pressureArt.Switch);
                    }
                    if (Godot.FileAccess.FileExists("res://assets/oracle/ages-stalfos.orst"))
                    {
                        using var stalfosBytes = openPack("ages-stalfos", "orst");
                        stalfos = StalfosCapture.Read(stalfosBytes);
                    }
                    if (makuReplay is MakuReplay.PastStalfosEast or MakuReplay.PastHeartPiece or MakuReplay.PastTree or MakuReplay.PastSprout or MakuReplay.PastSouthGate or MakuReplay.PastMoblin or MakuReplay.PastMoblinSword)
                    {
                        using var combatBytes = openPack("ages-stalfos-east", "orse");
                        stalfosEast = StalfosEastReplay.Read(combatBytes);
                    }
                    if (makuReplay is (MakuReplay.PastStalfos or MakuReplay.PastStalfosEast or MakuReplay.PastHeartPiece or MakuReplay.PastTree or MakuReplay.PastSprout or MakuReplay.PastSouthGate or MakuReplay.PastMoblin or MakuReplay.PastMoblinSword) && stalfos is null)
                        throw new IOException("Generate the original Stalfos proof first.");
                }
                if (Godot.FileAccess.FileExists("res://assets/oracle/ages-heart-piece.orhp") &&
                    Godot.FileAccess.FileExists("res://assets/oracle/ages-heart-piece.ordg"))
                {
                    using var heartArtBytes = openPack("ages-heart-piece", "orhp");
                    using var heartTextBytes = openPack("ages-heart-piece", "ordg");
                    heartArt = GroundTreasureArtwork.Read(heartArtBytes);
                    heartText = readTextbox(heartTextBytes, 0x17);
                }
                if (makuReplay == MakuReplay.PastHeartPiece)
                {
                    if (heartText is null)
                        throw new IOException("Generate the original heart pickup artwork and text first.");
                    using var heartRouteBytes = openPack("ages-heart-route", "orhr");
                    heartReplay = GroundTreasureReplay.Read(heartRouteBytes);
                }
                if (makuReplay is MakuReplay.PastWestStairs or MakuReplay.PastConnectedRupees or MakuReplay.PastNorthSwitch or MakuReplay.PastStalfos or MakuReplay.PastStalfosEast or MakuReplay.PastHeartPiece or MakuReplay.PastTree or MakuReplay.PastSprout or MakuReplay.PastSouthGate or MakuReplay.PastMoblin or MakuReplay.PastMoblinSword)
                {
                    using var westBytes = openPack("ages-west-stairs", "orws");
                    westStairs = WestStairReplay.Read(westBytes);
                }
            }
            else
            {
                var tree = catalog.MakuPassage(MakuWalk.TreeRoom);
                rooms.Add(MakuWalk.TreeRoom, loadBackground(gameName, tree));
                treeCollision = LoadCollision(tree);
                for (var room = MakuWalk.PathTopRoom; room <= MakuWalk.PathRoom; room++)
                    AddDungeon(room, catalog.MakuPath(room));
                var story = Option(args, "--maku-state=") switch
                {
                    null or "4" => (byte)4,
                    "7" => (byte)7,
                    _ => throw new ArgumentException("Choose Maku Tree state 4 or 7."),
                };
                using var makuArtwork = openPack("ages-maku-tree", "ormk");
                artwork = MakuTreeArtwork.Read(makuArtwork, story);
                if (story == 4)
                {
                    using var adviceBytes = openPack("ages-maku-advice", "ordg");
                    var placement = catalog.NpcTalkIn(0, tree.Layout.Index).Single();
                    advice = new NpcDialogue(placement, readTextbox(adviceBytes, (byte)placement.Text));
                }
            }
            using var sprite = openPack(gameName, "orlw");
            using var titleBytes = openPack(pastRoad ? "ages-maku-past-title" : "ages-maku-title", "ordg");
            using var drops = openPack(gameName, "orir");
            var itemDrops = ItemDropRules.Read(drops, game);
            var walk = new MakuWalk(movement, treeCollision,
                LoadCollision(lynna), LoadTerrain(lynna), road, past: pastRoad, floor: catalog.MakuRoadFloor(pastRoad),
                enemyObjects: pastObjects is null ? null : index => pastObjects.Select(4, index), actorMotion: actorMotion, flyingContact: keese?.Contact, sword: sword,
                floorBlocks: floorBlocks, canSpawnOnTile: spawnAllowed,
                enemyShutters: enemyShutters, itemDrops: itemDrops, triggerRewards: triggerRewards,
                chests: chestText is not null ? catalog.ChestIn : null, dungeonIndex: pastRoad ? (byte)13 : (byte)0, keyDoors: keyDoors, entryShutters: entryShutters, blockStairs: blockStairs, sidePassage: sidePassage, stalfosContact: stalfos?.Contact, blockGates: room => roomLayouts.TryGetValue(room, out var layout)
                    ? pastObjects?.InitialFloorBlockTrigger(new(4, room), layout) : null, groundTreasures: heartText is null ? null : (group, room) => pastObjects?.FixedHeartPiece(new(group, room)),
                dungeonTerrain: dungeonTerrain, treeTerrain: treeTerrain, tileWarps: catalog.TileWarpsIn, roomNpcs: roomNpc is null ? null : catalog.NpcTalkIn, tileSequences: catalog.TileSequenceIn, edgeWarps: catalog.EdgeWarpsIn,
                encounter: catalog.EncounterIn, archerContact: archer?.Body,
                initialStoryFlags: !continuousRescue && roomNpc is { Placement.RequiredStoryFlag: not 0 } savedNpc
                    ? [savedNpc.Placement.RequiredStoryFlag] : null,
                triggerGates: triggerGates,
                floorSwitches: pastObjects is null ? null : (index, tiles) => roomLayouts.TryGetValue(index, out var layout)
                    ? RoomFloorSwitches.Admit(tiles, pastObjects.Select(4, index), tile => layout.TileAt(tile & 15, tile >> 4)) : null);
            var title = readTextbox(titleBytes, pastRoad ? (byte)0x0d : (byte)0);
            var probe = new MakuCrossingProbe { Position = new Vector2(8, 24), TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
            probe.Initialize(walk, LinkWalkSprite.Read(sprite, game), rooms, artwork, advice, title, makuReplay, shutter, keese, sword, puff, gels, shutterTiles, pressureArt, revealPuffArt, stayOpen: args.Contains("--replay-maku-east") || args.Contains("--replay-maku-gels") || args.Contains("--replay-maku-gel-latch") || args.Contains("--replay-maku-gel-sword") || args.Contains("--replay-maku-gel-clear") || args.Contains("--replay-maku-pressure-chest") || args.Contains("--replay-maku-chest-key") || args.Contains("--replay-maku-chest-return") || args.Contains("--replay-maku-key-door") || args.Contains("--replay-maku-west-stairs") || args.Contains("--replay-maku-connected-rupees") || args.Contains("--replay-maku-north-switch") || args.Contains("--replay-maku-stalfos") || args.Contains("--replay-maku-stalfos-east") || args.Contains("--replay-maku-heart-piece") || args.Contains("--replay-maku-past-tree") || args.Contains("--replay-maku-saved-sprout") || args.Contains("--replay-maku-south-gate") || args.Contains("--replay-maku-masked-moblin") || args.Contains("--replay-maku-moblin-sword") || args.Contains("--replay-maku-arrows") || args.Contains("--replay-maku-arrow-deflect") || args.Contains("--replay-maku-rescue-battle") || showcaseGate || showcaseFarewell || args.Contains("--replay-maku-rescue-intro") || args.Contains("--replay-maku-rescue-continuous") || showcaseObserver || showcaseRevisit,
                chestText: chestText, chestArt: chestArt, chestReturn: chestReturn, keyDoor: keyDoor, westStairs: westStairs, stairTile: stairTile, rewardArt: rewardArt, connectedRupees: connectedRupees, northSwitch: northSwitch, stalfos: stalfos, stalfosEast: stalfosEast, heartReplay: heartReplay, heartArt: heartArt, heartText: heartText, treeReplay: treeReplay, roomNpc: roomNpc, npcArt: npcArt, npcReplay: npcReplay, tileReplay: tileReplay, archer: archer, arrows: arrows, arrowScenario: arrowScenario, battleReplay: rescueReplay, battleText: battleText, aftermathReplay: aftermathReplay, departureReplay: departureReplay, openingCapture: openingCapture, openingArt: openingArt, continuousReplay: continuousReplay, revisitReplay: revisitReplay, observerReplay: observerReplay, showcaseObserver: showcaseObserver, showcaseFarewell: showcaseFarewell, showcaseGate: showcaseGate);
            if (showcaseGelLoot)
                probe.EnableGroundDrops(readGroundDropArt(gameName), gelLoot);
            addPreview(probe);
            return null;

            RoomCollision LoadCollision(RoomEntry entry)
            {
                using var collision = openPack($"ages-collision-{entry.Variant}", "orcl");
                return RoomCollision.Read(collision, game, entry);
            }

            RoomTerrain LoadTerrain(RoomEntry entry)
            {
                using var terrain = openPack($"ages-terrain-{entry.Variant}", "ortr");
                return RoomTerrain.Read(terrain, game, entry);
            }

            void AddDungeon(byte room, RoomEntry entry)
            {
                road.Add(room, LoadCollision(entry));
                dungeonTerrain.Add(room, LoadTerrain(entry));
                rooms.Add(room, loadBackground(gameName, entry));
            }
        }

        var checkCrossing = args.Any(arg => arg is "--check-temple-crossing" or "--check-temple-south");
        var replayCrossing = args.Any(arg => arg is "--replay-temple-crossing" or "--replay-temple-south");
        var frontDuel = args.Contains("--temple-duel-front");
        var defeat = args.Contains("--temple-defeat");
        var rearDuel = args.Contains("--temple-duel-rear") || defeat;
        var duel = frontDuel || rearDuel;
        var contactPreview = duel || args.Contains("--temple-contact-preview");
        var ordinaryTemplePreview = args.Contains("--temple-crossing") && !checkCrossing && !replayCrossing && !contactPreview;
        if (ordinaryTemplePreview)
        {
            if (game != Game.Seasons || args.Any(arg => arg.StartsWith("--entry=", StringComparison.Ordinal) ||
                    arg.StartsWith("--room=", StringComparison.Ordinal) || arg.StartsWith("--logical-room=", StringComparison.Ordinal) ||
                    arg.StartsWith("--season=", StringComparison.Ordinal) || arg.StartsWith("--spawn-tile=", StringComparison.Ordinal) || arg == "--lava"))
                throw new ArgumentException("The crossing starts in default spring Seasons Temple Remains.");
            args = [.. args, "--logical-room=0014", "--play-room", "--room-actors", "--fixture-sword"];
        }
        if (checkCrossing || replayCrossing || contactPreview)
        {
            if (game != Game.Seasons || args.Any(arg => arg.StartsWith("--entry=", StringComparison.Ordinal) ||
                    arg.StartsWith("--room=", StringComparison.Ordinal) || arg.StartsWith("--season=", StringComparison.Ordinal) || arg == "--lava"))
                throw new ArgumentException("The crossing is fixed to default spring Seasons Temple Remains.");

            using var admission = openPack(gameName, "orad");
            var catalog = RoomEntryCatalog.Read(admission, game);
            var start = catalog.TempleRemains(Season.Spring, lava: false);
            var destination = catalog.TempleRemainsEast();
            var south = catalog.TempleRemainsSouth();
            using var walkBytes = openPack(gameName, "orwk");
            using var startBytes = openPack($"{gameName}-collision-{start.Variant}", "orcl");
            using var destinationBytes = openPack($"{gameName}-collision-{destination.Variant}", "orcl");
            using var startTerrain = openPack($"seasons-terrain-{start.Variant}", "ortr");
            using var destinationTerrain = openPack($"seasons-terrain-{destination.Variant}", "ortr");
            using var southCollision = openPack($"seasons-collision-{south.Variant}", "orcl");
            using var southTerrain = openPack($"seasons-terrain-{south.Variant}", "ortr");
            var crossing = new TempleCrossingProbe { Position = new Vector2(8, 24), TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
            var southernCollision = RoomCollision.Read(southCollision, game, south);
            using var roomEdges = openPack(gameName, "orst");
            using var roomWarps = openPack(gameName, "orwp");
            var walk = new TempleRemainsFixture(GroundWalking.Read(walkBytes, game),
                OverworldEdges.Read(roomEdges, game), WarpCatalog.Read(roomWarps, game),
                new(start.Layout, start.Tileset, RoomCollision.Read(startBytes, game, start),
                    RoomTerrain.Read(startTerrain, game, start)),
                new(destination.Layout, destination.Tileset, RoomCollision.Read(destinationBytes, game, destination),
                    RoomTerrain.Read(destinationTerrain, game, destination)),
                new(south.Layout, south.Tileset, southernCollision, RoomTerrain.Read(southTerrain, game, south)),
                initialRoom: contactPreview ? TempleRemainsFixture.SouthRoom : TempleRemainsFixture.WestRoom,
                initialPosition: contactPreview
                    ? new WalkingPosition(frontDuel ? (ushort)0x5100 : rearDuel ? (ushort)0x2f00 : (ushort)0x4400, 0x6800)
                    : null);
            using var spriteBytes = openPack(gameName, "orlw");
            using var swordBytes = openPack("seasons-link-swing", "orsw");
            using var enemyBytes = openPack("seasons-temple-darknut", "orde");
            using var deathBytes = openPack("seasons-temple-defeat", "ordp");
            var backgrounds = new Dictionary<byte, Texture2D>
            {
                [TempleRemainsFixture.WestRoom] = loadBackground(gameName, start),
                [TempleRemainsFixture.EastRoom] = loadBackground(gameName, destination),
                [TempleRemainsFixture.SouthRoom] = loadBackground(gameName, south),
            };
            crossing.Initialize(walk, backgrounds, LinkWalkSprite.Read(spriteBytes), LinkSwordArtwork.Read(swordBytes),
                DarknutCapture.Read(enemyBytes, TempleRemainsFixture.SouthRoom), DeathPuffArtwork.Read(deathBytes),
                southernCollision, checkCrossing || replayCrossing, checkCrossing,
                args.Any(arg => arg is "--check-temple-south" or "--replay-temple-south"), duel, defeat);
            addPreview(crossing);
            return null;
        }

        return new(args, new(showcaseSharedReward, checkSharedReward, pitStart, sharedStairFixture, checkLadderStart,
            directSideReward, sharedBracelet, sharedMakuRescue, sharedAdultTree, adultTreeState, ordinaryTemplePreview));
    }

    private ScriptedRupeePickup LoadNativeRupeePickup(string gameName, LayoutAddress room)
    {
        using var scriptsPack = openPack(gameName, "orsc");
        using var objectsPack = openPack(gameName, "orob");
        using var tilesetPack = openPack(gameName, "orat");
        using var treasuresPack = openPack(gameName, "orur");
        var scripts = DungeonScriptCatalog.Read(scriptsPack, game);
        var objects = RoomObjectCatalog.Read(objectsPack, game);
        var dungeon = RoomTilesetCatalog.Read(tilesetPack, game).AgesRoom(room.Group, room.Index).DungeonIndex;
        return scripts.RupeePickup(objects.Select(room.Group, room.Index), dungeon, RupeeTreasureCatalog.Read(treasuresPack))
            ?? throw new InvalidDataException("The generated data did not supply the original Rupee producer.");
    }

    private Func<byte, BlockStairAdmission?> LoadBlockStairs(string gameName)
    {
        using var scripts = openPack(gameName, "orsc");
        using var objects = openPack(gameName, "orob");
        var catalog = DungeonScriptCatalog.Read(scripts, game);
        var records = RoomObjectCatalog.Read(objects, game);
        using var tilePack = openPack(gameName, "orat");
        var tilesets = RoomTilesetCatalog.Read(tilePack, game);
        using var layoutBytes = openPack(gameName, "orly");
        var layouts = LayoutPack.Read(layoutBytes, game);
        return room =>
        {
            var selected = tilesets.AgesRoom(4, room);
            return records.BlockStairIn(new(4, room), layouts.Get(selected.Layout), catalog, selected.DungeonIndex);
        };
    }

    private SideViewStairLink LoadSideViewStairLink(string gameName, LayoutAddress source, TilesetFields tileset,
        BlockStairRule stair, LayoutAddress expectedDestination)
    {
        using var warps = openPack(gameName, "orwp");
        using var surfaces = openPack(gameName, "orws");
        var link = SideViewStairLink.Find(WarpCatalog.Read(warps, game), WarpSurfaces.Read(surfaces, game),
            source, stair.Stair, stair.RevealedTile, (byte)((tileset.DungeonAndCollision >> 4) & 7));
        if (link is null || link.Destination != expectedDestination)
            throw new InvalidDataException("Missing the native stair passage and its reciprocal exit.");
        return link;
    }
}

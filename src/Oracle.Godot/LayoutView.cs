using Godot;
using Oracle.Core;
using System.Globalization;
using System.Security.Cryptography;

namespace Oracle.Desktop;

/// <summary>Development-only view of one generated layout, not a game renderer.</summary>
public partial class LayoutView : Node2D
{
    private RoomLayout? _layout;
    private ImageTexture? _background;
    private LayoutAddress _address;
    private LayoutAddress? _logicalAddress;
    private bool _assembledBackground;
    private Game _game;
    private bool _startupPlay;

    private LogicalRoomWalkPreview? _textboxAudioSink;

    private NativeTextbox ReadTextbox(Stream source, byte expectedIndex, DialogueFont? font = null, string? name = null)
        => NativeTextbox.Read(source, expectedIndex, font, name,
            command => _textboxAudioSink?.PlayTextboxCommand(command));

    public override void _Ready() => Open(OS.GetCmdlineUserArgs());

    private void Open(string[] args, ProloguePresentation? prologue = null, StartupSession? session = null)
    {
        try
        {
            if (args.Length == 0 && prologue is null)
            {
                var selector = new GameSelectorView();
                var saves = ProjectSettings.GlobalizePath("user://clean-room-startup-v1");
                var ages = new StartupSaveDirectory(saves, Game.Ages);
                var seasons = new StartupSaveDirectory(saves, Game.Seasons);
                selector.Initialize(OpenStartupPack, game => game == Game.Ages ? ages : seasons);
                selector.GameSelected += game =>
                {
                    selector.QueueFree();
                    Open([$"--game={game.ToString().ToLowerInvariant()}"]);
                };
                AddChild(selector);
                return;
            }
            _game = ParseGame(Option(args, "--game=") ?? "ages");
            var gameName = _game.ToString().ToLowerInvariant();
            var verifyGameplayAudio = args.Contains("--check-gameplay-audio");
            if (prologue is null && (args.Contains("--startup-preview") || args.All(arg =>
                arg.StartsWith("--game=", StringComparison.Ordinal) || arg == "--check-gameplay-audio")))
            {
                HandheldDisplay.Fit(GetWindow());
                var startup = new StartupHost { TextureFilter = TextureFilterEnum.Nearest };
                var directory = ProjectSettings.GlobalizePath("user://clean-room-startup-v1");
                startup.Initialize(_game, OpenStartupPack, new StartupSaveDirectory(directory, _game), OpenFrontendSound);
                AudioStreamWav? OpenFrontendSound(FileMenuSound effect)
                {
                    using var pack = TryOpenPack($"{gameName}-sound-{(byte)effect:x2}", "orau");
                    if (pack is not null)
                        return GameplayAudioPlayer.CreateStream(NativeSoundClip.Read(pack, _game, (byte)effect));
                    var selector = effect is FileMenuSound.Confirm ? "confirm" : effect is FileMenuSound.Move ? "move" : null;
                    using var wav = selector is null ? null : TryOpenPack($"{gameName}-selector-{selector}", "wav");
                    return wav is null ? null : StartupAttractView.LoadSound(wav);
                }
                startup.PlayRequested += (presentation, startupFile) =>
                {
                    startup.QueueFree();
                    Open(verifyGameplayAudio ? [$"--game={gameName}", "--check-gameplay-audio"] : [$"--game={gameName}"],
                        presentation, startupFile);
                };
                AddChild(startup);
                return;
            }
            var checkSwordChest = args.Contains("--check-first-sword");
            var replaySwordChest = args.Contains("--replay-first-sword");
            var replaySwordReturn = args.Contains("--replay-first-sword-return");
            var replaySwordEquip = args.Contains("--replay-first-sword-equipped");
            var replaySwordEntrance = args.Contains("--replay-first-sword-entry");
            var replaySwordKeese = args.Contains("--replay-first-sword-keese");
            if (replaySwordKeese || checkSwordChest || replaySwordChest || replaySwordReturn || replaySwordEquip || replaySwordEntrance || args.Contains("--first-sword"))
            {
                if (_game != Game.Seasons)
                    throw new ArgumentException("The first-sword chamber preview is Seasons only.");
                using var admission = OpenPack(gameName, "orad");
                var catalog = RoomEntryCatalog.Read(admission, _game);
                var room = catalog.FirstSwordChamber();
                using var swordLayoutBytes = OpenPack(gameName, "orly");
                using var walkBytes = OpenPack(gameName, "orwk");
                using var collisionBytes = OpenPack($"{gameName}-collision-{room.Variant}", "orcl");
                using var terrainBytes = OpenPack($"{gameName}-terrain-{room.Variant}", "ortr");
                using var capture = OpenPack("seasons-first-sword", "orsf");
                using var dialog = OpenPack("seasons-first-sword", "ordg");
                using var link = OpenPack(gameName, "orlw");
                var recipe = catalog.ScriptedChest ?? throw new InvalidDataException("Missing the native scripted chest.");
                var destination = catalog.FirstSwordReturn();
                using var destinationCollision = OpenPack($"{gameName}-collision-{destination.Variant}", "orcl");
                using var destinationTerrain = OpenPack($"{gameName}-terrain-{destination.Variant}", "ortr");
                using var returnProof = OpenPack("seasons-first-sword", "orsr");
                using var equipmentProof = OpenPack("seasons-first-sword", "oreq");
                using var swordArtwork = OpenPack("seasons-link-swing", "orsw");
                var entrance = catalog.FirstSwordEntranceRoom();
                var doorway = catalog.FirstSwordEntrance ?? throw new InvalidDataException("Missing the native cave entry.");
                using var entranceCollision = OpenPack($"{gameName}-collision-{entrance.Variant}", "orcl");
                using var entranceTerrain = OpenPack($"{gameName}-terrain-{entrance.Variant}", "ortr");
                using var doorwayProof = OpenPack("seasons-first-sword", "orde");
                using var enemyMotion = OpenPack(gameName, "orfl");
                using var keeseProof = OpenPack("seasons-first-sword", "orfk");
                using var objectBytes = OpenPack(gameName, "orob");
                var objects = RoomObjectCatalog.Read(objectBytes, _game);
                var cave = new DoorwayPreviewSetup(entrance, RoomCollision.Read(entranceCollision, _game, entrance),
                    RoomTerrain.Read(entranceTerrain, _game, entrance), LoadBackground(gameName, entrance), doorway, DoorwayCapture.Read(doorwayProof),
                    ActorMotion.Read(enemyMotion, _game), objects.FixedEnemies(4, entrance.Layout.Index, 0x32, 0).ToArray(),
                    FixedKeeseCapture.Read(keeseProof));
                var node = new ScriptedChestPreview { Position = new Vector2(8, 24), TextureFilter = TextureFilterEnum.Nearest };
                node.Initialize(_game, room, GroundWalking.Read(walkBytes, _game), RoomCollision.Read(collisionBytes, _game, room),
                    RoomTerrain.Read(terrainBytes, _game, room), LayoutPack.Read(swordLayoutBytes, _game).Get(room.Layout), recipe,
                    ScriptedChestCapture.Read(capture), ReadTextbox(dialog, (byte)recipe.Text), LinkWalkSprite.Read(link, _game),
                    LoadBackground(gameName, room), "Hero's Cave • First sword", checkSwordChest, replaySwordChest, replaySwordReturn,
                    destination, RoomCollision.Read(destinationCollision, _game, destination),
                    RoomTerrain.Read(destinationTerrain, _game, destination), LoadBackground(gameName, destination),
                    TreasureReturnCapture.Read(returnProof), EquipReturnCapture.Read(equipmentProof),
                    LinkSwordArtwork.Read(swordArtwork, _game), replaySwordEquip,
                    cave, replaySwordEntrance, replaySwordKeese);
                AddChild(node);
                return;
            }

            if (args.Contains("--check-walk"))
            {
                using var walkBytes = OpenPack(gameName, "orwk");
                var probe = new WalkingProbe();
                probe.Initialize(_game, GroundWalking.Read(walkBytes, _game));
                AddChild(probe);
                return;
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
                if (_game != Game.Ages || checkPush || checkRewardRoute || args.Any(arg =>
                    arg.StartsWith("--entry=", StringComparison.Ordinal) || arg.StartsWith("--room=", StringComparison.Ordinal) ||
                    arg.StartsWith("--logical-room=", StringComparison.Ordinal) || arg.StartsWith("--spawn-tile=", StringComparison.Ordinal)))
                    throw new ArgumentException("The shared stair fixture starts in Ages Maku Road without another room or replay.");
                args = [.. args, "--logical-room=0409", "--play-room", "--room-actors"];
            }
            if (checkPush || checkRewardRoute)
            {
                if (_game != Game.Ages)
                    throw new ArgumentException("The Maku Road pushblock fixture is available in Ages only.");
                using var admissionBytes = OpenPack(gameName, "orad");
                var catalog = RoomEntryCatalog.Read(admissionBytes, _game);
                var pushRoom = catalog.MakuPushRoom();
                using var walking = OpenPack(gameName, "orwk");
                using var collision = OpenPack($"ages-collision-{pushRoom.Variant}", "orcl");
                using var sprite = OpenPack(gameName, "orlw");
                using var capture = OpenPack("ages-maku-push", "orpb");
                using var terrain = OpenPack($"ages-terrain-{pushRoom.Variant}", "ortr");
                var motion = GroundWalking.Read(walking, _game);
                var puzzleCollision = RoomCollision.Read(collision, _game, pushRoom);
                var puzzleTerrain = RoomTerrain.Read(terrain, _game, pushRoom);
                using var layouts = OpenPack(gameName, "orly");
                var layout = LayoutPack.Read(layouts, _game).Get(pushRoom.Layout);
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
                var probe = new MakuPushProbe { Position = new Vector2(8, 24), TextureFilter = TextureFilterEnum.Nearest };
                var pushCapture = MakuPushCapture.Read(capture);
                probe.Initialize(walk, drawDestination, pushCapture, LinkWalkSprite.Read(sprite, _game),
                    LoadBackground(gameName, pushRoom), LoadBackground(gameName, rewardRoom));
                if (checkRewardRoute)
                {
                    using var rewardCollision = OpenPack($"ages-collision-{rewardRoom.Variant}", "orcl");
                    using var rewardTerrain = OpenPack($"ages-terrain-{rewardRoom.Variant}", "ortr");
                    using var itemBytes = OpenPack("ages-maku-rupee", "orrp");
                    using var textBytes = OpenPack("ages-maku-rupee", "ordg");
                    var item = RupeeRewardCapture.Read(itemBytes);
                    var pickup = LoadNativeRupeePickup(gameName, passage.Destination);
                    var text = ReadTextbox(textBytes, pickup.Treasure.Text);
                    var chamber = new SideRoomRewardWalk(motion, RoomCollision.Read(rewardCollision, _game, rewardRoom),
                        RoomTerrain.Read(rewardTerrain, _game, rewardRoom), passage.Entrance.Position, passage.Entrance.Facing,
                        new GroundRupeeReward(pickup.Position, pickup.Treasure.Amount, initialFlags: 0));
                    probe.Connect(new SideRoomRewardRoute(walk, new RoomRewardSession(chamber, text)), item, checkRewardRoute);
                }
                AddChild(probe);
                return;
            }

            var checkRupee = args.Contains("--check-maku-rupee");
            var checkLadderStart = args.Contains("--maku-reward-ladders");
            var directSideReward = args.Contains("--maku-rupee") || checkLadderStart;
            if (directSideReward)
            {
                if (_game != Game.Ages || checkRupee || args.Any(arg =>
                    arg.StartsWith("--entry=", StringComparison.Ordinal) || arg.StartsWith("--room=", StringComparison.Ordinal) ||
                    arg.StartsWith("--logical-room=", StringComparison.Ordinal) || arg.StartsWith("--spawn-tile=", StringComparison.Ordinal)))
                    throw new ArgumentException("The side reward preview starts in Ages Maku Road without another room or replay.");
                args = [.. args, "--logical-room=0605", "--play-room", "--room-actors"];
            }
            if (checkRupee)
            {
                if (_game != Game.Ages)
                    throw new ArgumentException("The Maku Road reward fixture is available in Ages only.");
                using var admissionBytes = OpenPack(gameName, "orad");
                var rewardRoom = RoomEntryCatalog.Read(admissionBytes, _game).MakuRupeeRoom();
                using var walking = OpenPack(gameName, "orwk");
                using var collision = OpenPack($"ages-collision-{rewardRoom.Variant}", "orcl");
                using var sprite = OpenPack(gameName, "orlw");
                using var rewardBytes = OpenPack("ages-maku-rupee", "orrp");
                using var textBytes = OpenPack("ages-maku-rupee", "ordg");
                var capture = RupeeRewardCapture.Read(rewardBytes);
                var pickup = LoadNativeRupeePickup(gameName, new(6, rewardRoom.Layout.Index));
                using var terrain = OpenPack($"ages-terrain-{rewardRoom.Variant}", "ortr");
                var walk = new SideRoomRewardWalk(GroundWalking.Read(walking, _game),
                    RoomCollision.Read(collision, _game, rewardRoom), RoomTerrain.Read(terrain, _game, rewardRoom),
                    new(0x6800, 0x4900), 1, new GroundRupeeReward(pickup.Position, pickup.Treasure.Amount, 0x10));
                var probe = new MakuRupeeProbe { Position = new Vector2(8, 24), TextureFilter = TextureFilterEnum.Nearest };
                probe.Initialize(walk, LinkWalkSprite.Read(sprite, _game), capture,
                    ReadTextbox(textBytes, pickup.Treasure.Text), LoadBackground(gameName, rewardRoom), check: true, fromStair: false);
                AddChild(probe);
                return;
            }

            var checkBracelet = args.Contains("--check-maku-bracelet");
            var checkThrow = args.Contains("--check-maku-bracelet-throw");
            var sharedBracelet = args.Contains("--maku-bracelet");
            if (sharedBracelet)
            {
                if (_game != Game.Ages || checkBracelet || checkThrow || args.Any(arg =>
                    arg.StartsWith("--entry=", StringComparison.Ordinal) || arg.StartsWith("--room=", StringComparison.Ordinal) ||
                    arg.StartsWith("--logical-room=", StringComparison.Ordinal) || arg.StartsWith("--spawn-tile=", StringComparison.Ordinal)))
                    throw new ArgumentException("The playable Ages bracelet fixture starts in Maku Road without another room or replay.");
                args = [.. args, "--logical-room=0403", "--play-room", "--fixture-bracelet"];
            }
            if (checkBracelet || checkThrow)
            {
                if (_game != Game.Ages)
                    throw new ArgumentException("The Power Bracelet lift fixture is available in Ages only.");
                using var admissionBytes = OpenPack(gameName, "orad");
                var braceletRoom = RoomEntryCatalog.Read(admissionBytes, _game).MakuPath(MakuWalk.NorthPathRoom);
                using var walking = OpenPack(gameName, "orwk");
                using var collision = OpenPack($"ages-collision-{braceletRoom.Variant}", "orcl");
                using var sprite = OpenPack(gameName, "orlw");
                using var capture = OpenPack("ages-maku-bracelet", "orbr");
                using var throwBytes = OpenPack("ages-maku-bracelet-throw", "orbt");
                var throwCapture = MakuBraceletThrowCapture.Read(throwBytes);
                var link = LinkWalkSprite.Read(sprite, _game);
                var braceletCapture = MakuBraceletCapture.Read(capture);
                var lift = new BraceletLift(GroundWalking.Read(walking, _game),
                    RoomCollision.Read(collision, _game, braceletRoom), link, throwCapture.Metatiles,
                    braceletRoom.Layout.Index, MakuBraceletCapture.Start, braceletCapture.Placement);
                var probe = new MakuBraceletProbe { Position = new Vector2(8, 24), TextureFilter = TextureFilterEnum.Nearest };
                probe.Initialize(lift, link, braceletCapture, throwCapture,
                    LoadBackground(gameName, braceletRoom), checkBracelet, checkThrow);
                AddChild(probe);
                return;
            }

            var checkPath = args.Contains("--check-maku-path");
            if (checkPath || args.Contains("--maku-path"))
            {
                if (_game != Game.Ages)
                    throw new ArgumentException("The Maku Path is available in Ages only.");
                using var admissionBytes = OpenPack(gameName, "orad");
                var pathEntry = RoomEntryCatalog.Read(admissionBytes, _game).MakuPath();
                using var walking = OpenPack(gameName, "orwk");
                using var collision = OpenPack($"ages-collision-{pathEntry.Variant}", "orcl");
                using var sprite = OpenPack(gameName, "orlw");
                using var edges = OpenPack(gameName, "orst");
                using var warps = OpenPack(gameName, "orwp");
                using var terrain = OpenPack($"ages-terrain-{pathEntry.Variant}", "ortr");
                var ground = new LogicalRoomGround(pathEntry.Layout, pathEntry.Tileset,
                    RoomCollision.Read(collision, _game, pathEntry), RoomTerrain.Read(terrain, _game, pathEntry));
                var walk = new LogicalRoomWalk(GroundWalking.Read(walking, _game), OverworldEdges.Read(edges, _game),
                    WarpCatalog.Read(warps, _game), _ => null, ground, new(0x7800, 0x9500));
                var probe = new MakuPathProbe { Position = new Vector2(8, 24), TextureFilter = TextureFilterEnum.Nearest };
                probe.Initialize(walk, LinkWalkSprite.Read(sprite, _game), LoadBackground(gameName, pathEntry), checkPath);
                AddChild(probe);
                return;
            }

            var sharedMakuRescue = args.Contains("--maku-rescue");
            var sharedAdultTree = args.Contains("--maku-tree-shared");
            byte? adultTreeState = null;
            if (sharedAdultTree)
            {
                if (_game != Game.Ages || args.Any(arg => arg.StartsWith("--entry=", StringComparison.Ordinal) ||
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
                if (_game != Game.Ages || makuReplay != MakuReplay.None || args.Any(arg =>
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
                if (_game != Game.Ages)
                    throw new ArgumentException("The Maku Road passage is available in Ages only.");
                using var admissionBytes = OpenPack(gameName, "orad");
                var catalog = RoomEntryCatalog.Read(admissionBytes, _game);
                var lynna = pastRoad ? catalog.PastMakuGate(inside: false) : catalog.MakuPassage(MakuWalk.TownRoom);
                var road = new Dictionary<byte, RoomCollision>();
                using var walkingPack = OpenPack(gameName, "orwk");
                var movement = GroundWalking.Read(walkingPack, _game);
                var rooms = new Dictionary<byte, Texture2D> { [MakuWalk.TownRoom] = LoadBackground(gameName, lynna) };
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
                    rooms.Add(MakuWalk.TreeRoom, LoadBackground(gameName, pastTree));
                    treeCollision = LoadCollision(pastTree);
                    treeTerrain = LoadTerrain(pastTree);
                    if (makuReplay is MakuReplay.PastTree or MakuReplay.PastSprout or MakuReplay.PastSouthGate or MakuReplay.PastMoblin or MakuReplay.PastMoblinSword)
                    {
                        using var routeBytes = OpenPack("ages-past-tree-route", "orpt");
                        treeReplay = TileWarpReplay.Read(routeBytes);
                    }
                    if (Godot.FileAccess.FileExists("res://assets/oracle/ages-saved-sprout.orna") &&
                        Godot.FileAccess.FileExists("res://assets/oracle/ages-saved-sprout.ordg"))
                    {
                        var placement = catalog.NpcTalkIn(1, MakuWalk.TreeRoom).Single();
                        using var actorBytes = OpenPack("ages-saved-sprout", "orna");
                        using var talkBytes = OpenPack("ages-saved-sprout", "ordg");
                        npcArt = NpcIdleArtwork.Read(actorBytes, placement);
                        roomNpc = new(placement, ReadTextbox(talkBytes, expectedIndex: (byte)placement.Text));
                    }
                    if ((rescueRevisit) && roomNpc is null)
                        throw new IOException("Generate the original saved Sprout animation and textbox first.");
                    if (makuReplay is MakuReplay.PastMoblin or MakuReplay.PastMoblinSword)
                    {
                        using var actorBytes = OpenPack("ages-masked-moblin", "ormb");
                        archer = CardinalArcherCapture.Read(actorBytes);
                        using var arrowBytes = OpenPack("ages-enemy-arrows", "orar");
                        arrows = EnemyArrowCapture.Read(arrowBytes);
                        if (rescueBattle)
                        {
                            var dialogue = catalog.EncounterIn(1, MakuWalk.TreeRoom)?.Dialogue
                                ?? throw new InvalidDataException("Missing rescue battle dialogue.");
                            if (!continuousRescue)
                            {
                                using var proofBytes = OpenPack("ages-rescue-battle", "orbd");
                                rescueReplay = EncounterDialogueCapture.Read(proofBytes);
                                rescueReplay.VerifyController(dialogue);
                            }
                            using var warningBytes = OpenPack("ages-rescue-warning", "ordg");
                            using var clearBytes = OpenPack("ages-rescue-clear", "ordg");
                            battleText = new()
                            {
                                [dialogue.LastEnemyText] = ReadTextbox(warningBytes, (byte)dialogue.LastEnemyText),
                                [dialogue.ClearedText] = ReadTextbox(clearBytes, (byte)dialogue.ClearedText)
                            };
                            if (rescueGate)
                            {
                                var aftermath = catalog.EncounterIn(1, MakuWalk.TreeRoom)?.Aftermath
                                    ?? throw new InvalidDataException("Missing rescue aftermath recipe.");
                                if (!continuousRescue)
                                {
                                    using var aftermathBytes = OpenPack("ages-rescue-gate", "orrg");
                                    aftermathReplay = EncounterAftermathCapture.Read(aftermathBytes);
                                }
                                using var thanksBytes = OpenPack("ages-rescue-thanks", "ordg");
                                using var farewellBytes = OpenPack("ages-rescue-farewell", "ordg");
                                battleText[aftermath.ThanksText] = ReadTextbox(thanksBytes, (byte)aftermath.ThanksText);
                                battleText[aftermath.FarewellText] = ReadTextbox(farewellBytes, (byte)aftermath.FarewellText);
                                if (rescueExit)
                                {
                                    var departure = catalog.EncounterIn(1, MakuWalk.TreeRoom)?.Departure
                                        ?? throw new InvalidDataException("Missing rescue departure recipe.");
                                    if (!continuousRescue)
                                    {
                                        using var departureBytes = OpenPack("ages-rescue-exit", "orre");
                                        departureReplay = RoomDepartureCapture.Read(departureBytes);
                                    }
                                    using var goodbyeBytes = OpenPack("ages-rescue-departure", "ordg");
                                    var line = departure.TextIds.Single();
                                    battleText[line] = ReadTextbox(goodbyeBytes, (byte)line);
                                }
                            }
                        }
                        if (rescueIntro)
                        {
                            var opening = catalog.EncounterIn(1, MakuWalk.TreeRoom)?.Opening
                                ?? throw new InvalidDataException("Missing rescue opening recipe.");
                            var encounterRoom = new LayoutAddress(1, MakuWalk.TreeRoom);
                            using var openingArtBytes = OpenPack($"{gameName}-{EncounterOpeningArtwork.ResourceKey(encounterRoom)}", "oroa");
                            openingArt = EncounterOpeningArtwork.Read(openingArtBytes, encounterRoom);
                            if (rescueIntro)
                            {
                                using var openingBytes = OpenPack(delayedIntro ? "ages-rescue-opening-delayed" : "ages-rescue-opening", "orri");
                                openingCapture = EncounterOpeningCapture.Read(openingBytes);
                            }
                            battleText ??= new();
                            foreach (var line in opening.Program.TextIds.Distinct())
                            {
                                using var textBytes = OpenPack($"{gameName}-{EncounterOpeningArtwork.TextResourceKey(encounterRoom, line)}", "ordg");
                                battleText[line] = ReadTextbox(textBytes, (byte)line);
                            }
                            if (continuousRescue)
                            {
                                using var continuityBytes = OpenPack("ages-rescue-continuous", "orrc");
                                continuousReplay = ContinuousRescueCapture.Read(continuityBytes);
                                if (rescueRevisit)
                                {
                                    using var revisitBytes = OpenPack("ages-rescue-revisit", "orrv");
                                    revisitReplay = RoomRevisitCapture.Read(revisitBytes);
                                }
                            }
                            if (continuousRescue)
                            {
                                using var observerBytes = OpenPack("ages-rescue-sprout", "orsp");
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
                        using var talkRoute = OpenPack("ages-saved-sprout-route", "ornt");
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
                    using var roadLayoutBytes = OpenPack(gameName, "orly");
                    var layout = LayoutPack.Read(roadLayoutBytes, _game);
                    var eastOfStalfos = catalog.PastMakuInterior(7);
                    AddDungeon(eastOfStalfos.Layout.Index, eastOfStalfos);
                    using var doorTemplateBytes = OpenPack(gameName, "ores");
                    using var doorObjectBytes = OpenPack(gameName, "orob");
                    var doorTemplates = DungeonShutterRules.Read(doorTemplateBytes);
                    pastObjects = RoomObjectCatalog.Read(doorObjectBytes, _game);
                    triggerGates = index => doorTemplates.TriggerGatesIn(new(4, index), pastObjects.Select(4, index)).ToArray();
                    using var triggerScriptBytes = OpenPack(gameName, "orsc");
                    using var triggerTilesetBytes = OpenPack(gameName, "orat");
                    var triggerScripts = DungeonScriptCatalog.Read(triggerScriptBytes, _game);
                    var triggerTilesets = RoomTilesetCatalog.Read(triggerTilesetBytes, _game);
                    using var spawnPack = OpenPack(gameName, "orsp");
                    var spawnSurfaces = EnemySpawnSurfaces.Read(spawnPack, _game);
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
                        using var data = OpenPack($"ages-metatiles-{MetatileProperties.Key(selected)}", "ormt");
                        return RoomRewardScripts.AdmitTriggerRewards(triggerScripts, objects, tiles,
                            MetatileProperties.Read(data, _game, selected), selected.DungeonIndex);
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
                    using var flightBytes = OpenPack(gameName, "orfl");
                    using var keeseBytes = OpenPack("ages-keese", "orke");
                    using var gelBytes = OpenPack("ages-gels", "orge");
                    actorMotion = ActorMotion.Read(flightBytes, _game);
                    gels = GelArtwork.Read(gelBytes);
                    keese = KeeseArtwork.Read(keeseBytes);
                    if (swordPreview)
                    {
                        using var swordBytes = OpenPack("ages-link-swing", "orsw");
                        using var puffBytes = OpenPack("ages-enemy-defeat", "ordp");
                        sword = LinkSwordArtwork.Read(swordBytes, Game.Ages);
                        puff = DeathPuffArtwork.Read(puffBytes, Game.Ages);
                    }
                    using var shutterBytes = OpenPack("ages-maku-shutter", "orgw");
                    shutter = ShutterCapture.Read(shutterBytes);
                    using var doorBytes = OpenPack("ages-dungeon-shutters", "orsh");
                    shutterTiles = ShutterArtwork.Read(doorBytes);
                    using var pressureBytes = OpenPack("ages-pressure-chest", "orpc");
                    pressureArt = PressureRevealArtwork.Read(pressureBytes);
                    if (catalog.ChestIn(4, 8) is { } chest &&
                        Godot.FileAccess.FileExists("res://assets/oracle/ages-small-key.orct") &&
                        Godot.FileAccess.FileExists("res://assets/oracle/ages-small-key.ordg"))
                    {
                        using var chestArtBytes = OpenPack("ages-small-key", "orct");
                        using var chestTextBytes = OpenPack("ages-small-key", "ordg");
                        chestText = ReadTextbox(chestTextBytes, chest.Text);
                        chestArt = ChestArtwork.Read(chestArtBytes);
                    }
                    if (Godot.FileAccess.FileExists("res://assets/oracle/ages-key-door.orkd"))
                    {
                        using var keyDoorBytes = OpenPack("ages-key-door", "orkd");
                        keyDoor = KeyDoorReplay.Read(keyDoorBytes, shutterTiles[0xa0]);
                    }
                    if (makuReplay is (MakuReplay.PastKeyDoor or MakuReplay.PastWestStairs or MakuReplay.PastConnectedRupees or MakuReplay.PastNorthSwitch or MakuReplay.PastStalfos or MakuReplay.PastStalfosEast or MakuReplay.PastHeartPiece or MakuReplay.PastTree or MakuReplay.PastSprout or MakuReplay.PastSouthGate or MakuReplay.PastMoblin or MakuReplay.PastMoblinSword) && keyDoor is null)
                        throw new IOException("Generate the original key-door replay pack first.");
                    if (makuReplay is MakuReplay.PastChestReturn or MakuReplay.PastKeyDoor or MakuReplay.PastWestStairs or MakuReplay.PastConnectedRupees or MakuReplay.PastNorthSwitch or MakuReplay.PastStalfos or MakuReplay.PastStalfosEast or MakuReplay.PastHeartPiece or MakuReplay.PastTree or MakuReplay.PastSprout or MakuReplay.PastSouthGate or MakuReplay.PastMoblin or MakuReplay.PastMoblinSword)
                    {
                        using var returnBytes = OpenPack("ages-chest-return", "orcr");
                        chestReturn = ChestReturnReplay.Read(returnBytes);
                    }
                    using var floorArt = OpenPack("ages-floor-parts", "orba");
                    revealPuffArt = FloorPartArtwork.Read(floorArt, _game).RevealPuffRgba;
                    if (makuReplay == MakuReplay.PastSouthGate || rescueGate)
                    {
                        using var tileBytes = OpenPack("ages-south-gate", "orgt");
                        var recipe = catalog.TileSequenceIn(1, MakuWalk.TreeRoom)
                            ?? throw new InvalidDataException("Missing the native proof's timed tile sequence.");
                        tileReplay = TileSequenceReplay.Read(tileBytes, recipe, revealPuffArt);
                    }
                    if (blockStairs(west.Layout.Index) is { } stair)
                    {
                        using var westAtlas = OpenPack($"ages-atlas-{TilesetAtlas.Key(west.Tileset)}", "orta");
                        stairTile = TilesetAtlas.Read(westAtlas, _game, west.Tileset).RenderMetatileRgb(stair.Rule.RevealedTile);
                    }
                    if (makuReplay is MakuReplay.None or MakuReplay.PastConnectedRupees or MakuReplay.PastNorthSwitch or MakuReplay.PastStalfos or MakuReplay.PastStalfosEast or MakuReplay.PastHeartPiece or MakuReplay.PastTree or MakuReplay.PastSprout or MakuReplay.PastSouthGate or MakuReplay.PastMoblin or MakuReplay.PastMoblinSword)
                    {
                        var rewardRoom = catalog.MakuRupeeRoom();
                        using var itemBytes = OpenPack("ages-maku-rupee", "orrp");
                        using var rewardBoxBytes = OpenPack("ages-maku-rupee", "ordg");
                        rewardArt = RupeeRewardCapture.Read(itemBytes);
                        var stairRule = blockStairs(west.Layout.Index)?.Rule
                            ?? throw new InvalidDataException("Missing the native block and stair triggers.");
                        var passage = LoadSideViewStairLink(gameName, new(4, west.Layout.Index), west.Tileset, stairRule,
                            new(6, rewardRoom.Layout.Index));
                        var pickup = LoadNativeRupeePickup(gameName, passage.Destination);
                        var rewardText = ReadTextbox(rewardBoxBytes, pickup.Treasure.Text);
                        var chamber = new LogicalRoomGround(passage.Destination, rewardRoom.Tileset,
                            LoadCollision(rewardRoom), LoadTerrain(rewardRoom));
                        sidePassage = new(passage, chamber, new(pickup, rewardText));
                        rooms.Add(rewardRoom.Layout.Index, LoadBackground(gameName, rewardRoom));
                        if (makuReplay is MakuReplay.PastConnectedRupees or MakuReplay.PastNorthSwitch or MakuReplay.PastStalfos or MakuReplay.PastStalfosEast or MakuReplay.PastHeartPiece or MakuReplay.PastTree or MakuReplay.PastSprout or MakuReplay.PastSouthGate or MakuReplay.PastMoblin or MakuReplay.PastMoblinSword)
                        {
                            using var connectedBytes = OpenPack("ages-connected-rupees", "orrr");
                            connectedRupees = ConnectedRupeeReplay.Read(connectedBytes);
                        }
                        if (makuReplay is MakuReplay.PastNorthSwitch or MakuReplay.PastStalfos or MakuReplay.PastStalfosEast or MakuReplay.PastHeartPiece or MakuReplay.PastTree or MakuReplay.PastSprout or MakuReplay.PastSouthGate or MakuReplay.PastMoblin or MakuReplay.PastMoblinSword)
                        {
                            using var northSwitchBytes = OpenPack("ages-north-switch", "orns");
                            northSwitch = NorthSwitchReplay.Read(northSwitchBytes, pressureArt.Switch);
                        }
                        if (Godot.FileAccess.FileExists("res://assets/oracle/ages-stalfos.orst"))
                        {
                            using var stalfosBytes = OpenPack("ages-stalfos", "orst");
                            stalfos = StalfosCapture.Read(stalfosBytes);
                        }
                        if (makuReplay is MakuReplay.PastStalfosEast or MakuReplay.PastHeartPiece or MakuReplay.PastTree or MakuReplay.PastSprout or MakuReplay.PastSouthGate or MakuReplay.PastMoblin or MakuReplay.PastMoblinSword)
                        {
                            using var combatBytes = OpenPack("ages-stalfos-east", "orse");
                            stalfosEast = StalfosEastReplay.Read(combatBytes);
                        }
                        if (makuReplay is (MakuReplay.PastStalfos or MakuReplay.PastStalfosEast or MakuReplay.PastHeartPiece or MakuReplay.PastTree or MakuReplay.PastSprout or MakuReplay.PastSouthGate or MakuReplay.PastMoblin or MakuReplay.PastMoblinSword) && stalfos is null)
                            throw new IOException("Generate the original Stalfos proof first.");
                    }
                    if (Godot.FileAccess.FileExists("res://assets/oracle/ages-heart-piece.orhp") &&
                        Godot.FileAccess.FileExists("res://assets/oracle/ages-heart-piece.ordg"))
                    {
                        using var heartArtBytes = OpenPack("ages-heart-piece", "orhp");
                        using var heartTextBytes = OpenPack("ages-heart-piece", "ordg");
                        heartArt = GroundTreasureArtwork.Read(heartArtBytes);
                        heartText = ReadTextbox(heartTextBytes, expectedIndex: 0x17);
                    }
                    if (makuReplay == MakuReplay.PastHeartPiece)
                    {
                        if (heartText is null)
                            throw new IOException("Generate the original heart pickup artwork and text first.");
                        using var heartRouteBytes = OpenPack("ages-heart-route", "orhr");
                        heartReplay = GroundTreasureReplay.Read(heartRouteBytes);
                    }
                    if (makuReplay is MakuReplay.PastWestStairs or MakuReplay.PastConnectedRupees or MakuReplay.PastNorthSwitch or MakuReplay.PastStalfos or MakuReplay.PastStalfosEast or MakuReplay.PastHeartPiece or MakuReplay.PastTree or MakuReplay.PastSprout or MakuReplay.PastSouthGate or MakuReplay.PastMoblin or MakuReplay.PastMoblinSword)
                    {
                        using var westBytes = OpenPack("ages-west-stairs", "orws");
                        westStairs = WestStairReplay.Read(westBytes);
                    }
                }
                else
                {
                    var tree = catalog.MakuPassage(MakuWalk.TreeRoom);
                    rooms.Add(MakuWalk.TreeRoom, LoadBackground(gameName, tree));
                    treeCollision = LoadCollision(tree);
                    for (var room = MakuWalk.PathTopRoom; room <= MakuWalk.PathRoom; room++)
                        AddDungeon(room, catalog.MakuPath(room));
                    var story = Option(args, "--maku-state=") switch
                    {
                        null or "4" => (byte)4,
                        "7" => (byte)7,
                        _ => throw new ArgumentException("Choose Maku Tree state 4 or 7."),
                    };
                    using var makuArtwork = OpenPack("ages-maku-tree", "ormk");
                    artwork = MakuTreeArtwork.Read(makuArtwork, story);
                    if (story == 4)
                    {
                        using var adviceBytes = OpenPack("ages-maku-advice", "ordg");
                        var placement = catalog.NpcTalkIn(0, tree.Layout.Index).Single();
                        advice = new NpcDialogue(placement, ReadTextbox(adviceBytes, (byte)placement.Text));
                    }
                }
                using var sprite = OpenPack(gameName, "orlw");
                using var titleBytes = OpenPack(pastRoad ? "ages-maku-past-title" : "ages-maku-title", "ordg");
                using var drops = OpenPack(gameName, "orir");
                var itemDrops = ItemDropRules.Read(drops, _game);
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
                var title = ReadTextbox(titleBytes, expectedIndex: pastRoad ? (byte)0x0d : (byte)0);
                var probe = new MakuCrossingProbe { Position = new Vector2(8, 24), TextureFilter = TextureFilterEnum.Nearest };
                probe.Initialize(walk, LinkWalkSprite.Read(sprite, _game), rooms, artwork, advice, title, makuReplay, shutter, keese, sword, puff, gels, shutterTiles, pressureArt, revealPuffArt, stayOpen: args.Contains("--replay-maku-east") || args.Contains("--replay-maku-gels") || args.Contains("--replay-maku-gel-latch") || args.Contains("--replay-maku-gel-sword") || args.Contains("--replay-maku-gel-clear") || args.Contains("--replay-maku-pressure-chest") || args.Contains("--replay-maku-chest-key") || args.Contains("--replay-maku-chest-return") || args.Contains("--replay-maku-key-door") || args.Contains("--replay-maku-west-stairs") || args.Contains("--replay-maku-connected-rupees") || args.Contains("--replay-maku-north-switch") || args.Contains("--replay-maku-stalfos") || args.Contains("--replay-maku-stalfos-east") || args.Contains("--replay-maku-heart-piece") || args.Contains("--replay-maku-past-tree") || args.Contains("--replay-maku-saved-sprout") || args.Contains("--replay-maku-south-gate") || args.Contains("--replay-maku-masked-moblin") || args.Contains("--replay-maku-moblin-sword") || args.Contains("--replay-maku-arrows") || args.Contains("--replay-maku-arrow-deflect") || args.Contains("--replay-maku-rescue-battle") || showcaseGate || showcaseFarewell || args.Contains("--replay-maku-rescue-intro") || args.Contains("--replay-maku-rescue-continuous") || showcaseObserver || showcaseRevisit,
                    chestText: chestText, chestArt: chestArt, chestReturn: chestReturn, keyDoor: keyDoor, westStairs: westStairs, stairTile: stairTile, rewardArt: rewardArt, connectedRupees: connectedRupees, northSwitch: northSwitch, stalfos: stalfos, stalfosEast: stalfosEast, heartReplay: heartReplay, heartArt: heartArt, heartText: heartText, treeReplay: treeReplay, roomNpc: roomNpc, npcArt: npcArt, npcReplay: npcReplay, tileReplay: tileReplay, archer: archer, arrows: arrows, arrowScenario: arrowScenario, battleReplay: rescueReplay, battleText: battleText, aftermathReplay: aftermathReplay, departureReplay: departureReplay, openingCapture: openingCapture, openingArt: openingArt, continuousReplay: continuousReplay, revisitReplay: revisitReplay, observerReplay: observerReplay, showcaseObserver: showcaseObserver, showcaseFarewell: showcaseFarewell, showcaseGate: showcaseGate);
                if (showcaseGelLoot)
                    probe.EnableGroundDrops(ReadGroundDropArt(gameName), gelLoot);
                AddChild(probe);
                return;

                RoomCollision LoadCollision(RoomEntry entry)
                {
                    using var collision = OpenPack($"ages-collision-{entry.Variant}", "orcl");
                    return RoomCollision.Read(collision, _game, entry);
                }

                RoomTerrain LoadTerrain(RoomEntry entry)
                {
                    using var terrain = OpenPack($"ages-terrain-{entry.Variant}", "ortr");
                    return RoomTerrain.Read(terrain, _game, entry);
                }

                void AddDungeon(byte room, RoomEntry entry)
                {
                    road.Add(room, LoadCollision(entry));
                    dungeonTerrain.Add(room, LoadTerrain(entry));
                    rooms.Add(room, LoadBackground(gameName, entry));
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
                if (_game != Game.Seasons || args.Any(arg => arg.StartsWith("--entry=", StringComparison.Ordinal) ||
                        arg.StartsWith("--room=", StringComparison.Ordinal) || arg.StartsWith("--logical-room=", StringComparison.Ordinal) ||
                        arg.StartsWith("--season=", StringComparison.Ordinal) || arg.StartsWith("--spawn-tile=", StringComparison.Ordinal) || arg == "--lava"))
                    throw new ArgumentException("The crossing starts in default spring Seasons Temple Remains.");
                args = [.. args, "--logical-room=0014", "--play-room", "--room-actors", "--fixture-sword"];
            }
            if (checkCrossing || replayCrossing || contactPreview)
            {
                if (_game != Game.Seasons || args.Any(arg => arg.StartsWith("--entry=", StringComparison.Ordinal) ||
                        arg.StartsWith("--room=", StringComparison.Ordinal) || arg.StartsWith("--season=", StringComparison.Ordinal) || arg == "--lava"))
                    throw new ArgumentException("The crossing is fixed to default spring Seasons Temple Remains.");

                using var admission = OpenPack(gameName, "orad");
                var catalog = RoomEntryCatalog.Read(admission, _game);
                var start = catalog.TempleRemains(Season.Spring, lava: false);
                var destination = catalog.TempleRemainsEast();
                var south = catalog.TempleRemainsSouth();
                using var walkBytes = OpenPack(gameName, "orwk");
                using var startBytes = OpenPack($"{gameName}-collision-{start.Variant}", "orcl");
                using var destinationBytes = OpenPack($"{gameName}-collision-{destination.Variant}", "orcl");
                using var startTerrain = OpenPack($"seasons-terrain-{start.Variant}", "ortr");
                using var destinationTerrain = OpenPack($"seasons-terrain-{destination.Variant}", "ortr");
                using var southCollision = OpenPack($"seasons-collision-{south.Variant}", "orcl");
                using var southTerrain = OpenPack($"seasons-terrain-{south.Variant}", "ortr");
                var crossing = new TempleCrossingProbe { Position = new Vector2(8, 24), TextureFilter = TextureFilterEnum.Nearest };
                var southernCollision = RoomCollision.Read(southCollision, _game, south);
                using var roomEdges = OpenPack(gameName, "orst");
                using var roomWarps = OpenPack(gameName, "orwp");
                var walk = new TempleRemainsFixture(GroundWalking.Read(walkBytes, _game),
                    OverworldEdges.Read(roomEdges, _game), WarpCatalog.Read(roomWarps, _game),
                    new(start.Layout, start.Tileset, RoomCollision.Read(startBytes, _game, start),
                        RoomTerrain.Read(startTerrain, _game, start)),
                    new(destination.Layout, destination.Tileset, RoomCollision.Read(destinationBytes, _game, destination),
                        RoomTerrain.Read(destinationTerrain, _game, destination)),
                    new(south.Layout, south.Tileset, southernCollision, RoomTerrain.Read(southTerrain, _game, south)),
                    initialRoom: contactPreview ? TempleRemainsFixture.SouthRoom : TempleRemainsFixture.WestRoom,
                    initialPosition: contactPreview
                        ? new WalkingPosition(frontDuel ? (ushort)0x5100 : rearDuel ? (ushort)0x2f00 : (ushort)0x4400, 0x6800)
                        : null);
                using var spriteBytes = OpenPack(gameName, "orlw");
                using var swordBytes = OpenPack("seasons-link-swing", "orsw");
                using var enemyBytes = OpenPack("seasons-temple-darknut", "orde");
                using var deathBytes = OpenPack("seasons-temple-defeat", "ordp");
                var backgrounds = new Dictionary<byte, Texture2D>
                {
                    [TempleRemainsFixture.WestRoom] = LoadBackground(gameName, start),
                    [TempleRemainsFixture.EastRoom] = LoadBackground(gameName, destination),
                    [TempleRemainsFixture.SouthRoom] = LoadBackground(gameName, south),
                };
                crossing.Initialize(walk, backgrounds, LinkWalkSprite.Read(spriteBytes), LinkSwordArtwork.Read(swordBytes),
                    DarknutCapture.Read(enemyBytes, TempleRemainsFixture.SouthRoom), DeathPuffArtwork.Read(deathBytes),
                    southernCollision, checkCrossing || replayCrossing, checkCrossing,
                    args.Any(arg => arg is "--check-temple-south" or "--replay-temple-south"), duel, defeat);
                AddChild(crossing);
                return;
            }

            var checkRoomWalk = args.Contains("--check-room-walk");
            var checkBoundary = args.Contains("--check-boundary");
            var previewBoundary = checkBoundary || args.Contains("--boundary-preview");
            var previewWalk = checkRoomWalk || args.Contains("--walk-preview");
            var preview = previewBoundary || previewWalk;
            if (previewBoundary && previewWalk)
                throw new ArgumentException("Choose a walking or boundary preview, not both.");
            if (preview && args.Contains("--check"))
                throw new ArgumentException("Choose a layout check or a walking preview, not both.");

            using var layoutBytes = OpenPack(gameName, "orly");
            var pack = LayoutPack.Read(layoutBytes, _game);
            var entry = Option(args, "--entry=");
            var landing = prologue?.Landing;
            var logical = landing is { } startRoom ? $"{startRoom.Room.Group:x2}{startRoom.Room.Index:x2}" : Option(args, "--logical-room=");
            var walkLogical = landing is not null || args.Contains("--play-room");
            var roomInput = Option(args, "--room-input-replay=");
            if (roomInput is not null && (!walkLogical || logical is null))
                throw new ArgumentException("Use --room-input-replay=PATH with --play-room and --logical-room.");
            var followerFixture = Option(args, "--fixture-follower=");
            if (followerFixture is not null && (!walkLogical || logical is null || landing is not null ||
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
            var actors = landing is not null || args.Contains("--room-actors");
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
            if (fixtureDiverEssence && (_game != Game.Seasons || !walkLogical || !actors))
                throw new ArgumentException("Use --fixture-diver-essence or --fixture-diver-trade in Seasons with --play-room and --room-actors.");
            var fixtureMermaid = args.Contains("--fixture-mermaid-suit");
            var fixtureFlippers = args.Contains("--fixture-flippers") || fixtureMermaid;
            if (fixtureMermaid && _game != Game.Ages)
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
                if (fixtureDimitri || landing is not null || Option(args, "--spawn-tile=") is not null ||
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
            ushort roomSeed = checkEncounterContinuous ? (ushort)0x4f3a : (ushort)0x715a;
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
                if (!actors || _game != Game.Ages || logical is null || ParseRoom(logical) != SideContactReplay.Room ||
                    fixtureWarpArrival is not null || spawnTile is not null || Option(args, "--fixture-drop-seed=") is not null)
                    throw new ArgumentException("The side-view combat replay requires the Ages $0525 room and its ordinary actors.");
                (spawnTile, roomSeed) = (SideContactReplay.SpawnTile, SideContactReplay.Seed);
            }
            if (assembled && logical is null)
                throw new ArgumentException("A tileset atlas or playable room requires --logical-room.");
            var physical = Option(args, "--room=");
            if ((entry is not null ? 1 : 0) + (logical is not null ? 1 : 0) + (physical is not null ? 1 : 0) > 1)
                throw new ArgumentException("Choose only one of --entry, --logical-room, or --room.");
            if (entry is null)
            {
                if (args.Contains("--background") || preview)
                    throw new ArgumentException("Background and walking previews require a supported --entry.");
                _address = ParseRoom(logical ?? physical ?? "0000");
                if (logical is not null)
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
                        ? (Season)origin.Variant : ParseSeason(Option(args, "--season="));
                    using var companionRegion = mountedStart is not null && _game == Game.Ages
                        ? OpenPack("ages-companion-tilesets", "orcx") : null;
                    var companionTilesets = companionRegion is null ? null : CompanionRegionTilesets.Read(companionRegion);
                    var selection = _game == Game.Ages
                        ? companionTilesets?.Select(_address, 12) ?? tilesets.AgesRoom(_address.Group, _address.Index, args.Contains("--layout-swap"))
                        : tilesets.SeasonsRoom(_address.Group, _address.Index, season);
                    _address = selection.Layout;
                    GD.Print($"LOGICAL_ROOM_OK {_game} {logical} layout={_address} mapping=${selection.Tileset.Mapping:x2}");
                    if (walkLogical)
                    {
                        using var walk = OpenPack(gameName, "orwk");
                        using var link = OpenPack(gameName, "orlw");
                        using var warps = OpenPack(gameName, "orwp");
                        using var edges = OpenPack(gameName, "orst");
                        using var loadRulesPack = TryOpenPack(gameName, "orlr");
                        var loadRules = loadRulesPack is null ? null : RoomLoadRules.Read(loadRulesPack, _game);
                        var assets = new LogicalRoomAssets(_game, pack, tilesets,
                            (name, extension) => TryOpenPack($"{gameName}-{name}", extension),
                            season, args.Contains("--layout-swap"), _logicalAddress.Value, loadRules, companionTilesets, 12);
                        assets.BindProgress(address => session?.Resume?.RoomFlagsAt(address) ??
                            (sharedAdultTree && address == rescuedTownFlagRoom ? (byte)1 : (byte)0),
                            flag => session?.Resume?.HasStoryFlag(flag) == true || storyFlags.Contains(flag));
                        var initial = (directSideReward ? assets.AdmitSideView(_logicalAddress.Value) : assets.Admit(_logicalAddress.Value))
                            ?? throw new InvalidOperationException("The selected room is unsupported or lacks its native atlas and property packs.");
                        var warpCatalog = WarpCatalog.Read(warps, _game);
                        using var warpTiles = TryOpenPack(gameName, "orws");
                        var warpSurfaces = warpTiles is null ? null : WarpSurfaces.Read(warpTiles, _game);
                        DirectRoomLanding? fixtureLanding = null;
                        if (sharedMakuRescue)
                        {
                            using var startCatalog = OpenPack(gameName, "orad");
                            var start = RoomEntryCatalog.Read(startCatalog, _game).TileArrivalsTo(initial.Ground.Address).Single();
                            fixtureLanding = new(start.DestinationTile, start.ArrivalFacing);
                        }
                        if (fixtureWarpArrival is byte index)
                        {
                            var address = initial.Ground.Address;
                            if (warpSurfaces is null || _game == Game.Seasons && address.Group == 2 ||
                                warpCatalog.Resolve(new(address.Group, index, 0)) is not { Tile: < 0xf0, Kind: 1 or 4 } arrival ||
                                arrival.Room != address.Index ||
                                DirectRoomLanding.FromTiles(arrival.Tile, new(initial.Layout, initial.CollisionIndex), warpSurfaces) is not { } warpLanding)
                                throw new ArgumentException("The selected warp record does not land at an explicit tile in this room.");
                            fixtureLanding = warpLanding;
                        }
                        EncounterOpeningCapture? openingCheck = null;
                        if (checkEncounterOpening || checkEncounterDelayed)
                        {
                            using var capture = OpenPack(checkEncounterDelayed ? "ages-rescue-opening-delayed" : "ages-rescue-opening", "orri");
                            openingCheck = EncounterOpeningCapture.Read(capture);
                        }
                        var play = new LogicalRoomWalkPreview
                        {
                            Position = landing is null ? new(8, 24) : new(0, ProloguePresentation.HudHeight),
                            TextureFilter = TextureFilterEnum.Nearest,
                        };
                        var linkSprite = LinkWalkSprite.Read(link, _game);
                        play.Initialize(_game, initial, assets.Admit, GroundWalking.Read(walk, _game),
                            OverworldEdges.Read(edges, _game), warpCatalog, linkSprite, spawnTile, assets.AdmitSideView,
                            roomSeed, fixtureLanding, fixtureStart: landing is { } spawn ? (spawn.Position, spawn.Facing) :
                                mountedStart ?? seedTreeFixture ?? (openingCheck is not null ? (openingCheck.InitialPosition, openingCheck.InitialFacing) :
                                fixtureShop ? (new WalkingPosition(0x8000, 0x3800), 0) :
                                ordinaryTemplePreview ? (new WalkingPosition(0x9680, 0x3880), 1) :
                                sharedStairFixture ? (pitStart ? new WalkingPosition(0x9880, 0x8280) : new WalkingPosition(0x9600, 0x2800), 1) :
                                sharedBracelet ? (new WalkingPosition(0x7800, 0x4200), 0) :
                                directSideReward ? (checkLadderStart ? new WalkingPosition(0x2800, 0x0800) : new WalkingPosition(0x6800, 0x4900), checkLadderStart ? 2 : 1) :
                                sharedAdultTree ? (new WalkingPosition(0x5000, 0x6800), 2) : null), spawnFacing: spawnFacing);
                        if (session?.Resume is { } resumed)
                            play.RestoreStartupProgress(resumed);
                        if (followerFixture is not null)
                        {
                            var address = initial.Ground.Address;
                            var artworkKey = $"{address.Group:x2}{address.Index:x2}-{followerFixture.ToLowerInvariant()}";
                            using var companion = OpenStartupPack($"{gameName}-follower-{artworkKey}", "orfa");
                            play.SeedFollowerFixture(artworkKey, FollowerArtwork.Read(companion));
                        }
                        if (roomInput is not null)
                        {
                            using var input = File.OpenRead(roomInput);
                            play.LoadInputReplay(input);
                        }
                        using var iceMotion = TryOpenPack(gameName, "oric");
                        if (iceMotion is not null)
                            play.EnableImportedIce(IceMotion.Read(iceMotion, _game));
                        if (adultTreeState is byte spriteState)
                        {
                            play.SeedRoomFlags(rescuedTownFlagRoom, 1);
                            play.EnableRoomSprite(address =>
                            {
                                using var source = TryOpenPack($"{gameName}-{RoomSpriteArtwork.ResourceKey(address, spriteState)}", "orra");
                                return source is null ? null : RoomSpriteArtwork.Read(source, address, spriteState);
                            });
                        }
                        using var shieldArt = TryOpenPack($"{gameName}-wooden-shield", "orwd");
                        if (shieldArt is not null)
                            play.LoadWoodenShieldArt(shieldArt);
                        else if (shieldFixture)
                            throw new InvalidDataException("Capture the native wooden shield poses to use this fixture.");
                        if (shieldFixture)
                            play.EquipFixtureWoodenShield();
                        assets.BindProgress(play.RoomFlagsAt, flag => storyFlags.Contains(flag) || play.HasStoryFlag(flag));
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
                            if (fixtureBracelet)
                                play.EquipFixtureBracelet();
                        }
                        else if (fixtureBracelet)
                            throw new InvalidDataException("Generate native bracelet rules and artwork to use this fixture.");
                        using var shovelRules = TryOpenPack(gameName, "orsj");
                        using var shovelArt = TryOpenPack($"{gameName}-shovel-north", "orsk");
                        if (fixtureShovel && (shovelRules is null || tileRules is null || shovelArt is null))
                            throw new InvalidDataException("Generate native shovel rules and artwork to use this fixture.");
                        if (shovelRules is not null && tileRules is not null)
                        {
                            play.EnableImportedShovel(ShovelRules.Read(shovelRules, _game), tileRules,
                                shovelArt is null ? null : ShovelArtwork.Read(shovelArt, _game));
                            if (fixtureShovel)
                                play.EquipFixtureShovel();
                        }
                        using var bombRules = TryOpenPack(gameName, "orbu");
                        using var bombArt = TryOpenPack($"{gameName}-oracle-bomb", "orbv");
                        if (fixtureBomb && (bombRules is null || tileRules is null || bombArt is null))
                            throw new InvalidDataException("Generate native bomb rules and artwork to use this fixture.");
                        if (bombRules is not null && tileRules is not null)
                        {
                            play.EnableImportedBombs(OracleBombRules.Read(bombRules, _game), tileRules,
                                bombArt is null ? null : OracleBombArtwork.Read(bombArt, _game));
                            using var breakEdges = TryOpenPack(gameName, "orbe");
                            if (breakEdges is not null)
                                play.EnableDungeonBreakEdges(DungeonBreakEdges.Read(breakEdges, _game));
                            if (fixtureBomb)
                                play.EquipFixtureBombs();
                        }
                        using var flipperMotion = TryOpenPack(gameName, "orfi");
                        using var flipperArtwork = TryOpenPack($"{gameName}-flippers-east", "orfw");
                        if (fixtureFlippers && (flipperMotion is null || flipperArtwork is null))
                            throw new InvalidDataException("Generate native flipper movement and artwork to use this fixture.");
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
                            if (fixtureFlippers)
                                play.EquipFixtureFlippers(fixtureZoraRing ? (byte)0x3c : fixtureSwimmersRing ? (byte)0x15 : null,
                                    fixtureMermaid);
                        }
                        using var featherMotion = TryOpenPack(gameName, "orjm");
                        using var featherArtwork = TryOpenPack($"{gameName}-roc-feather-east", "orjf");
                        if ((fixtureFeather || fixtureRunningJump) && (featherMotion is null || featherArtwork is null))
                            throw new InvalidDataException("Generate native Roc's Feather movement and artwork to use this fixture.");
                        if (featherMotion is not null)
                        {
                            play.EnableImportedFeather(FeatherMotion.Read(featherMotion, _game),
                                featherArtwork is null ? null : FeatherArtwork.Read(featherArtwork, _game));
                            if (fixtureFeather || fixtureRunningJump)
                                play.EquipFixtureFeather();
                        }
                        using var pegasusMotion = TryOpenPack(gameName, "orpg");
                        using var pegasusArtwork = TryOpenPack($"{gameName}-pegasus-start", "orpx");
                        if ((fixturePegasus || fixtureRunningJump) && (pegasusMotion is null || pegasusArtwork is null))
                            throw new InvalidDataException("Generate native Pegasus Seed motion and artwork to use this fixture.");
                        if (pegasusMotion is not null)
                        {
                            play.EnableImportedPegasus(PegasusMotion.Read(pegasusMotion, _game),
                                pegasusArtwork is null ? null : PegasusStartArtwork.Read(pegasusArtwork, _game));
                            if (fixturePegasus || fixtureRunningJump)
                                play.EquipFixturePegasus();
                        }
                        if (sharedStairFixture)
                            play.SeedStairRewardFixture();
                        if (checkSharedReward)
                        {
                            using var pushProof = OpenPack("ages-maku-push", "orpb");
                            play.EnableRewardRouteCheck(MakuPushCapture.Read(pushProof), showcaseSharedReward);
                        }
                        using var worldMapArt = TryOpenPack($"{gameName}-ordinary-overworld", "orov");
                        if (worldMapArt is not null)
                            play.EnableOverworldMap(worldMapArt);
                        if (fixtureOverworldMap)
                            play.SeedOverworldMapFixture();
                        using var galeDestinations = TryOpenPack(gameName, "orgt");
                        using var galeArtwork = TryOpenPack($"{gameName}-gale-travel", "orgv");
                        using var galeRules = TryOpenPack(gameName, "oret");
                        if (worldMapArt is not null && galeDestinations is not null && galeArtwork is not null && galeRules is not null)
                            play.EnableImportedGale(GaleTravelCatalog.Read(galeDestinations, _game), EmberSeedRules.Read(galeRules, _game), galeArtwork);
                        if (fixtureGale is not null)
                            play.EquipFixtureGaleSeeds(fixtureGale.Split(',').Select(room => Convert.ToByte(room, 16)));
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
                        if (fixtureDungeonMap)
                            play.SeedDungeonMapFixture();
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
                            if (fixtureEquipment)
                                play.SeedEquipmentFixture();
                        }
                        else if (fixtureEquipment)
                            throw new InvalidDataException("Generate the native equipment rules and art to use this fixture.");
                        using var ringEquipmentRules = TryOpenPack($"{gameName}-ring-equipment", "orer");
                        using var ringEquipmentArt = TryOpenPack($"{gameName}-ring-equipment", "orea");
                        var fixtureRingEquipment = args.Contains("--fixture-ring-equipment");
                        if (ringEquipmentRules is not null && ringEquipmentArt is not null)
                        {
                            using var equipmentHud = TryOpenPack($"{gameName}-hud", "orhb");
                            play.EnableRingEquipment(RingEquipmentRules.Read(ringEquipmentRules, _game), ringEquipmentArt,
                                equipmentHud is null ? null : StatusBarArt.Read(equipmentHud, _game),
                                ring => TryOpenPack($"{gameName}-ring-inventory-{ring:x2}", "orie"));
                            if (fixtureRingEquipment)
                                play.SeedRingEquipment();
                        }
                        else if (fixtureRingEquipment)
                            throw new InvalidDataException("Generate the native Ring Box equipment rules and art to use this fixture.");
                        using var lavaTiming = TryOpenPack($"{gameName}-lava-fall", "orla");
                        using var lavaArt = TryOpenPack($"{gameName}-lava-fall", "orlv");
                        if (lavaTiming is not null)
                            play.EnableImportedLava(LavaFallTiming.Read(lavaTiming, _game),
                                lavaArt is null ? null : LavaFallArtwork.Read(lavaArt, _game));
                        using var itemTerrainPack = TryOpenPack(gameName, "orer");
                        var rangedRules = itemTerrainPack is null ? null : RangedEmberRules.Read(itemTerrainPack, _game);
                        using var boomerangPack = TryOpenPack(gameName, "orbm");
                        using var boomerangArt = TryOpenPack($"{gameName}-boomerang", "orbs");
                        if (fixtureBoomerang && (boomerangPack is null || boomerangArt is null || rangedRules is null))
                            throw new InvalidDataException("Generate native boomerang rules and artwork to use this fixture.");
                        if (boomerangPack is not null && rangedRules is not null)
                        {
                            using var actorMotion = OpenPack(gameName, "orfl");
                            play.EnableImportedBoomerang(BoomerangRules.Read(boomerangPack, _game),
                                ActorMotion.Read(actorMotion, _game), rangedRules.Terrain,
                                boomerangArt is null ? null : BoomerangArtwork.Read(boomerangArt, _game));
                            if (fixtureBoomerang)
                                play.EquipFixtureBoomerang();
                        }
                        using var roomCatalog = TryOpenPack(gameName, "orad");
                        using var objectPack = TryOpenPack(gameName, "orob");
                        using var scriptPack = actors ? OpenPack(gameName, "orsc") : null;
                        var dungeonScripts = scriptPack is null ? null : DungeonScriptCatalog.Read(scriptPack, _game);
                        var entries = roomCatalog is null ? null : RoomEntryCatalog.Read(roomCatalog, _game);
                        var roomObjects = objectPack is null ? null : RoomObjectCatalog.Read(objectPack, _game);
                        var mode = _game == Game.Ages ? (byte)0 : (byte)ParseSeason(Option(args, "--season="));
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
                        if (fixtureMystery)
                            play.EquipFixtureMysterySeeds();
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
                        if (fixtureShop)
                            play.SeedShopFixture();
                        if (roomObjects is not null && shopPack is not null)
                            play.EnableImportedShops(ShopStock.Read(shopPack, _game), roomObjects, mode, shopArt);
                        if (fixtureShop && (shopArt is null || !play.HasShop))
                            throw new InvalidDataException("A shop fixture requires a native ordinary shop with imported shelf art.");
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
                        if (args.Contains("--fixture-ring-appraisal") || args.Contains("--fixture-duplicate-ring"))
                            play.SeedRingCounterFixture(args.Contains("--fixture-duplicate-ring"));
                        using var seedTreeRules = TryOpenPack(gameName, "orut");
                        using var seedTreeArt = TryOpenPack($"{gameName}-ember-tree", "oruv");
                        if (roomObjects is not null && seedTreeRules is not null && seedTreeArt is not null)
                        {
                            using var actorMotion = OpenPack(gameName, "orfl");
                            play.EnableImportedSeedTrees(SeedTreeRules.Read(seedTreeRules, _game), ActorMotion.Read(actorMotion, _game),
                                roomObjects, mode, seedTreeArt);
                        }
                        if (seedTreeFixture.HasValue && !play.HasSeedTree)
                            throw new InvalidDataException("This seed-tree fixture needs an admitted Ember tree and native seed artwork.");
                        if ((fixtureDimitri || mountedStart is not null) && roomObjects is not null)
                        {
                            using var presets = OpenPack($"{gameName}-companion-presets", "orcj");
                            using var companionMotion = OpenPack(gameName, "orfl");
                            using var companionHazards = OpenPack(gameName, "orhz");
                            using var companionArt = OpenPack($"{gameName}-dimitri", "orcm");
                            using var mountedWarpRules = mountedStart is null ? null : OpenPack($"{gameName}-mounted-warp-rules", "ormw");
                            play.EnableCompanionFixture(CompanionPresets.Read(presets, _game), roomObjects, mode,
                                ActorMotion.Read(companionMotion, _game), ObjectWaterHazards.Read(companionHazards, _game), companionArt,
                                mountedWarpRules is null ? null : MountedWarpCatalog.Read(mountedWarpRules, _game), companionTilesets);
                        }
                        if (roomObjects is not null)
                        {
                            using var treasureSource = TryOpenPack($"{gameName}-flippers-source", "rgba");
                            using var flipperAward = TryOpenPack($"{gameName}-treasure-31", "orti");
                            using var flipperHold = TryOpenPack($"{gameName}-flippers-hold", "orlp");
                            if (treasureSource is not null && flipperAward is not null && flipperHold is not null)
                                play.EnableImportedTreasureSources(roomObjects, mode, fixtureDiverEssence, fixtureDiverTrade,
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
                                if (fixtureHeartPieces is int count)
                                    play.SeedHeartPieceFixture(count);
                            }
                            else if (fixtureHeartPieces.HasValue)
                                throw new InvalidDataException("Capture the native heart-piece texts and artwork to use this fixture.");
                            play.EnableFloorSwitches(roomObjects, mode);
                            using var nativeCrystals = TryOpenPack(gameName, "orcs");
                            if (nativeCrystals is not null)
                                play.EnableImportedCrystalSwitches(roomObjects, mode, CrystalSwitchRules.Read(nativeCrystals, _game));
                            play.EnableImportedTorches(roomObjects, mode);
                            if (fixtureTorchReveal is not null)
                                play.SetTorchRevealFixture(fixtureTorchReveal);
                            using var emberRules = TryOpenPack(gameName, "oret");
                            using var emberArt = TryOpenPack($"{gameName}-ember-satchel", "orse");
                            if (emberRules is not null && emberArt is not null)
                            {
                                using var emberMotion = OpenPack(gameName, "orfl");
                                play.EnableImportedEmberSeeds(EmberSeedRules.Read(emberRules, _game),
                                    ActorMotion.Read(emberMotion, _game), EmberSeedArtwork.Read(emberArt, _game));
                                if (rangedRules is not null)
                                    play.EnableImportedRangedSeeds(rangedRules);
                                if (fixtureRangedEmber)
                                {
                                    if (rangedRules is null)
                                        throw new InvalidDataException("Generate the native ranged seed rules to use this fixture.");
                                    play.EquipFixtureRangedSeeds(rangedEmberCount);
                                }
                                else if (fixtureEmber)
                                    play.EquipFixtureEmberSeeds();
                            }
                            else if (fixtureEmber || fixtureRangedEmber)
                                throw new InvalidDataException("Generate the native Ember Seed rules and artwork to use this fixture.");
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
                            if (fixtureGashaGrowth is not null)
                                play.SeedGashaGrowthFixture(plot, kills);
                            if (fixtureGashaRepeat is not null)
                                play.SeedGashaRepeatFixture(gashaMaturity);
                            if (stockOfGashaSeeds != 0)
                                play.SeedGashaFixture(stockOfGashaSeeds);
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
                            play.EnableNpcTalk(entries, storyFlags, placement =>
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
                                if (sharedAdultTree && new LayoutAddress(placement.Group, placement.Room) == _logicalAddress.Value)
                                    return adultTreeState == 4 && talk is not null ? (null, talk, repeat, cue, null) : null;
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
                                if (Option(args, "--fixture-block-water=") is { } waterFixture)
                                {
                                    if (_game != Game.Ages || objectWater is null ||
                                        !byte.TryParse(waterFixture, System.Globalization.NumberStyles.HexNumber, null, out var fixtureWaterTile))
                                        throw new ArgumentException("The diagnostic water fixture needs an Ages room and a hex tile.");
                                    play.SeedWaterFixture(fixtureWaterTile);
                                }
                                using var movingMetatile = TryOpenPack($"{gameName}-repeat-statue", "orqa");
                                if (movingMetatile is not null)
                                    play.LoadMovingMetatileArt(movingMetatile);
                                using var puzzlePuff = TryOpenPack($"{gameName}-statue-puff", "orqa");
                                if (puzzlePuff is not null)
                                    play.LoadRoomPuffArt(puzzlePuff);
                            }
                        }
                        if (fixtureKey)
                            play.GrantFixtureKey();
                        if (fixtureBossKey)
                            play.GrantFixtureKey(bossKey: true);
                        if (warpSurfaces is not null)
                            play.EnableTileDoorways(warpSurfaces);
                        if (actors)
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
                                Option(args, "--fixture-defeated=") is { } mask ? Convert.ToByte(mask, 16) : (byte)0,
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
                            if (fixtureEncounter)
                            {
                                if (archerData is null)
                                    throw new InvalidDataException("This encounter fixture requires the archer motion and artwork packs.");
                                play.EnableImportedEncounters(entries, motionData, archerData.Body, itemDrops, storyFlags,
                                    room => TryOpenPack($"{gameName}-{EncounterOpeningArtwork.ResourceKey(room)}", "oroa"),
                                    room => TryOpenPack($"{gameName}-{EncounterObserverArtwork.ResourceKey(room)}", "orvo"),
                                    (room, line) => TryOpenPack($"{gameName}-{EncounterOpeningArtwork.TextResourceKey(room, line)}", "ordg"),
                                    requireOpening: sharedMakuRescue);
                                if (openingCheck is not null)
                                {
                                    using var continuity = checkEncounterContinuous ? OpenPack("ages-rescue-continuous", "orrc") : null;
                                    using var observer = checkEncounterContinuous ? OpenPack("ages-rescue-sprout", "orsp") : null;
                                    using var revisit = checkEncounterRevisit ? OpenPack("ages-rescue-revisit", "orrv") : null;
                                    play.EnableEncounterOpeningCheck(openingCheck,
                                        continuity is null ? null : ContinuousRescueCapture.Read(continuity),
                                        observer is null ? null : EncounterObserverCapture.Read(observer),
                                        revisit is null ? null : RoomRevisitCapture.Read(revisit), showcaseEncounterObserver, showcaseEncounterRevisit);
                                }
                            }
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
                        if (fixtureSword)
                        {
                            using var sword = OpenPack($"{gameName}-link-swing", "orsw");
                            using var smoke = OpenPack(_game == Game.Ages ? "ages-enemy-defeat" : "seasons-temple-defeat", "ordp");
                            play.EquipFixtureSword(LinkSwordArtwork.Read(sword, _game), DeathPuffArtwork.Read(smoke, _game),
                                facing: spawnFacing ?? openingCheck?.InitialFacing ?? (sharedMakuRescue ? fixtureLanding?.Facing : null) ?? (ordinaryTemplePreview ? 1 : fixtureEncounter ? 2 : 0),
                                swordShortcutOnA: ordinaryTemplePreview || sharedMakuRescue);
                            if (seedTreeFixture.HasValue)
                                play.EquipFixtureSeedSatchel();
                        }
                        if (!fixtureSword)
                        {
                            using var ordinarySword = TryOpenPack($"{gameName}-link-swing", "orsw");
                            if (ordinarySword is not null)
                                play.LoadSword(LinkSwordArtwork.Read(ordinarySword, _game));
                        }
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
                        if (directSideReward)
                            play.StartSideViewRoom(checkLadderStart ? (byte)0 : (byte)0x10, checkLadderStart);
                        if (args.Contains("--replay-room-arrow"))
                            play.PauseOnFirstArrow();
                        if (args.Contains("--replay-tektite-leap"))
                            play.PauseOnTektiteLeap();
                        if (args.Contains("--replay-room-part-overlap"))
                            play.ReplayPartOverlap();
                        if (replaySideContact || replaySideSword)
                            play.ReplaySideContact(sword: replaySideSword);
                        if (prologue is not null)
                        {
                            _startupPlay = true;
                            QueueRedraw();
                            using var status = OpenStartupPack($"{gameName}-hud", "orhb");
                            play.UseStartupPresentation(StatusBarArt.Read(status, _game));
                            if (session is not null && TryOpenPack($"{gameName}-save-menu", "orsm") is { } menuBytes)
                            {
                                using (menuBytes)
                                    play.EnableSaveMenu(SaveMenuArt.Read(menuBytes), session, () =>
                                    {
                                        play.QueueFree();
                                        Open([$"--game={gameName}"]);
                                    });
                            }
                            if (session?.Resume is not null)
                                GD.Print($"ORACLE_STARTUP_RESUMED {_game} {logical}");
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
                            GD.Print($"ORACLE_STARTUP_PLAYABLE {_game} {logical}");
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
                        _textboxAudioSink = play;
                        AddChild(play);
                        if (args.Contains("--check"))
                            GetTree().Quit();
                        return;
                    }
                    if (assembled)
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
                var resolved = (_game, entry) switch
                {
                    (Game.Ages, "maku") => catalog.MakuTree(args.Contains("--rescued"), args.Contains("--layout-swap")),
                    (Game.Seasons, "temple") => catalog.TempleRemains(ParseSeason(Option(args, "--season=")), args.Contains("--lava")),
                    (Game.Seasons, "first-sword") => catalog.FirstSwordChamber(),
                    _ => throw new ArgumentException($"Unsupported entry '{entry}' for {_game}."),
                };
                _address = resolved.Layout;
                GD.Print($"ENTRY_OK {_game} {entry} layout={_address} mapping=${resolved.Tileset.Mapping:x2} graphics=${resolved.Tileset.Graphics:x2} palette=${resolved.Tileset.Palette:x2}");
                if (args.Contains("--background") || preview)
                {
                    _background = LoadBackground(gameName, resolved);
                    TextureFilter = TextureFilterEnum.Nearest;
                }
                if (preview)
                {
                    if (resolved.Variant != 0)
                        throw new ArgumentException("Walking starts are verified only for the default entrance variants.");
                    using var walkBytes = OpenPack(gameName, "orwk");
                    using var roomBytes = OpenPack($"{gameName}-collision-{resolved.Variant}", "orcl");
                    var walking = GroundWalking.Read(walkBytes, _game);
                    var collision = RoomCollision.Read(roomBytes, _game, resolved);
                    var origin = new Vector2(8, 24);
                    if (previewBoundary)
                    {
                        var probe = new BoundaryProbe { Position = origin };
                        probe.Initialize(_game, resolved, walking, collision, checkBoundary);
                        AddChild(probe);
                    }
                    else
                    {
                        var walkPreview = new RoomWalkPreview { Position = origin };
                        walkPreview.Initialize(_game, walking, collision, checkRoomWalk, args.Contains("--show-probes"));
                        AddChild(walkPreview);
                    }
                }
            }
            _layout = pack.Get(_address);

            if (args.Contains("--check"))
            {
                GD.Print($"LAYOUT_OK {_game} {_address} {_layout.Width}x{_layout.Height} stride={_layout.Stride} count={pack.Count}");
                GetTree().Quit();
            }
        }
        catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException or InvalidOperationException)
        {
            GD.PushError(error.Message);
            GetTree().Quit(1);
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

    private static Season ParseSeason(string? name) => name switch
    {
        null or "spring" => Season.Spring,
        "summer" => Season.Summer,
        "autumn" => Season.Autumn,
        "winter" => Season.Winter,
        _ => throw new ArgumentException($"Unsupported season: {name}."),
    };

    private static string? Option(string[] args, string key) =>
        args.SingleOrDefault(arg => arg.StartsWith(key, StringComparison.Ordinal))?[key.Length..];

    private static Game ParseGame(string name) => name switch
    {
        "ages" => Game.Ages,
        "seasons" => Game.Seasons,
        _ => throw new ArgumentException($"Unsupported game: {name}."),
    };
    private ScriptedRupeePickup LoadNativeRupeePickup(string gameName, LayoutAddress room)
    {
        using var scriptsPack = OpenPack(gameName, "orsc");
        using var objectsPack = OpenPack(gameName, "orob");
        using var tilesetPack = OpenPack(gameName, "orat");
        using var treasuresPack = OpenPack(gameName, "orur");
        var scripts = DungeonScriptCatalog.Read(scriptsPack, _game);
        var objects = RoomObjectCatalog.Read(objectsPack, _game);
        var dungeon = RoomTilesetCatalog.Read(tilesetPack, _game).AgesRoom(room.Group, room.Index).DungeonIndex;
        return scripts.RupeePickup(objects.Select(room.Group, room.Index), dungeon, RupeeTreasureCatalog.Read(treasuresPack))
            ?? throw new InvalidDataException("The generated data did not supply the original Rupee producer.");
    }

    private Func<byte, BlockStairAdmission?> LoadBlockStairs(string gameName)
    {
        using var scripts = OpenPack(gameName, "orsc");
        using var objects = OpenPack(gameName, "orob");
        var catalog = DungeonScriptCatalog.Read(scripts, _game);
        var records = RoomObjectCatalog.Read(objects, _game);
        using var tilePack = OpenPack(gameName, "orat");
        var tilesets = RoomTilesetCatalog.Read(tilePack, _game);
        using var layoutBytes = OpenPack(gameName, "orly");
        var layouts = LayoutPack.Read(layoutBytes, _game);
        return room =>
        {
            var selected = tilesets.AgesRoom(4, room);
            return records.BlockStairIn(new(4, room), layouts.Get(selected.Layout), catalog, selected.DungeonIndex);
        };
    }

    private SideViewStairLink LoadSideViewStairLink(string gameName, LayoutAddress source, TilesetFields tileset,
        BlockStairRule stair, LayoutAddress expectedDestination)
    {
        using var warps = OpenPack(gameName, "orwp");
        using var surfaces = OpenPack(gameName, "orws");
        var link = SideViewStairLink.Find(WarpCatalog.Read(warps, _game), WarpSurfaces.Read(surfaces, _game),
            source, stair.Stair, stair.RevealedTile, (byte)((tileset.DungeonAndCollision >> 4) & 7));
        if (link is null || link.Destination != expectedDestination)
            throw new InvalidDataException("Missing the native stair passage and its reciprocal exit.");
        return link;
    }

}

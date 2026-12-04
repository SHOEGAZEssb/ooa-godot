using Godot;
using System.Security.Cryptography;
using Oracle.Core;

namespace Oracle.Desktop;

internal enum MakuReplay : byte { None, Tree, Doorway, Dungeon, Road, RoadNorth, RoadExit, PastDoorway, PastInterior, PastShutter, PastKeese, PastKeeseContact, PastKeeseSword, PastEast, PastGel, PastGelLatch, PastGelSword, PastGelClear, PastPressureReveal, PastChestKey, PastChestReturn, PastKeyDoor, PastWestStairs, PastConnectedRupees, PastNorthSwitch, PastStalfos, PastStalfosEast, PastHeartPiece, PastTree, PastSprout, PastSouthGate, PastMoblin, PastMoblinSword }

/// <summary>Playable rescued Maku Tree passage and an input-driven round-trip check.</summary>
internal enum GelLootReplay : byte { None, ShowRupee, CheckRupee, CheckRoute, ShowHeart }

public partial class MakuCrossingProbe : Node2D
{
    private static readonly (StringName Action, DPad Button)[] Directions =
    [
        ("ui_right", DPad.Right), ("ui_left", DPad.Left),
        ("ui_up", DPad.Up), ("ui_down", DPad.Down),
    ];

    private MakuWalk _walk = null!;
    private LinkWalkPose _pose = null!;
    private Texture2D[,] _poses = null!;
    private IReadOnlyDictionary<byte, Texture2D> _rooms = null!;
    private RoomSpriteAnimation? _actor;
    private NpcDialogue? _advice;
    private NativeTextbox _dungeonTitle = null!;
    private readonly Dictionary<(NativeTextbox, int), Texture2D> _textImages = new();
    private NativeTextbox? OpenTextbox => _dungeonTitle.IsOpen ? _dungeonTitle
        : _activeBattleText is { IsOpen: true } battle ? battle
        : _roomNpc?.Box is { IsOpen: true } npc ? npc
        : _heartText is { IsOpen: true } heart ? heart : _chestText is { IsOpen: true } chest ? chest : _advice?.Box is { IsOpen: true } advice ? advice : null;
    private Texture2D[] _expressions = null!;
    private bool _sawFlowerEntering;
    private bool _sawFlowerUnloaded;
    private MakuReplay _replay;
    private int _ticks;
    private int _frameCounter;
    private int _roadTicks;
    private int _treeDoorTicks;
    private ShutterCapture? _shutter;
    private Texture2D[]? _shutterPatches;
    private Texture2D? _movingBlockTexture;
    private int _shutterTicks;
    private Texture2D[]? _keesePoses;
    private Texture2D[,]? _swordPoses;
    private Texture2D[,]? _puffPoses;
    private readonly Dictionary<byte, Texture2D> _itemDrops = [];
    private GelLootReplay _gelLootReplay;
    private readonly List<byte> _gelDropTrace = [];
    private int _gelDropTraceTicks;
    private bool _testedSword;
    private bool _stayOpen;
    private int _eastTicks;
    private Texture2D[]? _gelPoses;
    private Gel? _latchedGel;
    private int _latchedAt;
    private bool _sawMovementGate;
    private int _gelFightTicks;
    private readonly List<byte> _clearTrace = [];
    private IReadOnlyDictionary<byte, Texture2D>? _gateTiles;
    private int _scrollTowardNorthUpdates;
    private PressureRevealArtwork? _pressureCapture;
    private Texture2D? _pressedSwitchTile, _revealedTile;
    private Texture2D[]? _revealPuff;
    private int _pressureTicks;
    private NativeTextbox? _chestText;
    private ChestReturnReplay? _returnReplay;
    private KeyDoorReplay? _keyDoorReplay;
    private WestStairReplay? _stairReplay;
    private ConnectedRupeeReplay? _rupeeReplay;
    private NorthSwitchReplay? _northReplay;
    private StalfosCapture? _stalfosCapture;
    private StalfosEastReplay? _stalfosEast;
    private GroundTreasureReplay? _heartReplay;
    private TileWarpReplay? _treeReplay;
    private CardinalArcherCapture? _archerCapture;
    private Texture2D[]? _archerPoses;
    private ushort _archerSeed;
    private int _archerFrames;
    private bool PlayingArcherRoute => _treeReplay?.AtFirstDestination == true && _archerCapture is not null && _openingReplay is null && _archerFrames < ArcherDuration;
    private bool ArcherSword => _replay == MakuReplay.PastMoblinSword;
    private EnemyArrowCapture? _arrows;
    private Texture2D[]? _arrowPoses;
    private int _arrowScenario = -1;
    private EncounterDialogueCapture? _battleReplay;
    private EncounterAftermathCapture? _aftermathReplay;
    private RoomDepartureCapture? _departureReplay;
    private EncounterOpeningCapture? _openingReplay;
    private bool _playableRescue;
    private ContinuousRescueCapture? _continuousReplay;
    private EncounterObserverCapture? _observerReplay;
    private Texture2D[]? _observerPoses;
    private bool _showcaseObserver;
    private bool _showcaseFarewell;
    private bool _showcaseGate;
    private RoomRevisitCapture? _revisitReplay;
    private bool PlayingRevisit => _continuousReplay?.Complete == true && _revisitReplay is { Complete: false };
    private bool PlayingContinuous => _openingReplay?.Complete == true && _continuousReplay is { Complete: false };
    private Texture2D[]? _openingPoses;
    private Texture2D? _openingPatch;
    private bool PlayingOpening => _treeReplay?.AtFirstDestination == true && _openingReplay is { Complete: false };
    private bool PlayingDeparture => _departureReplay is { Complete: false } && _aftermathReplay?.Complete == true;
    private IReadOnlyDictionary<ushort, NativeTextbox>? _battleText;
    private NativeTextbox? _activeBattleText;
    private byte ArcherInput => _battleReplay?.Input(_archerFrames) ?? (_arrowScenario >= 0 ? _arrows!.Input(_arrowScenario, _archerFrames) :
        ArcherSword ? _archerCapture!.SwordInput(_archerFrames) : (byte)0);
    private int ArcherDuration => _openingReplay is not null ? _openingReplay.Frames : _battleReplay is not null ? EncounterDialogueCapture.FightFrames : _arrowScenario >= 0 ? EnemyArrowCapture.Frames : ArcherSword ? CardinalArcherCapture.SwordFrames : CardinalArcherCapture.Frames;
    private TileSequenceReplay? _tileReplay;
    private Texture2D[][]? _tileReplayArt;
    private bool PlayingTileSequence => _replay == MakuReplay.PastSouthGate && _treeReplay?.AtFirstDestination == true && _tileReplay is not null;
    private NpcDialogue? _roomNpc;
    private NpcIdleArtwork? _npcArt;
    private Texture2D[]? _npcPoses;
    private NpcTalkReplay? _npcReplay;
    private int _npcAge;
    private int _npcConversations;
    private bool PlayingNpcRoute => _treeReplay?.AtFirstDestination == true && _npcReplay is not null;
    private bool NpcVisible => _roomNpc?.Placement is { } npc && _walk.IsNpcPresent(npc);
    private GroundTreasureArtwork? _heartArt;
    private NativeTextbox? _heartText;
    private int _heartGatesSeen;
    private bool PlayingHeartRoute => _heartReplay is not null && _stalfosEast?.WalkStep == GroundTreasureReplay.CombatPrefix;
    private Texture2D[]? _stalfosPoses;
    private int _stalfosTicks;
    private ushort _stalfosSeed;
    private RewardRoomArtwork? _rewardArt;
    private Texture2D? _stairTile;
    private Texture2D? _keySprite;
    private bool _returning;
    private Texture2D? _openChestTile, _chestTreasure;
    private bool PlaysPressureRoom => _replay is MakuReplay.PastPressureReveal or MakuReplay.PastChestKey or MakuReplay.PastChestReturn or MakuReplay.PastKeyDoor or MakuReplay.PastWestStairs or MakuReplay.PastConnectedRupees or MakuReplay.PastNorthSwitch or MakuReplay.PastStalfos or MakuReplay.PastStalfosEast or MakuReplay.PastHeartPiece or MakuReplay.PastTree or MakuReplay.PastSprout or MakuReplay.PastSouthGate or MakuReplay.PastMoblin or MakuReplay.PastMoblinSword;
    private const int ChestAwardTick = PressureRevealArtwork.Frames + PressureRevealArtwork.ChestFrames;

    private byte ChestInput => _pressureTicks > PressureRevealArtwork.Frames
        ? _pressureCapture!.ChestRoute[(_pressureTicks - PressureRevealArtwork.Frames - 1) * PressureRevealArtwork.ChestRecordSize]
        : (byte)0;
    private DPad PressureRoomInput(int tick)
        => tick <= PressureRevealArtwork.Frames
            ? (DPad)_pressureCapture!.Trace[(tick - 1) * PressureRevealArtwork.RecordSize]
            : (DPad)(ChestInput & 0xf0);
    private bool ClearsGelRoom => _replay == MakuReplay.PastGelClear || PlaysPressureRoom;

    internal static bool IsPastReplay(MakuReplay replay) => replay >= MakuReplay.PastDoorway;
    private bool VerifyGelLoot()
    {
        if (_gelLootReplay == GelLootReplay.None || _walk.Gels.Count == 0)
            return false;
        if (_gelLootReplay == GelLootReplay.CheckRoute)
        {
            if (_walk.Room == 0x0b && _gelFightTicks is > 0 and <= 282 && _gelFightTicks > _gelDropTraceTicks)
            {
                _gelDropTraceTicks = _gelFightTicks;
                var drops = _walk.GroundDrops.ToArray();
                _gelDropTrace.AddRange([(byte)_walk.Rupees, (byte)(_walk.Rupees >> 8), (byte)drops.Length]);
                foreach (var drop in drops)
                    _gelDropTrace.AddRange([drop.Slot, drop.Kind, drop.State, (byte)drop.Position.Y, (byte)(drop.Position.Y >> 8),
                        (byte)drop.Position.X, (byte)(drop.Position.X >> 8), (byte)drop.Z, (byte)(drop.Z >> 8), drop.OamMode]);

            }
            return false;
        }

        var showcaseHeart = _gelLootReplay == GelLootReplay.ShowHeart;
        var kind = showcaseHeart ? (byte)1 : (byte)2;
        if (_walk.GroundDrops.FirstOrDefault(drop => drop.Visible && drop.Kind == kind) is not { } item)
            return false;
        var expectedTick = showcaseHeart ? 181 : 73;
        var expectedPosition = showcaseHeart ? new WalkingPosition(0x6b00, 0x4800) : new WalkingPosition(0x4400, 0x5700);
        var expectedHeight = showcaseHeart ? unchecked((short)0xf900) : 0;
        if (_gelFightTicks != expectedTick || item is not { Slot: 0, State: 1 } ||
            item.Position != expectedPosition || item.Z != expectedHeight)
        {
            GD.PushError($"The connected drop disagrees with native update {expectedTick}: {_gelFightTicks}, {item.Kind}, {item.Position}, z={item.Z:x4}.");
            GetTree().Quit(1);
            return true;
        }

        GD.Print($"NATIVE_MAKU_LOOT_LIVE tick={_ticks} room-update={_gelFightTicks} slot={item.Slot} kind={item.Kind} x={item.Position.X:x4} y={item.Position.Y:x4}");
        if (_gelLootReplay == GelLootReplay.CheckRupee)
            GetTree().Quit();
        SetPhysicsProcess(false);
        QueueRedraw();
        return true;
    }

    private bool AtReferenceShutter => _walk.RoomGroup == 4 && _walk.Room == ShutterCapture.Room;
    private bool ReferenceShutterOpen => AtReferenceShutter && _walk.EnemyShutters?.AllPassable == true;
    private bool CrossesPastShutter => _replay >= MakuReplay.PastShutter;
    private bool CrossesEast => _replay >= MakuReplay.PastEast;

    internal void EnableGroundDrops(IEnumerable<(byte Kind, byte[] Pixels)> artwork, GelLootReplay gelLootReplay)
    {
        foreach (var (kind, pixels) in artwork)
        {
            using var image = Image.CreateFromData(GroundDropArtwork.Size, GroundDropArtwork.Size,
                false, Image.Format.Rgba8, pixels);
            _itemDrops.Add(kind, ImageTexture.CreateFromImage(image));
            _walk.EnableGroundItemDrop(kind);
        }
        _gelLootReplay = gelLootReplay;
    }

    internal void Initialize(MakuWalk walk, LinkWalkSprite sprite, IReadOnlyDictionary<byte, Texture2D> rooms,
        MakuTreeArtwork? art, NpcDialogue? advice, NativeTextbox dungeonTitle, MakuReplay replay, ShutterCapture? shutter = null, KeeseArtwork? keese = null, LinkSwordArtwork? sword = null, DeathPuffArtwork? puff = null, GelArtwork? gels = null,
        IReadOnlyDictionary<byte, byte[]>? shutterTiles = null, PressureRevealArtwork? pressureArt = null,
        IEnumerable<byte[]>? revealPuffArt = null, bool stayOpen = false,
        NativeTextbox? chestText = null, ChestArtwork? chestArt = null, ChestReturnReplay? chestReturn = null,
        KeyDoorReplay? keyDoor = null, WestStairReplay? westStairs = null, byte[]? stairTile = null,
        RupeeRewardCapture? rewardArt = null, ConnectedRupeeReplay? connectedRupees = null, NorthSwitchReplay? northSwitch = null, StalfosCapture? stalfos = null, StalfosEastReplay? stalfosEast = null,
        GroundTreasureReplay? heartReplay = null, GroundTreasureArtwork? heartArt = null, NativeTextbox? heartText = null, TileWarpReplay? treeReplay = null, NpcDialogue? roomNpc = null, NpcIdleArtwork? npcArt = null, NpcTalkReplay? npcReplay = null, TileSequenceReplay? tileReplay = null, CardinalArcherCapture? archer = null, EnemyArrowCapture? arrows = null, int arrowScenario = -1, EncounterDialogueCapture? battleReplay = null,
        IReadOnlyDictionary<ushort, NativeTextbox>? battleText = null, EncounterAftermathCapture? aftermathReplay = null,
        RoomDepartureCapture? departureReplay = null, EncounterOpeningCapture? openingCapture = null, EncounterOpeningArtwork? openingArt = null, bool playableRescue = false, ContinuousRescueCapture? continuousReplay = null,
        RoomRevisitCapture? revisitReplay = null, EncounterObserverCapture? observerReplay = null, bool showcaseObserver = false, bool showcaseFarewell = false, bool showcaseGate = false)
    {
        (_walk, _rooms, _replay) = (walk, rooms, replay);
        _advice = advice;
        _dungeonTitle = dungeonTitle;
        _shutter = shutter;
        _stayOpen = stayOpen;
        _pressureCapture = pressureArt;
        _chestText = chestText;
        _returnReplay = chestReturn;
        _keyDoorReplay = keyDoor;
        _stairReplay = westStairs;
        _rupeeReplay = connectedRupees;
        _northReplay = northSwitch;
        _stalfosCapture = stalfos;
        _stalfosEast = stalfosEast;
        _treeReplay = treeReplay;
        _archerCapture = archer;
        _arrows = arrows;
        _arrowScenario = arrowScenario;
        (_battleReplay, _battleText, _aftermathReplay, _departureReplay) = (battleReplay, battleText, aftermathReplay, departureReplay);
        _playableRescue = playableRescue;
        _openingReplay = playableRescue ? null : openingCapture;
        _continuousReplay = continuousReplay;
        _revisitReplay = revisitReplay;
        _observerReplay = observerReplay;
        _showcaseObserver = showcaseObserver;
        _showcaseFarewell = showcaseFarewell;
        _showcaseGate = showcaseGate;
        if (observerReplay is not null)
            _observerPoses = Enumerable.Range(0, EncounterObserverCapture.PoseCount)
                .Select(pose => Texture(observerReplay.PosePixels(pose), EncounterObserverCapture.Size, Image.Format.Rgba8)).ToArray();
        if (openingArt is not null)
        {
            _openingPatch = Texture(openingArt.TilePatch.ToArray(), 16, Image.Format.Rgb8);
            _openingPoses = Enumerable.Range(0, openingArt.PoseCount)
                .Select(pose => Texture(openingArt.Pose(pose).ToArray(), EncounterOpeningArtwork.SpriteSize, Image.Format.Rgba8)).ToArray();
        }
        _arrowPoses = arrows is null ? null : Enumerable.Range(0, EnemyArrowCapture.PoseCount)
            .Select(pose => Texture(arrows.PosePixels(pose), EnemyArrowCapture.Size, Image.Format.Rgba8)).ToArray();

        _archerPoses = archer?.Poses.Select(pixels => Texture(pixels, CardinalArcherCapture.Size, Image.Format.Rgba8)).ToArray();
        _tileReplay = tileReplay;
        _tileReplayArt = tileReplay?.Art.Select(stage => stage.Select(pixels => Texture(pixels, 16, Image.Format.Rgb8)).ToArray()).ToArray();
        (_roomNpc, _npcArt, _npcReplay) = (roomNpc, npcArt, npcReplay);
        _npcPoses = npcArt?.Poses.Select(pixels => Texture(pixels, NpcIdleArtwork.Size, Image.Format.Rgba8)).ToArray();
        (_heartReplay, _heartArt, _heartText) = (heartReplay, heartArt, heartText);
        if (stalfos is not null)
            _stalfosPoses = stalfos.Poses.Select(pixels => Texture(pixels, StalfosCapture.SpriteSize, Image.Format.Rgba8)).ToArray();
        if (rewardArt is not null && walk.SideRewardText is { } rewardText)
            _rewardArt = new RewardRoomArtwork(rewardArt, rewardText);
        if (stairTile is not null)
            _stairTile = Texture(stairTile, 16, Image.Format.Rgb8);
        if (keyDoor is not null)
            _keySprite = Texture(keyDoor.Sprite, KeyDoorReplay.SpriteSize, Image.Format.Rgba8);
        if (chestArt is not null)
        {
            _openChestTile = Texture(chestArt.OpenTile, ChestArtwork.TileSize, Image.Format.Rgb8);
            _chestTreasure = Texture(chestArt.Treasure, ChestArtwork.ActorSize, Image.Format.Rgba8);
        }
        if (pressureArt is not null)
        {
            _pressedSwitchTile = Texture(pressureArt.Switch, 16, Image.Format.Rgb8);
            _revealedTile = Texture(pressureArt.RevealedTile, 16, Image.Format.Rgb8);
            _revealPuff = revealPuffArt?.Select(pixels => Texture(pixels, RoomRevealPuff.Size, Image.Format.Rgba8)).ToArray();
        }
        if (shutterTiles is not null)
            _gateTiles = shutterTiles.ToDictionary(entry => entry.Key, entry => Texture(entry.Value, ShutterArtwork.Size, Image.Format.Rgb8));
        if (gels is not null)
            _gelPoses = gels.Poses.Select(pixels => Texture(pixels, GelArtwork.Size, Image.Format.Rgba8)).ToArray();
        if (keese is not null)
            _keesePoses = keese.Poses.Select(pixels => Texture(pixels, KeeseArtwork.Size, Image.Format.Rgba8)).ToArray();
        if (sword is not null && puff is not null)
        {
            _swordPoses = new Texture2D[4, 4];
            for (var direction = 0; direction < 4; direction++)
            for (var phase = 0; phase < 4; phase++)
                _swordPoses[direction, phase] = Texture(sword.RenderRgba(direction, phase), LinkSwordArtwork.Size, Image.Format.Rgba8);
            _puffPoses = new Texture2D[DeathPuffArtwork.FrameCount, 2];
            for (var frame = 0; frame < DeathPuffArtwork.FrameCount; frame++)
            for (var palette = 0; palette < 2; palette++)
                _puffPoses[frame, palette] = Texture(puff.RenderRgba(frame, palette), DeathPuffArtwork.Size, Image.Format.Rgba8);
        }
        if (shutter is not null)
        {
            _shutterPatches = shutter.Patches.Select(pixels => Texture(pixels, 16, Image.Format.Rgb8)).ToArray();
            _movingBlockTexture = Texture(shutter.Block, 24, Image.Format.Rgba8);
        }
        Bind("advice_talk", Key.Z, JoyButton.A);
        Bind("advice_back", Key.X, JoyButton.B);
        if (art is not null)
        {
            _actor = art.CreateAnimation();
            _actor.Tick(walk.RoomGroup == 0 && walk.Room == MakuWalk.TreeRoom);
            _expressions = new Texture2D[art.PoseCount];
            for (var index = 0; index < _expressions.Length; index++)
            {
                using var image = Image.CreateFromData(MakuTreeArtwork.Width, MakuTreeArtwork.Height, false,
                    Image.Format.Rgba8, art.RenderRgba(index).ToArray());
                _expressions[index] = ImageTexture.CreateFromImage(image);
            }
        }
        _pose = new LinkWalkPose(sprite, walk.Facing);
        _poses = new Texture2D[8, sprite.FrameCount];
        for (var sequence = 0; sequence < 8; sequence++)
        for (var frame = 0; frame < sprite.FrameCount; frame++)
        {
            using var image = Image.CreateFromData(LinkWalkSprite.Size, LinkWalkSprite.Size, false, Image.Format.Rgba8,
                sprite.RenderRgba(sequence % 4, frame, pushing: sequence >= 4));
            _poses[sequence, frame] = ImageTexture.CreateFromImage(image);
        }
    }

    private void VerifyRevisit(ushort text)
    {
        var gate = _walk.TileSequence;
        _revisitReplay!.VerifyTick(_walk, text, gate?.Recipe.CompletionFlag ?? 0);
        if (_walk.Room != MakuWalk.TreeRoom)
            return;
        if (_walk.Observer is not null || !NpcVisible || gate?.Complete != true)
            throw new InvalidDataException("The revisited room did not restore its open gate and ordinary NPC.");
        var finalTiles = gate.Recipe.Stages.SelectMany(stage => stage.Tiles)
            .Where(tile => tile.InterleaveTile is null).GroupBy(tile => tile.Tile).Select(group => group.Last());
        if (finalTiles.Any(tile => _walk.FloorMetatile(tile.Tile, (byte)(tile.Replacement ^ 0xff)) != tile.Replacement ||
                                   _walk.MetatileCollision(tile.Tile) != tile.Collision))
            throw new InvalidDataException("The revisited gate did not restore its final metatiles and collision.");
    }

    private static Texture2D Texture(byte[] pixels, int size, Image.Format format)
    {
        using var image = Image.CreateFromData(size, size, false, format, pixels);
        return ImageTexture.CreateFromImage(image);
    }

    private static void Bind(StringName action, Key key, JoyButton button)
    {
        if (InputMap.HasAction(action))
            return;

        InputMap.AddAction(action);
        InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
        InputMap.ActionAddEvent(action, new InputEventJoypadButton { ButtonIndex = button });
    }

    public override void _PhysicsProcess(double delta)
    {
        _frameCounter++;
        _npcAge = NpcVisible ? _npcAge + 1 : 0;
        var a = Input.IsActionJustPressed("advice_talk");
        var b = Input.IsActionJustPressed("advice_back");
        if (_walk.InSideRoom && _walk.SideReward?.Text is { IsOpen: true } rewardText)
        {
            if (_replay == MakuReplay.PastConnectedRupees && _stayOpen && rewardText.AwaitsInput)
            {
                GD.Print("NATIVE_CONNECTED_RUPEES_TEXT");
                QueueRedraw();
                SetPhysicsProcess(false);
                return;
            }
            var directionPressed = Directions.Any(direction => Input.IsActionJustPressed(direction.Action));
            _walk.TickSideText(a || b || (_replay is (MakuReplay.PastConnectedRupees or MakuReplay.PastNorthSwitch or MakuReplay.PastStalfos or MakuReplay.PastStalfosEast or MakuReplay.PastHeartPiece or MakuReplay.PastTree or MakuReplay.PastSprout or MakuReplay.PastSouthGate or MakuReplay.PastMoblin or MakuReplay.PastMoblinSword) && rewardText.AwaitsInput), directionPressed);
            QueueRedraw();
            return;
        }
        if (OpenTextbox is { } activeText)
        {
            var directionPressed = Directions.Any(direction => Input.IsActionJustPressed(direction.Action));
            var battleText = ReferenceEquals(activeText, _activeBattleText);
            if (battleText && _showcaseObserver && _walk.IsBattleVictoryLine && activeText.AwaitsInput)
            {
                GD.Print("NATIVE_RESCUE_SPROUT_ON_SCREEN");
                QueueRedraw();
                SetPhysicsProcess(false);
                return;
            }
            if (battleText && _stayOpen && _openingReplay is not null && _continuousReplay is null && _walk.Opening?.State == 8 && activeText.AwaitsInput)
            {
                GD.Print("NATIVE_RESCUE_INTRO_ON_SCREEN");
                QueueRedraw();
                SetPhysicsProcess(false);
                return;
            }
            if (battleText && _showcaseFarewell && _walk.Departure?.Text is not null && activeText.AwaitsInput)
            {
                if (_walk.Observer is null || _observerPoses is null)
                {
                    GD.PushError("The complete farewell should retain the original Sprout actor.");
                    GetTree().Quit(1);
                    return;
                }
                GD.Print("NATIVE_RESCUE_EXIT_ON_SCREEN");
                QueueRedraw();
                SetPhysicsProcess(false);
                return;
            }
            if (battleText && _stayOpen && _aftermathReplay is null && _archerFrames == ArcherDuration && activeText.AwaitsInput)
            {
                GD.Print("NATIVE_RESCUE_BATTLE_ON_SCREEN");
                QueueRedraw();
                SetPhysicsProcess(false);
                return;
            }
            var chestText = ReferenceEquals(activeText, _chestText);
            var heartText = ReferenceEquals(activeText, _heartText);
            var npcText = ReferenceEquals(activeText, _roomNpc?.Box);
            if (npcText && _revisitReplay?.Complete == true && _stayOpen && activeText.AwaitsInput)
            {
                GD.Print("NATIVE_RESCUE_REVISIT_ON_SCREEN");
                QueueRedraw();
                SetPhysicsProcess(false);
                return;
            }
            if (npcText && _replay == MakuReplay.PastSprout && _stayOpen && activeText.AwaitsInput)
            {
                GD.Print("NATIVE_SAVED_SPROUT_ON_SCREEN");
                QueueRedraw();
                SetPhysicsProcess(false);
                return;
            }
            if (heartText && _replay == MakuReplay.PastHeartPiece && _stayOpen && _heartGatesSeen == 2 && activeText.AwaitsInput)
            {
                GD.Print("NATIVE_HEART_PIECE_ON_SCREEN");
                QueueRedraw();
                SetPhysicsProcess(false);
                return;
            }
            if (chestText && _replay == MakuReplay.PastChestKey && _stayOpen && activeText.AwaitsInput)
            {
                QueueRedraw();
                SetPhysicsProcess(false);
                return;
            }
            var wasWaiting = activeText.AwaitsInput;
            var automatedPress = _replay != MakuReplay.None && wasWaiting;
            var log = battleText ? "RESCUE_BATTLE_TEXT" : heartText ? "HEART_PIECE_TEXT" : chestText ? "CHEST_KEY_TEXT" : ReferenceEquals(activeText, _dungeonTitle) ? "MAKU_TITLE" : "MAKU_ADVICE";
            activeText.Tick(a || b || automatedPress, directionPressed, _frameCounter);
            if (!wasWaiting && activeText.AwaitsInput)
            {
                if (heartText)
                    _heartGatesSeen++;
                GD.Print($"{log} waiting");
            }
            if (!activeText.IsOpen)
            {
                GD.Print($"{log} closed");
                if (battleText)
                {
                    var victory = _walk.IsBattleVictoryLine;
                    _walk.CloseEncounterText();
                    _activeBattleText = null;
                    if (_battleReplay is not null && _aftermathReplay is null && victory)
                    {
                        GD.Print($"NATIVE_RESCUE_BATTLE_OK tick={_ticks}");
                        GetTree().Quit();
                    }
                }
                if (npcText && _revisitReplay?.Complete == true)
                {
                    GD.Print($"NATIVE_RESCUE_REVISIT_OK tick={_ticks} talks={_npcConversations}");
                    GetTree().Quit();
                }
                if (npcText && _replay == MakuReplay.PastSprout && _npcConversations == 2 && _npcReplay?.Complete == true)
                {
                    GD.Print($"NATIVE_SAVED_SPROUT_OK tick={_ticks} talks={_npcConversations}");
                    GetTree().Quit();
                }
                if (heartText)
                {
                    _walk.RoomTreasure?.CloseText();
                    if (_replay == MakuReplay.PastHeartPiece)
                    {
                        GD.Print($"NATIVE_HEART_PIECE_OK tick={_ticks} pieces={_walk.HeartPieces}");
                        GetTree().Quit();
                    }
                }
                if (chestText)
                {
                    _walk.Chest?.CloseText();
                    if (_replay == MakuReplay.PastChestKey)
                        GetTree().Quit();
                    _returning = _replay is MakuReplay.PastChestReturn or MakuReplay.PastKeyDoor or MakuReplay.PastWestStairs or MakuReplay.PastConnectedRupees or MakuReplay.PastNorthSwitch or MakuReplay.PastStalfos or MakuReplay.PastStalfosEast or MakuReplay.PastHeartPiece or MakuReplay.PastTree or MakuReplay.PastSprout or MakuReplay.PastSouthGate or MakuReplay.PastMoblin or MakuReplay.PastMoblinSword;
                }
            }
            _actor?.Tick(_walk.RoomGroup == 0 && _walk.Room == MakuWalk.TreeRoom);
            QueueRedraw();
            return;
        }

        var chestReturnTicks = 1188 + ChestAwardTick + ChestReturnReplay.WalkFrames +
            DungeonScroll.DurationFor(ScreenEdge.Down) + DungeonScroll.DurationFor(ScreenEdge.Left);
        var expectedTicks = _replay switch
        {
            MakuReplay.Tree => 116,
            MakuReplay.Doorway => 321,
            MakuReplay.Road => 1402,
            MakuReplay.RoadNorth => 912,
            MakuReplay.RoadExit => 1115,
            MakuReplay.PastDoorway => 74,
            MakuReplay.PastInterior => 271,
            MakuReplay.PastShutter => 517,
            MakuReplay.PastKeese => 613,
            MakuReplay.PastKeeseContact => 547,
            MakuReplay.PastKeeseSword => 572,
            MakuReplay.PastEast => 862,
            MakuReplay.PastGel => 926,
            MakuReplay.PastGelLatch => 990,
            MakuReplay.PastGelSword => 934,
            MakuReplay.PastGelClear => 1188,
            MakuReplay.PastPressureReveal => 1764,
            MakuReplay.PastChestKey => 1188 + ChestAwardTick,
            MakuReplay.PastChestReturn => chestReturnTicks,
            MakuReplay.PastKeyDoor => chestReturnTicks + KeyDoorReplay.Duration,
            MakuReplay.PastWestStairs => chestReturnTicks + KeyDoorReplay.Duration + WestStairReplay.Duration,
            MakuReplay.PastConnectedRupees => chestReturnTicks + KeyDoorReplay.Duration + WestStairReplay.Duration + ConnectedRupeeReplay.Duration,
            MakuReplay.PastNorthSwitch => chestReturnTicks + KeyDoorReplay.Duration + WestStairReplay.Duration + ConnectedRupeeReplay.Duration + NorthSwitchReplay.Duration,
            MakuReplay.PastMoblin or MakuReplay.PastMoblinSword => chestReturnTicks + KeyDoorReplay.Duration + WestStairReplay.Duration + ConnectedRupeeReplay.Duration + NorthSwitchReplay.Duration + StalfosEastReplay.Duration + TileWarpReplay.FirstDestination + ArcherDuration,
            MakuReplay.PastSouthGate => chestReturnTicks + KeyDoorReplay.Duration + WestStairReplay.Duration + ConnectedRupeeReplay.Duration + NorthSwitchReplay.Duration + StalfosEastReplay.Duration + TileWarpReplay.FirstDestination + TileSequenceReplay.TotalFrames,
            MakuReplay.PastSprout => chestReturnTicks + KeyDoorReplay.Duration + WestStairReplay.Duration + ConnectedRupeeReplay.Duration + NorthSwitchReplay.Duration + StalfosEastReplay.Duration + TileWarpReplay.FirstDestination + _npcReplay!.Duration,
            MakuReplay.PastTree => chestReturnTicks + KeyDoorReplay.Duration + WestStairReplay.Duration + ConnectedRupeeReplay.Duration + NorthSwitchReplay.Duration + StalfosEastReplay.Duration + TileWarpReplay.Frames,
            MakuReplay.PastHeartPiece => chestReturnTicks + KeyDoorReplay.Duration + WestStairReplay.Duration + ConnectedRupeeReplay.Duration + NorthSwitchReplay.Duration + GroundTreasureReplay.CombatPrefix + GroundTreasureReplay.WalkFrames,
            MakuReplay.PastStalfosEast => chestReturnTicks + KeyDoorReplay.Duration + WestStairReplay.Duration + ConnectedRupeeReplay.Duration + NorthSwitchReplay.Duration + StalfosEastReplay.Duration,
            MakuReplay.PastStalfos => chestReturnTicks + KeyDoorReplay.Duration + WestStairReplay.Duration + ConnectedRupeeReplay.Duration + NorthSwitchReplay.Duration + StalfosCapture.Frames,
            _ => 518,
        };
        var checking = _replay != MakuReplay.None;
        var aftermathBudget = expectedTicks + (_aftermathReplay is not null ? EncounterAftermathCapture.Frames : 0);
        var routeBudget = _continuousReplay is not null ? expectedTicks + ContinuousRescueCapture.Frames + (_revisitReplay is null ? 0 : RoomRevisitCapture.Frames) :
            aftermathBudget + (_departureReplay is not null ? RoomDepartureCapture.Frames : 0);
        if (checking && (++_ticks > routeBudget || Math.Abs(delta - 1.0 / 60) > 0.000001))
        {
            GD.PushError($"The Ages route did not finish in {routeBudget} ticks at 60 Hz.");
            GetTree().Quit(1);
            return;
        }

        if (checking)
        {
            var next = (_walk.Phase, _walk.Room) switch
            {
                (not MakuWarpPhase.Walking, _) => DPad.None,
                _ when PlayingOpening => _openingReplay!.Direction,
                _ when PlayingRevisit => _revisitReplay!.Direction,
                _ when PlayingContinuous => (DPad)(_continuousReplay!.Input & 0xf0),
                _ when PlayingArcherRoute => (DPad)(ArcherInput & 0xf0),
                _ when PlayingDeparture => _departureReplay!.Direction,
                _ when PlayingTileSequence => _tileReplay!.Direction,
                _ when PlayingNpcRoute => _npcReplay!.Direction,
                _ when _stalfosEast?.Complete == true && _treeReplay is { } tree => tree.Input,
                _ when PlayingHeartRoute => _heartReplay!.Input,
                _ when _northReplay?.Complete == true && _stalfosEast is { } east => (DPad)(east.Buttons & 0xf0),
                _ when _rupeeReplay?.Complete == true && _northReplay is not null => _northReplay.Input,
                _ when _stairReplay?.Complete == true && _rupeeReplay is not null => _rupeeReplay.Input,
                _ when _returning && _keyDoorReplay?.Complete == true && _stairReplay is not null => _stairReplay.Input,
                _ when _returning => _returnReplay!.Complete ? DPad.Left : _returnReplay.Input,
                _ when PlaysPressureRoom && _walk.TriggerRewards is not null => PressureRoomInput(++_pressureTicks),
                _ when ClearsGelRoom && _walk.Gels.Count != 0
                    => GelClearInput(++_gelFightTicks),
                _ when _replay == MakuReplay.PastGelSword && _walk.Gels.Count != 0
                    => ++_gelFightTicks <= 44 ? DPad.Right : DPad.None,
                _ when _replay == MakuReplay.PastGelLatch && _walk.Gels.Count != 0
                    => _latchedGel is null ? DPad.Right : DPad.None,
                _ when _replay == MakuReplay.PastGel && _walk.Gels.Count != 0 => DPad.None,
                _ when CrossesEast && !AtReferenceShutter && _walk.FloorBlocks is not null => EastInput(_eastTicks++),
                _ when (_replay is MakuReplay.PastKeese or MakuReplay.PastKeeseContact or MakuReplay.PastKeeseSword) && _walk.FlyingEnemies is not null => DPad.None,
                _ when CrossesPastShutter && AtReferenceShutter =>
                    (DPad)_shutter!.Trace[_shutterTicks++ * ShutterCapture.RecordSize],
                _ when CrossesPastShutter => DPad.Up,
                _ when _replay == MakuReplay.PastDoorway => _walk.InDungeon ? DPad.Down : DPad.Up,
                _ when _replay == MakuReplay.PastInterior => _walk.CompletedScrolls == 0 ? DPad.Up : DPad.Down,
                _ when _replay == MakuReplay.RoadExit && _walk.CompletedWarps >= 3 => ExitInput(),
                (_, MakuWalk.PathTopRoom) when _replay == MakuReplay.RoadExit => DPad.Up,
                (_, var room) when (_replay is MakuReplay.Road or MakuReplay.RoadNorth or MakuReplay.RoadExit) &&
                    MakuWalk.IsPathRoom(room) => RoadInput(_walk.CompletedScrolls, _roadTicks++),
                (_, MakuWalk.PathRoom) when _replay == MakuReplay.Dungeon => DPad.Up,
                (_, MakuWalk.TreeRoom or MakuWalk.PathRoom or MakuWalk.NorthPathRoom) => DPad.Down,
                _ when _replay != MakuReplay.Tree && _ticks <= 154 => DPad.Down,
                _ when _replay != MakuReplay.Tree && _ticks <= 210 => DPad.Left,
                _ => DPad.Up,
            };
            foreach (var (action, button) in Directions)
                if (button == next)
                    Input.ActionPress(action);
                else
                    Input.ActionRelease(action);
        }

        var buttons = DPad.None;
        foreach (var (action, button) in Directions)
            if (Input.IsActionPressed(action))
                buttons |= button;

        var automatedTalk = (PlayingNpcRoute && _npcReplay!.Confirm) || (PlayingRevisit && _revisitReplay!.Confirm);
        var talked = NpcVisible && _roomNpc?.TryOpen(_walk.RoomGroup, _walk.Room,
            _walk.Phase == MakuWarpPhase.Walking && _walk.Vitality.Knockback == 0,
            _walk.Position, _walk.Facing, a || automatedTalk) == true;
        if (PlayingNpcRoute && !_npcReplay!.Complete && talked)
        {
            try
            {
                _npcReplay.VerifyTick(_walk, opened: true);
            }
            catch (InvalidDataException error)
            {
                GD.PushError(error.Message);
                GetTree().Quit(1);
                return;
            }
        }
        if (talked)
        {
            if (PlayingRevisit)
            {
                try
                {
                    VerifyRevisit(_roomNpc!.Placement.Text);
                    if (!_revisitReplay!.Complete || _ticks != routeBudget)
                        throw new InvalidDataException("The saved conversation started outside the original revisit window.");
                }
                catch (InvalidDataException error)
                {
                    GD.PushError(error.Message);
                    GetTree().Quit(1);
                    return;
                }
            }
            _npcConversations++;
            QueueRedraw();
            return;
        }

        if (_advice is { } advice && advice.TryOpen(_walk.RoomGroup, _walk.Room, _walk.Phase == MakuWarpPhase.Walking, _walk.Position, _walk.Facing, a))
        {
            GD.Print($"MAKU_ADVICE opened map=${advice.MapAdvice:x2} x=${_walk.Position.X:x4} y=${_walk.Position.Y:x4}");
            _actor?.Tick(_walk.RoomGroup == 0 && _walk.Room == MakuWalk.TreeRoom);
            QueueRedraw();
            return;
        }

        var previousPhase = _walk.Phase;
        var previousRoom = _walk.Room;
        var previousDungeonEntries = _walk.DungeonEntries;
        var previousScrolls = _walk.CompletedScrolls;
        var previousFlock = _walk.FlyingEnemies;
        var previousHealth = _walk.Vitality.Health;
        var doorWasOpen = ReferenceShutterOpen;
        var wasVisible = _actor?.IsVisible == true;
        var beforeDefeated = _walk.FlyingEnemies?.Actors.Count(actor => actor.Health == 0) ?? 0;
        var swing = Input.IsActionPressed("advice_talk") ||
            (PlayingArcherRoute && (ArcherInput & 1) != 0) ||
            (PlayingContinuous && (_continuousReplay!.Input & 1) != 0) ||
            (!PlayingHeartRoute && _northReplay?.Complete == true && _stalfosEast is { } fight && (fight.Buttons & 1) != 0) ||
            (!_returning && _replay is (MakuReplay.PastChestKey or MakuReplay.PastChestReturn or MakuReplay.PastKeyDoor or MakuReplay.PastWestStairs or MakuReplay.PastConnectedRupees or MakuReplay.PastNorthSwitch or MakuReplay.PastStalfos or MakuReplay.PastStalfosEast or MakuReplay.PastHeartPiece or MakuReplay.PastTree or MakuReplay.PastSprout or MakuReplay.PastSouthGate or MakuReplay.PastMoblin or MakuReplay.PastMoblinSword) && (ChestInput & 1) != 0) ||
            (_replay == MakuReplay.PastGelLatch && !_stayOpen && _latchedGel is not null && (_ticks & 1) == 0) ||
            (_replay == MakuReplay.PastGelSword && _gelFightTicks == 45) ||
            (!_returning && ClearsGelRoom && _walk.Phase == MakuWarpPhase.Walking && _gelFightTicks is 45 or 103 or 155);
        if (_replay == MakuReplay.PastKeeseSword && !_testedSword &&
            _walk.FlyingEnemies?.Actors[0].State == 8)
            swing = _testedSword = true;
        if (PlayingOpening && _walk.Opening is null && !_walk.TryStartOpening(storyState: 1, alreadySaved: false))
        {
            GD.PushError("Could not start the unsaved Sprout opening.");
            GetTree().Quit(1);
            return;
        }
        if (PlayingArcherRoute && _archerFrames == 0)
        {
            _archerSeed = _walk.RoomRandomState;
            if (_arrowScenario > 0)
                _walk.SetPreviewPosition(new(0x7a00, 0x5800), _walk.Facing);
            if (!_walk.TryStartEncounter(enableDialogue: _battleReplay is not null, enableAftermath: _aftermathReplay is not null))
            {
                GD.PushError("Could not start the native archer encounter fixture.");
                GetTree().Quit(1);
                return;
            }
        }
        if (PlayingTileSequence && _tileReplay!.Step == 0 && !_walk.TryStartTileSequence())
        {
            GD.PushError("Could not start the native post-battle tile sequence fixture.");
            GetTree().Quit(1);
            return;
        }
        _walk.Tick(buttons, swing, Input.IsActionPressed("advice_back"));
        if (VerifyGelLoot())
            return;
        if (_walk.EncounterText is { } line && _battleText?.TryGetValue(line, out var battleBox) == true && _activeBattleText is null)
        {
            _activeBattleText = battleBox;
            battleBox.Open();
        }
        if (_walk.RoomTreasure?.TextRequested == true && _heartText is { IsOpen: false } heartBox)
            heartBox.Open();
        if (_walk.Chest?.TextRequested == true && _chestText is { IsOpen: false } box)
            box.Open();
        if (_returning)
        {
            try
            {
                if (PlayingOpening)
                {
                    _openingReplay!.VerifyTick(_walk);
                    if (_openingReplay.Complete)
                    {
                        if (_ticks != expectedTicks || _walk.Opening?.Handoff != true)
                            throw new InvalidDataException("The native opening did not hand off to live combat on time.");
                        if (_continuousReplay is null)
                        {
                            GD.Print($"NATIVE_RESCUE_INTRO_OK tick={_ticks}");
                            GetTree().Quit();
                        }
                    }
                }
                else if (PlayingContinuous)
                {
                    _continuousReplay!.VerifyTick(_walk);
                    _observerReplay?.VerifyTick(_walk.Observer);
                    if (_showcaseGate && _walk.TileSequence?.Complete == true && _walk.Aftermath is { Complete: false } &&
                        _walk.Observer is not null && _observerPoses is not null)
                    {
                        GD.Print("NATIVE_RESCUE_GATE_ON_SCREEN");
                        QueueRedraw();
                        SetPhysicsProcess(false);
                    }
                    if (_continuousReplay.Complete)
                    {
                        if (_ticks != expectedTicks + ContinuousRescueCapture.Frames)
                            throw new InvalidDataException("The continuous rescue finished outside the native update budget.");
                        GD.Print($"NATIVE_RESCUE_CONTINUOUS_OK tick={_ticks} room={_walk.RoomGroup:x2}{_walk.Room:x2}");
                        if (_revisitReplay is null)
                        {
                            if (_stayOpen)
                                SetPhysicsProcess(false);
                            else
                                GetTree().Quit();
                        }
                    }
                }
                else if (PlayingRevisit)
                    VerifyRevisit(0);
                else if (PlayingArcherRoute)
                {
                    if (_battleReplay is not null)
                        _battleReplay.VerifyFight(_archerFrames, _walk);
                    else if (_arrowScenario >= 0)
                        _arrows!.Verify(_arrowScenario, _archerFrames, _walk.Position, _walk.Vitality.Health, _walk.EnemyArrows);
                    else if (ArcherSword)
                        _archerCapture!.VerifySword(_archerFrames, _walk);
                    else
                        _archerCapture!.Verify(_archerSeed, _archerFrames, _walk.RoomRandomState, _walk.Archers);
                    _archerFrames++;
                    if (_battleReplay is null && _stayOpen && _archerFrames == (_arrowScenario == 2 ? 55 : _arrowScenario == 0 ? 56 : ArcherSword ? 31 : 22))
                    {
                        GD.Print("NATIVE_MASKED_MOBLIN_ON_SCREEN");
                        SetPhysicsProcess(false);
                    }
                    if (_archerFrames == ArcherDuration)
                    {
                        if (_ticks != expectedTicks)
                            throw new InvalidDataException("The archer movement replay used an unexpected number of updates.");
                        if (_battleReplay is not null && _activeBattleText?.IsOpen != true)
                            throw new InvalidDataException("The verified rescue line did not open.");
                        if (_battleReplay is null)
                        {
                            GD.Print(_arrowScenario >= 0 ? $"NATIVE_ENEMY_ARROW_OK tick={_ticks} scenario={_arrowScenario}" : $"NATIVE_MASKED_MOBLIN_OK tick={_ticks} seed=${_archerSeed:x4}");
                            GetTree().Quit();
                        }
                    }
                }
                else if (_aftermathReplay is { Complete: false } aftermath && _archerFrames == ArcherDuration)
                {
                    aftermath.VerifyTick(_walk);
                    if (_stayOpen && _departureReplay is null && _walk.TileSequence is { Stage: 2, Age: 1 })
                    {
                        GD.Print("NATIVE_RESCUE_GATE_ON_SCREEN");
                        SetPhysicsProcess(false);
                    }
                    if (aftermath.Complete)
                    {
                        if (_ticks != aftermathBudget)
                            throw new InvalidDataException("The aftermath replay finished outside the native update budget.");
                        if (_departureReplay is null)
                        {
                            GD.Print($"NATIVE_RESCUE_GATE_OK tick={_ticks} story={_walk.PastTreeState}");
                            GetTree().Quit();
                        }
                    }
                }
                else if (PlayingDeparture)
                {
                    _departureReplay!.VerifyTick(_walk);
                    if (_departureReplay.Complete)
                    {
                        if (_ticks != routeBudget)
                            throw new InvalidDataException("The departure replay finished outside the native update budget.");
                        GD.Print($"NATIVE_RESCUE_EXIT_OK tick={_ticks} room={_walk.RoomGroup:x2}{_walk.Room:x2}");
                        GetTree().Quit();
                    }
                }
                else if (PlayingTileSequence)
                {
                    _tileReplay!.VerifyTick(_walk);
                    if (_stayOpen && _tileReplay.Step == 63)
                    {
                        GD.Print("NATIVE_SOUTH_GATE_ON_SCREEN");
                        SetPhysicsProcess(false);
                    }
                    if (_tileReplay.Complete)
                    {
                        if (_ticks != expectedTicks)
                            throw new InvalidDataException("The gate interaction used an unexpected number of updates.");
                        GD.Print($"NATIVE_SOUTH_GATE_OK tick={_ticks} room=${_walk.RoomGroup:x2}{_walk.Room:x2}");
                        GetTree().Quit();
                    }
                }
                else if (PlayingNpcRoute)
                {
                    if (!_npcReplay!.Complete)
                        _npcReplay.VerifyTick(_walk, opened: false);
                }
                else if (_stalfosEast?.Complete == true && _treeReplay is { } treeRoute)
                {
                    treeRoute.VerifyTick(_walk);
                    if (_replay == MakuReplay.PastTree && _stayOpen && previousRoom == 7 && _walk.Room == MakuWalk.TreeRoom)
                    {
                        GD.Print("NATIVE_PAST_TREE_ON_SCREEN");
                        SetPhysicsProcess(false);
                    }
                    if (treeRoute.Complete)
                    {
                        if (_ticks != expectedTicks)
                            throw new InvalidDataException("The tile-warp round trip used an unexpected number of updates.");
                        GD.Print($"NATIVE_PAST_TREE_OK tick={_ticks} returns={_walk.CompletedWarps}");
                        GetTree().Quit();
                    }
                }
                else if (PlayingHeartRoute)
                {
                    _heartReplay!.VerifyTick(_walk);
                    if (_heartReplay.Complete && (_ticks != expectedTicks || _heartText?.IsOpen != true))
                        throw new InvalidDataException("Ground treasure replay ended before the native text request.");
                }
                else if (_northReplay?.Complete == true && _stalfosEast is { } fightReplay)
                {
                    fightReplay.VerifyTick(_walk, previousPhase);
                    if (_replay == MakuReplay.PastStalfosEast && _stayOpen && fightReplay.WalkStep == 42)
                    {
                        GD.Print("NATIVE_STALFOS_SWORD_ON_SCREEN");
                        SetPhysicsProcess(false);
                    }
                    if (fightReplay.Complete && _treeReplay is null)
                    {
                        if (_ticks != expectedTicks)
                            throw new InvalidDataException("The Stalfos east replay used an unexpected number of updates.");
                        GD.Print($"NATIVE_STALFOS_EAST_OK tick={_ticks} room=${_walk.Room:x2}");
                        if (_stayOpen)
                            SetPhysicsProcess(false);
                        else
                            GetTree().Quit();
                    }
                }
                else if (_northReplay?.Complete == true && _replay == MakuReplay.PastStalfos)
                {
                    _stalfosCapture!.VerifyFrame(_stalfosSeed, _stalfosTicks++, _walk.RoomRandomState, _walk.Stalfos);
                    if (_stayOpen && _stalfosTicks == 45)
                    {
                        GD.Print("NATIVE_STALFOS_ON_SCREEN");
                        SetPhysicsProcess(false);
                    }
                    if (_stalfosTicks == StalfosCapture.Frames)
                    {
                        if (_ticks != expectedTicks || _walk.Vitality.Health != 12)
                            throw new InvalidDataException("Stalfos playback ended outside the original motion window.");
                        GD.Print($"NATIVE_STALFOS_OK tick={_ticks} frames={_stalfosTicks} actors={_walk.Stalfos.Count}");
                        GetTree().Quit();
                    }
                }
                else if (_rupeeReplay?.Complete == true && _northReplay is not null)
                {
                    _northReplay.VerifyTick(_walk, previousPhase);
                    if (_replay == MakuReplay.PastNorthSwitch && _stayOpen && _walk.Room == 9 && _walk.FloorSwitches?.ActiveTriggers is > 0 &&
                        _walk.MetatileCollision(7) == 0 && _walk.Position.X < 0x5000)
                    {
                        GD.Print("NATIVE_NORTH_SWITCH_OPEN");
                        SetPhysicsProcess(false);
                    }
                    if (_northReplay.Complete && _replay == MakuReplay.PastStalfos)
                        _stalfosSeed = _walk.RoomRandomState;
                    if (_northReplay.Complete && _replay == MakuReplay.PastNorthSwitch)
                    {
                        if (_ticks != expectedTicks)
                            throw new InvalidDataException("The north route used an unexpected number of updates.");
                        GD.Print($"NATIVE_NORTH_SWITCH_OK tick={_ticks} room=${_walk.Room:x2} encounter-seed=${_walk.RoomRandomState:x4}");
                        GetTree().Quit();
                    }
                }
                else if (_stairReplay?.Complete == true && _rupeeReplay is not null)
                {
                    _rupeeReplay.VerifyTick(_walk);
                    if (_replay == MakuReplay.PastConnectedRupees && _rupeeReplay.Complete)
                    {
                        if (_ticks != expectedTicks || _walk.ReturnedFromSideRoom != 1 || _walk.Rupees != 30 ||
                            _walk.SideRoomAddress is not { } rewardRoom || _walk.RoomFlagsAt(rewardRoom) != GroundTreasure.ItemObtained ||
                            _walk.SideReward is not null || _walk.StairReveal?.Visible != true || _walk.FloorMetatile(0x2a, 0x19) != 0x19 ||
                            _walk.FloorMetatile(0x2b, 0xa2) != 0xa2)
                            throw new InvalidDataException("The staircase return did not preserve the reward and reset the block.");
                        GD.Print($"NATIVE_CONNECTED_RUPEES_OK tick={_ticks} wallet={_walk.Rupees} returned={_walk.ReturnedFromSideRoom}");
                        GetTree().Quit();
                    }
                }
                else if (_keyDoorReplay?.Complete == true && _stairReplay is not null)
                {
                    _stairReplay.VerifyTick(_walk);
                    if (_replay == MakuReplay.PastWestStairs && _stairReplay.Complete)
                    {
                        if (_ticks != expectedTicks || _walk.StairReveal?.Visible != true)
                            throw new InvalidDataException("The staircase did not finish in the native window.");
                        GD.Print($"NATIVE_WEST_STAIRS_OK tick={_ticks} room=${_walk.Room:x2}");
                        if (_stayOpen)
                            SetPhysicsProcess(false);
                        else
                            GetTree().Quit();
                    }
                }
                else if (_returnReplay!.Complete && _replay is (MakuReplay.PastKeyDoor or MakuReplay.PastWestStairs or MakuReplay.PastConnectedRupees or MakuReplay.PastNorthSwitch or MakuReplay.PastStalfos or MakuReplay.PastStalfosEast or MakuReplay.PastHeartPiece or MakuReplay.PastTree or MakuReplay.PastSprout or MakuReplay.PastSouthGate or MakuReplay.PastMoblin or MakuReplay.PastMoblinSword))
                {
                    _keyDoorReplay!.VerifyTick(_walk, previousPhase);
                    if (_replay == MakuReplay.PastKeyDoor && _stayOpen && _walk.KeyDoors?.KeySprite is { Height: -8 } &&
                        _walk.KeyDoors.OpenTiles.Any() && _walk.SmallKeys == 0)
                    {
                        GD.Print("NATIVE_KEY_DOOR_OPEN");
                        SetPhysicsProcess(false);
                    }
                    if (_replay == MakuReplay.PastKeyDoor && _keyDoorReplay.Complete)
                    {
                        if (_ticks != expectedTicks)
                            throw new InvalidDataException($"Native key door finished at tick {_ticks}, expected {expectedTicks}.");
                        GD.Print($"NATIVE_KEY_DOOR_OK tick={_ticks} room=${_walk.Room:x2} keys={_walk.SmallKeys}");
                        if (_stayOpen)
                            SetPhysicsProcess(false);
                        else
                            GetTree().Quit();
                    }
                }
                else
                    _returnReplay.VerifyTick(_walk, previousPhase);
                if (_replay == MakuReplay.PastChestReturn && _returnReplay?.Complete == true)
                {
                    if (_ticks != expectedTicks)
                        throw new InvalidDataException($"Native chest return finished at tick {_ticks}, expected {expectedTicks}.");
                    GD.Print($"NATIVE_CHEST_RETURN_OK tick={_ticks} room=${_walk.Room:x2} keys={_walk.SmallKeys}");
                    GetTree().Quit();
                }
                else if (_replay == MakuReplay.PastChestReturn && _stayOpen && _walk.Room == 0x0b &&
                    _walk.EnemyShutters?.AllPassable == true && _walk.Gels.Count == 0 &&
                    _walk.Position.Y >= 0x5200 && _walk.Position.X <= 0x1e00)
                {
                    GD.Print("NATIVE_EMPTY_GEL_ROOM");
                    SetPhysicsProcess(false);
                }
            }
            catch (InvalidDataException error)
            {
                GD.PushError(error.Message);
                GetTree().Quit(1);
            }
            AdvanceLinkPose(buttons);
            QueueRedraw();
            return;
        }
        if (ClearsGelRoom && previousRoom == 0x0b)
        {
            if (previousPhase == MakuWarpPhase.Walking && _walk.EnemyShutters is { } doors)
            {
                var (x, y) = _walk.Position;
                var respawn = _walk.Respawn ?? default;
                _clearTrace.AddRange([(byte)y, (byte)(y >> 8), (byte)x, (byte)(x >> 8),
                    (byte)_walk.CountedGels, doors.MetatileAt(0x50), doors.Collisions[0x50],
                    doors.MetatileAt(7), doors.Collisions[7], (byte)(respawn.X >> 8), (byte)(respawn.Y >> 8),
                    (byte)(_walk.Phase == MakuWarpPhase.Scrolling ? 1 : 0), (byte)_walk.Vitality.Health]);
                if (_walk.Phase == MakuWarpPhase.Scrolling)
                    GD.Print($"GEL_CLEAR_NORTH start={_gelFightTicks} trace={Convert.ToHexString(SHA256.HashData(_clearTrace.ToArray()))}");
            }
            else if (previousPhase == MakuWarpPhase.Scrolling)
                _scrollTowardNorthUpdates++;
        }
        if (_walk.FlyingEnemies?.Actors.Count(actor => actor.Health == 0) > beforeDefeated)
            GD.Print("KEESE_SWORD hit");
        if (_walk.FlyingEnemies is { } flying && !ReferenceEquals(flying, previousFlock))
        {
            GD.Print($"KEESE admitted count={flying.Actors.Count}");
            if (_replay == MakuReplay.PastKeeseContact)
                _walk.SetPreviewPosition(new WalkingPosition(0x9080, 0x4880), facing: 3);
            else if (_replay == MakuReplay.PastKeeseSword)
                _walk.SetPreviewPosition(new WalkingPosition(0x8880, 0x5880), facing: 0);
        }
        if (_walk.Vitality.Health != previousHealth)
            GD.Print($"KEESE_CONTACT health={_walk.Vitality.Health}");
        if (!doorWasOpen && ReferenceShutterOpen)
            GD.Print("MAKU_SHUTTER open");
        if (_walk.CompletedScrolls != previousScrolls)
            _roadTicks = 0;
        if (_walk.DungeonEntries != previousDungeonEntries)
        {
            _dungeonTitle.Open();
            GD.Print($"MAKU_TITLE opened x=${_walk.Position.X:x4} y=${_walk.Position.Y:x4}");
        }
        _actor?.Tick(_walk.RoomGroup == 0 && _walk.Room == MakuWalk.TreeRoom);
        if (_actor is not null && _actor.IsVisible != wasVisible)
        {
            _sawFlowerEntering |= _actor.IsVisible && _walk.Phase == MakuWarpPhase.Entering && _actor.Pose == 0;
            _sawFlowerUnloaded |= !_actor.IsVisible;
            GD.Print($"MAKU_FLOWER visible={_actor.IsVisible} phase={_walk.Phase} room=$00{_walk.Room:x2}");
        }
        var group = _walk.RoomGroup;
        if (previousRoom != _walk.Room || previousPhase != _walk.Phase && _walk.Phase != MakuWarpPhase.Entering)
            GD.Print($"MAKU_WARP phase={_walk.Phase} room=${group:x2}{_walk.Room:x2} x=${_walk.Position.X:x4} y=${_walk.Position.Y:x4}");
        AdvanceLinkPose(buttons);
        QueueRedraw();

        if (!checking)
            return;

        if (_replay == MakuReplay.PastKeeseSword)
        {
            if (_ticks < expectedTicks)
                return;
            if (!_testedSword || _walk.FlyingEnemies?.EnemyCount != 2 || _walk.Vitality.Health != 12)
            {
                GD.PushError("The Ages sword setup did not finish one Keese.");
                GetTree().Quit(1);
                return;
            }
            GD.Print($"MAKU_KEESE_SWORD_OK Ages $040a enemies=2 ticks={_ticks}");
            GetTree().Quit();
            return;
        }

        if (_replay == MakuReplay.PastKeeseContact)
        {
            if (_ticks < expectedTicks)
                return;
            if (_walk.Vitality.Health != 10)
            {
                GD.PushError("The original Keese contact damage did not reach Link's health.");
                GetTree().Quit(1);
                return;
            }
            GD.Print($"MAKU_KEESE_CONTACT_OK Ages $040a health=10 ticks={_ticks}");
            GetTree().Quit();
            return;
        }

        if (_replay == MakuReplay.PastKeese)
        {
            if (_ticks < expectedTicks)
                return;
            if (_walk.FlyingEnemies is not { Actors.Count: 3 } flock || flock.Actors.Any(actor => actor.State != 9) ||
                _walk.Position != new WalkingPosition(0x7800, 0xa600))
            {
                GD.PushError("The original Keese failed to enter flight after admission.");
                GetTree().Quit(1);
                return;
            }
            GD.Print($"MAKU_KEESE_OK Ages $040a count=3 ticks={_ticks}");
            GetTree().Quit();
            return;
        }

        if (_replay == MakuReplay.PastShutter)
        {
            if (_walk.CompletedScrolls != 2)
                return;
            if (_ticks != expectedTicks || _walk.Room != 0x0a || _walk.Position != new WalkingPosition(0x7800, 0xa600))
            {
                GD.PushError($"The original north shutter route differed at tick {_ticks}.");
                GetTree().Quit(1);
                return;
            }
            GD.Print($"MAKU_SHUTTER_OK Ages $040d → $040c → $040a ticks={_ticks}");
            GetTree().Quit();
            return;
        }

        if (_replay == MakuReplay.PastInterior)
        {
            if (_walk.CompletedScrolls != 2)
                return;
            if (_ticks != expectedTicks || _walk.Room != MakuWalk.PastPathRoom || _walk.DungeonEntries != 1 ||
                _walk.Position != new WalkingPosition(0x7800, 0x0900) || _walk.Camera != new RoomCamera(40, 0))
            {
                GD.PushError($"The past Maku Road scrolls differed at tick {_ticks}.");
                GetTree().Quit(1);
                return;
            }
            GD.Print($"MAKU_PAST_INTERIOR_OK Ages $040d → $040c → $040d ticks={_ticks}");
            GetTree().Quit();
            return;
        }

        if (PlaysPressureRoom)
        {
            if (_pressureTicks > PressureRevealArtwork.Frames)
            {
                var record = _pressureCapture!.ChestRoute.AsSpan(
                    (_pressureTicks - PressureRevealArtwork.Frames - 1) * PressureRevealArtwork.ChestRecordSize,
                    PressureRevealArtwork.ChestRecordSize);
                var (linkX, linkY) = _walk.Position;
                var chest = _walk.Chest;
                var itemY = chest?.DisplayPosition?.Y ?? 0;
                if (record[1] != (byte)linkY || record[2] != linkY >> 8 || record[3] != (byte)linkX || record[4] != linkX >> 8 ||
                    record[5] != (byte)itemY || record[6] != itemY >> 8 ||
                    record[7] != (chest?.IsOpen == true ? TreasureChest.OpenMetatile : TreasureChest.ClosedMetatile) ||
                    record[8] != _walk.SmallKeys || record[9] != (_chestText?.IsOpen == true ? 1 : 0))
                {
                    GD.PushError($"Original chest sequence differs at room update {_pressureTicks}: Link {_walk.Position}, chest {chest?.IsOpen}, keys {_walk.SmallKeys}, proof={Convert.ToHexString(record)}.");
                    GetTree().Quit(1);
                    return;
                }
                if (_ticks == expectedTicks && _chestText?.IsOpen == true)
                    GD.Print($"NATIVE_CHEST_KEY_OK Ages $0408 ticks={_ticks} rise=33 key={_walk.SmallKeys}");
                return;
            }
            if (_pressureTicks == 0)
                return;
            var trace = _pressureCapture!.Trace.AsSpan((_pressureTicks - 1) * PressureRevealArtwork.RecordSize,
                PressureRevealArtwork.RecordSize);
            var (x, y) = _walk.Position;
            var reveal = _walk.TriggerRewards;
            if (trace[1] != (byte)y || trace[2] != y >> 8 || trace[3] != (byte)x || trace[4] != x >> 8 ||
                trace[25] != _walk.FloorSwitches?.ActiveTriggers || trace[26] != (reveal?.Puffs.Any() == true ? 1 : 0) ||
                trace[27] != _walk.Vitality.Health)
            {
                GD.PushError($"The connected pressure reveal trace differed at update {_pressureTicks}: Link {_walk.Position}.");
                GetTree().Quit(1);
                return;
            }
            if (_replay == MakuReplay.PastPressureReveal && _ticks == expectedTicks && reveal?.HasRevealedChest == true)
            {
                GD.Print($"MAKU_PRESSURE_CHEST_OK Ages $0408 ticks={_ticks} pressure-room ticks={_pressureTicks}");
                if (_stayOpen)
                    SetPhysicsProcess(false);
                else
                    GetTree().Quit();
            }
            return;
        }

        if (_replay == MakuReplay.PastGelClear)
        {
            if (_walk.Room != 0x08)
                return;
            var digest = Convert.ToHexString(SHA256.HashData(_clearTrace.ToArray())).ToLowerInvariant();
            if (_ticks != expectedTicks || _gelFightTicks != 282 || _scrollTowardNorthUpdates != 44 ||
                _walk.Position != new WalkingPosition(0x7800, 0xa600) || _walk.Camera != new RoomCamera(40, 48) ||
                digest != "a9da3cb42cf658125f511628b18ec34832c89d51f720e78a4599cef014899ce0")
            {
                GD.PushError($"The original Gel shutter route differs: tick={_ticks}, trace={digest}.");
                GetTree().Quit(1);
                return;
            }
            if (_gelLootReplay == GelLootReplay.CheckRoute)
            {
                var lootHash = Convert.ToHexString(SHA256.HashData(_gelDropTrace.ToArray())).ToLowerInvariant();
                if (_gelDropTraceTicks != 282 || _walk.Rupees != 1 ||
                    lootHash != "c49ab046b412e7b97e15d5e7ca8ae68d2df8d66d0301c916fcdc9dd9bd359283")
                {
                    GD.PushError($"Maku Gel item trace differs: ticks={_gelDropTraceTicks}, wallet={_walk.Rupees}, hash={lootHash}.");
                    GetTree().Quit(1);
                    return;
                }
                GD.Print($"NATIVE_MAKU_LOOT_ROUTE_OK updates={_gelDropTraceTicks} wallet={_walk.Rupees} trace={lootHash}");
            }
            GD.Print($"MAKU_GEL_CLEAR_OK Ages $040b → $0408 ticks={_ticks} enemy-door trace={digest}");
            if (_stayOpen)
                SetPhysicsProcess(false);
            else
                GetTree().Quit();
            return;
        }

        if (_replay == MakuReplay.PastGelSword)
        {
            if (_stayOpen && _walk.Gels.Any(gel => gel.Defeat.Frame == 3))
            {
                GD.Print($"GEL_DEFEAT_LIVE tick={_ticks} counted={_walk.CountedGels}");
                SetPhysicsProcess(false);
                return;
            }
            if (_walk.Gels.Count == 3 && _walk.CountedGels == 2)
            {
                if (_ticks != expectedTicks || _walk.Vitality.Health != 12 ||
                    _walk.Position != new WalkingPosition(0x3500, 0x5200))
                {
                    GD.PushError($"The Gel sword route diverged at tick {_ticks}.");
                    GetTree().Quit(1);
                    return;
                }
                GD.Print($"MAKU_GEL_SWORD_OK tick={_ticks} counted={_walk.CountedGels} health={_walk.Vitality.Health}");
                GetTree().Quit();
            }
            return;
        }

        if (_replay == MakuReplay.PastGelLatch)
        {
            if (_latchedGel is null)
            {
                _latchedGel = _walk.Gels.FirstOrDefault(gel => gel.Phase == GelPhase.Attached);
                if (_latchedGel is not null)
                {
                    _latchedAt = _ticks;
                    GD.Print($"GEL_LATCH attached tick={_ticks} pos={_walk.Position}");
                }
                return;
            }

            _sawMovementGate |= (_walk.Restrictions & LinkRestrictions.Movement) != 0;
            if (_stayOpen && _latchedGel.DrawAboveLink && _sawMovementGate)
            {
                GD.Print($"GEL_LATCH_LIVE tick={_ticks} health={_walk.Vitality.Health}");
                SetPhysicsProcess(false); // Hold the original rendered attachment phase for capture.
                return;
            }
            if (_latchedGel.Phase == GelPhase.Hopping && _latchedGel.LatchTimer == 0)
            {
                if (!_sawMovementGate || _ticks - _latchedAt >= 120 || _walk.Vitality.Health != 12)
                {
                    GD.PushError("The Gel latch did not slow Link and release with unchanged health.");
                    GetTree().Quit(1);
                    return;
                }
                GD.Print($"MAKU_GEL_LATCH_OK attached={_latchedAt} released={_ticks} health={_walk.Vitality.Health}");
                GetTree().Quit();
            }
            return;
        }

        if (_replay == MakuReplay.PastGel)
        {
            if (_ticks < expectedTicks)
                return;
            WalkingPosition[] original = [new(0x8400, 0x4800), new(0x4400, 0x5800), new(0x7400, 0x5800)];
            if (_walk.Room != 0x0b || !_walk.Gels.Select(gel => gel.Position).SequenceEqual(original) ||
                _walk.Gels.Any(gel => gel.Phase != GelPhase.Idle || gel.Timer != 1 || gel.Pose != 1) ||
                _walk.Position != new WalkingPosition(0x0900, 0x5200))
            {
                GD.PushError($"The original Gel group was not admitted at tick {_ticks}.");
                GetTree().Quit(1);
                return;
            }
            GD.Print($"MAKU_GELS_OK Ages $040b ticks={_ticks} positions={string.Join(", ", _walk.Gels.Select(gel => gel.Position))}");
            if (_stayOpen)
                _replay = MakuReplay.None;
            else
                GetTree().Quit();
            return;
        }

        if (_replay == MakuReplay.PastEast)
        {
            if (_walk.CompletedScrolls != 3)
                return;
            if (_ticks != expectedTicks || _walk.Room != 0x0b || _walk.Position != new WalkingPosition(0x0900, 0x5200) ||
                _walk.Camera != new RoomCamera(0, 18) || _walk.Vitality.Health != 12)
            {
                GD.PushError($"The east scroll differed at tick {_ticks}: room={_walk.Room:x2}, Link={_walk.Position}, hp={_walk.Vitality.Health}.");
                GetTree().Quit(1);
                return;
            }
            GD.Print($"MAKU_PAST_EAST_OK Ages $040a → $040b ticks={_ticks} pos=$09,$52");
            if (_stayOpen)
                _replay = MakuReplay.None;
            else
                GetTree().Quit();
            return;
        }

        if (_replay == MakuReplay.PastDoorway)
        {
            if (_walk.CompletedWarps != 2)
                return;
            if (_ticks != expectedTicks || _walk.Room != MakuWalk.TownRoom ||
                _walk.Position != new WalkingPosition(0x1800, 0x2800) || _walk.Facing != 2 ||
                _walk.DungeonCheckpoint != new WalkingPosition(0x7800, 0x9500))
            {
                GD.PushError($"Lynna Village return differed at tick {_ticks}.");
                GetTree().Quit(1);
                return;
            }
            GD.Print($"MAKU_PAST_DOOR_OK Ages $0148 → $040d → $0148 ticks={_ticks}");
            GetTree().Quit();
            return;
        }

        if (_replay == MakuReplay.RoadExit)
        {
            if (_ticks < expectedTicks)
                return;
            if (_walk.CompletedWarps != 4 || _walk.CompletedScrolls != 3 || _walk.DungeonEntries != 1 ||
                _walk.Room != MakuWalk.PathTopRoom || _walk.Position != new WalkingPosition(0x7800, 0x0880) ||
                _walk.Camera != new RoomCamera(40, 0) || _walk.Facing != 2 || _walk.Phase != MakuWarpPhase.Walking)
            {
                GD.PushError("The northern Maku Road doorway replay differs from the native handoffs.");
                GetTree().Quit(1);
                return;
            }
            GD.Print($"MAKU_ROAD_EXIT_OK Ages $0401 → $0038 → $0401 ticks={_ticks} respawn=$78,$08.80");
            GetTree().Quit();
            return;
        }

        if (_replay == MakuReplay.RoadNorth)
        {
            if (_walk.CompletedScrolls != 3)
                return;
            if (_ticks != expectedTicks || _walk.Room != MakuWalk.PathTopRoom ||
                _walk.Position != new WalkingPosition(0x7800, 0xa600))
            {
                GD.PushError($"The northbound Maku Road replay did not settle on its expected frame: {_ticks}.");
                GetTree().Quit(1);
                return;
            }
            GD.Print($"MAKU_ROAD_NORTH_READY Ages $0401 ticks={_ticks}");
            _replay = MakuReplay.None;
            return;
        }

        if (_replay is MakuReplay.Dungeon or MakuReplay.Road)
        {
            if (_walk.CompletedScrolls != (_replay == MakuReplay.Road ? 6 : 2))
                return;
            if (_ticks != expectedTicks || _walk.Room != MakuWalk.PathRoom ||
                _walk.Position != new WalkingPosition(0x7800, 0x0900) || _walk.Camera != new RoomCamera(40, 0))
            {
                GD.PushError($"The large-room round trip ended at an unexpected time, room, or position: {_ticks}.");
                GetTree().Quit(1);
                return;
            }
            var route = _replay == MakuReplay.Road ? "$0404 → $0403 → $0402 → $0401 → $0402 → $0403 → $0404"
                : "$0404 → $0403 → $0404";
            var log = _replay == MakuReplay.Road ? "MAKU_ROAD_OK" : "MAKU_DUNGEON_OK";
            GD.Print($"{log} Ages {route} ticks={_ticks} respawn=$78,$09");
            GetTree().Quit();
            return;
        }

        if (_walk.CompletedWarps != (_replay == MakuReplay.Doorway ? 3 : 2))
            return;

        if (_replay == MakuReplay.Doorway)
        {
            if (_ticks == expectedTicks && _walk.Room == MakuWalk.TownRoom &&
                _walk.Position == new WalkingPosition(0x1800, 0x2800) && _walk.Facing == 2 &&
                _walk.Camera == default)
            {
                GD.Print($"MAKU_DOORWAY_OK Ages $0038 → $0048 → $0404 → $0048 ticks={_ticks} respawn=$18,$28");
                GetTree().Quit();
                return;
            }
            GD.PushError($"The doorway route finished at tick {_ticks} room={_walk.Room:x2} x={_walk.Position.X:x4} y={_walk.Position.Y:x4}.");
            GetTree().Quit(1);
            return;
        }

        if (_ticks != 116 || _walk.Room != MakuWalk.TreeRoom || _walk.Respawn != new WalkingPosition(0x5000, 0x6500) ||
            !_sawFlowerEntering || !_sawFlowerUnloaded || _actor?.IsVisible != true)
        {
            GD.PushError("The Ages round trip did not match the arrival or Maku flower lifecycle.");
            GetTree().Quit(1);
            return;
        }
        GD.Print($"MAKU_ROUND_TRIP_OK Ages $0038 → $0048 → $0038 ticks={_ticks} respawn=$50,$65");
        GetTree().Quit();
    }

    private DPad ExitInput()
    {
        if (_walk.CompletedWarps == 4)
            return DPad.None;
        return _treeDoorTicks++ switch { < 4 => DPad.None, < 17 => DPad.Right, _ => DPad.Left };
    }

    private static DPad GelClearInput(int tick) => tick switch
    {
        <= 44 or >= 73 and <= 102 or >= 135 and <= 154 or >= 189 and <= 205 => DPad.Right,
        >= 206 => DPad.Up,
        _ => DPad.None,
    };

    private static DPad EastInput(int tick) => tick switch
    {
        < 38 => DPad.Up,
        < 54 => DPad.Left,
        < 62 => DPad.Up,
        < 122 => DPad.Right,
        < 130 => DPad.Left,
        < 170 => DPad.Up,
        _ => DPad.Right,
    };

    private static DPad RoadInput(int completedScrolls, int tick) => completedScrolls switch
    {
        1 => tick switch { < 89 => DPad.Up, < 105 => DPad.Left, < 148 => DPad.Up, < 164 => DPad.Right, _ => DPad.Up },
        5 => tick switch { < 25 => DPad.Down, < 41 => DPad.Left, < 84 => DPad.Down, < 100 => DPad.Right, _ => DPad.Down },
        < 3 => DPad.Up,
        _ => DPad.Down,
    };

    private void AdvanceLinkPose(DPad buttons)
    {
        _pose.Tick(_walk.Angle, scrolling: _walk.Phase == MakuWarpPhase.Scrolling,
            _walk.Phase == MakuWarpPhase.Walking ? buttons : DPad.None, _walk.AdjacentWalls);
        _pose.SetFacing(_walk.Facing);
    }

    public override void _Draw()
    {
        const int width = RoomBackground.Width;
        const int height = RoomBackground.Height;
        var tree = _walk.Room == MakuWalk.TreeRoom;
        var path = _walk.InDungeon;
        var viewport = new Rect2(0, 0, width, height);
        var (shakeX, shakeY) = _walk.ScreenShakeOffset;
        var camera = new Vector2(_walk.Camera.X + shakeX, _walk.Camera.Y + shakeY);
        if (_walk.InSideRoom && _walk.SideReward is { } reward)
        {
            DrawRoom(_walk.SideRoom, Vector2.Zero, viewport, camera);
            _rewardArt?.DrawReward(this, reward.Walk.Reward, viewport, camera);
            DrawActor(_poses[_pose.Direction, _pose.Frame], _walk.Position);
            _rewardArt?.DrawText(this);
            DrawString(ThemeDB.FallbackFont, new Vector2(0, -8), $"Ages • Maku Road • ${_walk.RoomGroup:x2}{_walk.VisibleRoom:x2}", fontSize: 12);
            DrawString(ThemeDB.FallbackFont, new Vector2(0, height + 15), $"Rupees: {_walk.Rupees}", fontSize: 12);
            return;
        }
        DrawRoom(_walk.Room, Vector2.Zero, viewport, camera);
        DrawGateTiles(_walk.EnemyShutters, Vector2.Zero);
        DrawKeyDoorTiles(_walk.KeyDoors, Vector2.Zero);
        if (_walk.TriggerShutters is { } triggeredShutters && _gateTiles is not null)
        {
            foreach (var (tile, metatile) in triggeredShutters.ChangedTiles)
                if (_gateTiles.TryGetValue(metatile, out var texture))
                    DrawMetatilePatch(texture, tile, Vector2.Zero);
        }
        else
            DrawEntryShutter(_walk.EnteredShutter, Vector2.Zero);
        if (_walk.ScrollingTo is { } destination)
        {
            var offset = _walk.ScrollDirection switch
            {
                ScreenEdge.Up => new Vector2(0, -RoomLayout.LargePixelHeight),
                ScreenEdge.Right => new Vector2(RoomLayout.LargePixelWidth, 0),
                ScreenEdge.Down => new Vector2(0, RoomLayout.LargePixelHeight),
                ScreenEdge.Left => new Vector2(-RoomLayout.LargePixelWidth, 0),
                _ => Vector2.Zero,
            };
            DrawRoom(destination, offset, viewport, camera);
            DrawGateTiles(_walk.ScrollingShutters, offset);
            DrawKeyDoorTiles(_walk.ScrollingKeyDoors, offset);
            DrawEntryShutter(_walk.ScrollingEntryShutter, offset);
        }

        void DrawEntryShutter(EntryShutterPlacement? shutter, Vector2 offset)
        {
            if (shutter is { } entered && _gateTiles?.TryGetValue(entered.Open, out var texture) == true)
                DrawMetatilePatch(texture, entered.Tile, offset);
        }

        void DrawKeyDoorTiles(SmallKeyDoors? doors, Vector2 offset)
        {
            if (doors is null || _gateTiles is null)
                return;
            foreach (var (tile, metatile) in doors.OpenTiles)
                if (_gateTiles.TryGetValue(metatile, out var texture))
                    DrawMetatilePatch(texture, tile, offset);
        }

        void DrawGateTiles(EnemyGateShutters? gate, Vector2 offset)
        {
            if (gate is null || _gateTiles is null)
                return;
            foreach (var (index, tile) in gate.ChangedTiles)
            {
                if (!_gateTiles.TryGetValue(tile, out var texture))
                    continue;
                DrawMetatilePatch(texture, index, offset);
            }
        }
        if (_walk.FloorSwitches is { } switches && _pressedSwitchTile is { } pressed)
            foreach (var tile in switches.PressedTiles)
                DrawMetatilePatch(pressed, tile, Vector2.Zero);
        if (_walk.TriggerRewards is { } reveal)
        {
            if (_revealedTile is { } chest)
                foreach (var tile in reveal.RevealedChestTiles)
                    DrawMetatilePatch(chest, tile, Vector2.Zero);
            if (_revealPuff is { } revealPuff)
                foreach (var puff in reveal.Puffs)
                    DrawActor(revealPuff[puff.Frame], new((ushort)(puff.X << 8), (ushort)(puff.Y << 8)));
        }

        if (_walk.Chest is { IsOpen: true } opened && _openChestTile is { } openTile)
            DrawMetatilePatch(openTile, opened.Placement.Tile, Vector2.Zero);

        if (_walk.StairReveal is { } stairs)
        {
            if (stairs.Visible && _stairTile is { } stairTexture)
                DrawMetatilePatch(stairTexture, stairs.Rule.Stair, Vector2.Zero);
            if (stairs.PuffFrame is { } frame && _revealPuff is { } puff)
                DrawActor(puff[frame], stairs.Position);
        }

        if (_walk.TileSequence is { Stage: >= 0 } sequence && _tileReplayArt is { } stageArt && _tileReplay is { } timed)
        {
            for (var index = 0; index < timed.Tiles.Length; index++)
                DrawMetatilePatch(stageArt[sequence.Stage][index], timed.Tiles[index], Vector2.Zero);
            if (sequence.PuffFrame is { } puffFrame && _revealPuff is { } smoke)
                foreach (var origin in sequence.Puffs)
                    DrawActor(smoke[puffFrame], origin);
        }

        void DrawMetatilePatch(Texture2D texture, int index, Vector2 offset)
        {
            var at = new Vector2((index & 15) * 16, (index >> 4) * 16) + offset - camera;
            var clip = new Rect2(at, texture.GetSize()).Intersection(viewport);
            if (clip.HasArea())
                DrawTextureRectRegion(texture, clip, new Rect2(clip.Position - at, clip.Size));
        }
        if (_shutterPatches is { } patches)
        {
            if (_walk.FloorBlocks is { } ground)
            {
                foreach (var (index, tile) in ground.ChangedTiles)
                    if (tile is 0xa0 or 0x1d && !(_walk.EnemyShutters?.ChangedTiles.ContainsKey(index) == true &&
                        AtReferenceShutter && index == 7))
                        Patch(tile == 0xa0 ? 0 : 1, index);
                if (ground.BlockSprite is { } block)
                    DrawActor(_movingBlockTexture!, block);
            }

            void Patch(int index, int tile) => DrawMetatilePatch(patches[index], tile, Vector2.Zero);
        }
        if (_walk.Opening is { } opening && _openingPoses is { } openingArt)
        {
            if (opening.PatchPublished && _openingPatch is { } patch)
                DrawMetatilePatch(patch, opening.Recipe.Tile, Vector2.Zero);
            DrawCutscene(opening.Npc);
            DrawCutscene(opening.RightActor);
            DrawCutscene(opening.LeftActor);
            DrawCutscene(opening.Effect);

            void DrawCutscene(CutsceneSprite sprite)
            {
                if (sprite.Pose is { } pose)
                    DrawActor(openingArt[pose], sprite.Position, sprite.Z >> 8);
            }
        }
        if (_walk.Opening is null && _walk.Observer is { } observer && _observerPoses is { } observerArt &&
            observer.Position.Y <= _walk.Position.Y)
            DrawActor(observerArt[observer.Pose], observer.Position);
        if (_archerPoses is { } archerArt)
            foreach (var actor in _walk.Archers)
            {
                if (actor.Visible)
                    DrawActor(archerArt[actor.Facing * 2 + actor.Pose], actor.Position);
                else if (actor.Defeat.Frame is { } frame && _puffPoses is { } smoke)
                    DrawActor(smoke[frame, actor.Defeat.Palette(_walk.FrameCounter)], actor.Position);
            }
        if (_arrowPoses is { } arrowArt)
            foreach (var arrow in _walk.EnemyArrows)
                DrawActor(arrowArt[arrow.Pose], arrow.Position, arrow.Z >> 8);
        if (_stalfosPoses is { } stalfosArt)
            foreach (var actor in _walk.Stalfos)
                if (actor.Visible)
                    DrawActor(stalfosArt[actor.Pose], actor.Position);
                else if (actor.Defeat.Frame is { } frame && _puffPoses is { } stalfosPuffs)
                    DrawActor(stalfosPuffs[frame, actor.Defeat.Palette(_walk.FrameCounter)], actor.Position);
        if (_walk.FlyingEnemies is { } flock && _keesePoses is { } batArt)
            foreach (var bat in flock.Actors)
            {
                if (bat.Visible)
                    DrawActor(batArt[bat.Pose], bat.Position);
                else if (bat.Defeat.Frame is { } frame && _puffPoses is { } puffs)
                    DrawActor(puffs[frame, bat.Defeat.Palette(_walk.FrameCounter)], bat.Position);
            }
        if (_gelPoses is { } gelArt)
            foreach (var gel in _walk.Gels)
                if (gel.Visible && !gel.DrawAboveLink)
                    DrawActor(gelArt[gel.Pose], gel.Position, gel.Z >> 8);
                else if (gel.Defeat.Frame is { } smoke && _puffPoses is { } gelPuffs)
                    DrawActor(gelPuffs[smoke, gel.Defeat.Palette(_walk.FrameCounter)], gel.Position, gel.Z >> 8);
        if (_walk.ScrollDirection is null)
            foreach (var drop in _walk.GroundDrops)
                if (drop.Visible && _itemDrops.TryGetValue(drop.Kind, out var item))
                    DrawActor(item, drop.Position, drop.Z >> 8);
        if (_actor?.Pose is { } expression)
            DrawTexture(_expressions[expression], new Vector2(MakuTreeArtwork.Left, MakuTreeArtwork.Top));
        var link = _walk.Sword.Active && _swordPoses is { } swords ? swords[_walk.Facing, _walk.Sword.Phase]
            : _poses[(_pose.Pushing ? 4 : 0) + _pose.Direction, _pose.Frame];
        if (NpcVisible && _roomNpc is { } npc && _npcArt is { } idle && _npcPoses is { } npcSprites &&
            npc.Placement.Y <= (_walk.Position.Y >> 8))
            DrawActor(npcSprites[idle.PoseAt(Math.Max(0, _npcAge - 2))], npc.Placement.Position);
        if (_heartText?.IsOpen == true && _heartArt is { } heldHeart)
        {
            DrawActor(heldHeart.Holding, _walk.Position);
            var heldAt = _walk.Position with { X = unchecked((ushort)(_walk.Position.X + (heldHeart.HeldX << 8))) };
            DrawActor(heldHeart.Item, heldAt, heldHeart.HeldY);
        }
        else
            DrawActor(link, _walk.Position);
        if (_walk.Opening is null && _walk.Observer is { } foregroundObserver && _observerPoses is { } foregroundObserverArt &&
            foregroundObserver.Position.Y > _walk.Position.Y)
            DrawActor(foregroundObserverArt[foregroundObserver.Pose], foregroundObserver.Position);
        if (NpcVisible && _roomNpc is { } foregroundNpc && _npcArt is { } foregroundIdle && _npcPoses is { } foregroundPoses &&
            foregroundNpc.Placement.Y > (_walk.Position.Y >> 8))
            DrawActor(foregroundPoses[foregroundIdle.PoseAt(Math.Max(0, _npcAge - 2))], foregroundNpc.Placement.Position);
        if (_walk.RoomTreasure is { Visible: true } groundTreasure && _heartArt is { } groundArt)
            DrawActor(groundArt.Item, groundTreasure.Position);
        if (_gelPoses is { } overlayGelArt)
            foreach (var gel in _walk.Gels)
                if (gel.Visible && gel.DrawAboveLink)
                    DrawActor(overlayGelArt[gel.Pose], gel.Position, gel.Z >> 8);

        void DrawActor(Texture2D texture, WalkingPosition position, int height = 0)
        {
            var y = position.Y >> 8;
            if (y >= 0xf0)
                y -= 256;
            var x = position.X >> 8;
            if (_walk.ScrollDirection == ScreenEdge.Left && x >= 0xf0)
                x -= 256;
            var at = new Vector2(x, y + height) - camera - texture.GetSize() / 2;
            var region = new Rect2(at, texture.GetSize()).Intersection(viewport);
            if (region.HasArea())
                DrawTextureRectRegion(texture, region, new Rect2(region.Position - at, region.Size));
        }
        if (_walk.Chest?.DisplayPosition is { } itemPosition && _chestTreasure is { } itemTexture)
            DrawActor(itemTexture, itemPosition);
        if (_walk.KeyDoors?.KeySprite is { } key && _keySprite is { } keyTexture)
            DrawActor(keyTexture, key.Position, key.Height);
        var text = OpenTextbox;
        if (text?.ImageIndex is { } textIndex)
            DrawTexture(TextImage(text, textIndex), new Vector2(text.Left, text.Top));
        var title = tree ? (_walk.IsPast ? "Past Maku Tree" : "Maku Tree") : path ? "Maku Road" : _walk.IsPast ? "Lynna Village" : "Lynna City";
        DrawString(ThemeDB.FallbackFont, new Vector2(0, -8), $"Ages • {title} • ${_walk.RoomGroup:x2}{_walk.Room:x2}", fontSize: 12);
        var label = text is not null ?
            (text.AwaitsInput ? "Z / X to continue" : " ") : _walk.Phase switch
        {
            MakuWarpPhase.Leaving => "Leaving the room",
            MakuWarpPhase.Entering => $"Entering {title}",
            MakuWarpPhase.Scrolling => "Crossing the dungeon room",
            _ when tree && _advice is not null => "Z to talk • South to Lynna City",
            _ when _walk.TileSequence is { Complete: false } => "The southern gate opens",
            _ when _walk.TileSequence is { Complete: true } && tree && _walk.IsPast => "The southern gate is open",
            _ when _continuousReplay?.Complete == true => "Arrived in past Lynna Village",
            _ when _battleReplay is not null => "Rescue battle dialogue",
            _ when _arrowScenario == 2 => "Enemy arrow deflection",
            _ when _arrowScenario >= 0 => "Enemy arrow flight",
            _ when _playableRescue && _walk.Opening?.ReadyToApproach == true => "Move closer to the Sprout",
            _ when _playableRescue && _walk.Opening is not null => "Maku Sprout rescue",
            _ when _playableRescue && _walk.ActiveArchers > 0 => "Z: Sword • Defeat the Moblins",
            _ when _playableRescue && tree => "Head south to Lynna Village",
            _ when _walk.ActiveArchers != 0 => "Masked Moblin movement preview",
            _ when tree && _walk.IsPast => "The stair leads back to Maku Road",
            _ when tree => "Walk south to Lynna City",
            _ when _walk.IsPast && _walk.Room == MakuWalk.PastPathRoom => "North: Maku Road • South: Lynna Village",
            _ when ReferenceShutterOpen => "North shutter open • Walk around the block",
            _ when AtReferenceShutter => "Push the block north to open the shutter",
            _ when _walk.KeyDoors?.KeySprite is not null && _walk.UnlockedEdges(_walk.Room) != 0 => "Small Key spent • West door open",
            _ when _walk.FlyingEnemies is { } group && _swordPoses is not null => $"Keese: {group.EnemyCount} • Z: Sword",
            _ when _walk.FlyingEnemies is not null => $"Keese • Health {_walk.Vitality.Health}/12",
            _ when _returning && _walk.EnemyShutters?.AllPassable == true && _walk.Gels.Count == 0 => "Gel room clear • Small Key retained",
            _ when _walk.Gels.Any(gel => gel.Phase == GelPhase.Attached) => "Gel attached • Tap buttons to shake it off",
            _ when _walk.TriggerRewards?.HasRevealedChest == true => "Pressure switch pressed • Chest revealed",
            _ when _walk.EnemyShutters?.AllPassable == true => "Shutters open • North to the next room",
            _ when _walk.Gels.Count != 0 => $"Gels: {_walk.CountedGels}" + (_swordPoses is null ? "" : " • Z: Sword"),
            _ when _walk.TriggerShutters is not null && _walk.FloorSwitches?.ActiveTriggers is > 0 => "Floor switch pressed • North shutter open",
            _ when _walk.Stalfos.Count != 0 => $"Stalfos • Health {_walk.Vitality.Health}/12",
            _ when _walk.StairReveal?.Visible == true => "The blocks revealed the stairs",
            _ when path && _walk.UnlockedEdges(_walk.Room) != 0 => "Key door unlocked",
            _ when _walk.IsPast && path => "Maku Road interior",
            _ when _walk.IsPast => "North: Maku Road entrance",
            _ when _walk.Room == MakuWalk.PathTopRoom => "North: Maku Tree • South: Maku Road",
            _ when _walk.Room == MakuWalk.PathRoom => "North: Maku Road • South: Lynna City",
            _ when path => "North / south: Maku Road",
            _ => "North: Maku Tree • West door: Maku Path",
        };
        DrawString(ThemeDB.FallbackFont, new Vector2(0, height + 15), label, fontSize: 10);
    }

    private void DrawRoom(byte room, Vector2 origin, Rect2 viewport, Vector2 camera)
    {
        var texture = _rooms[room];
        var roomRect = new Rect2(origin - camera, texture.GetSize());
        var visible = roomRect.Intersection(viewport);
        if (visible.HasArea())
            DrawTextureRectRegion(texture, visible, new Rect2(visible.Position - roomRect.Position, visible.Size));
    }

    private Texture2D TextImage(NativeTextbox box, int index)
    {
        if (_textImages.TryGetValue((box, index), out var texture))
            return texture;

        using var image = Image.CreateFromData(NativeTextbox.Width, NativeTextbox.Height, false, Image.Format.Rgb8,
            box.RenderRgb(index).ToArray());
        var created = ImageTexture.CreateFromImage(image);
        _textImages.Add((box, index), created);
        return created;
    }
}

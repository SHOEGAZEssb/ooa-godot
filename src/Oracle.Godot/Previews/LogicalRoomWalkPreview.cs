using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

internal sealed record LogicalRoomVisual(LogicalRoomGround Ground, RoomLayout Layout, Texture2D Background,
    TilesetAtlas Atlas, MetatileProperties Metatiles, byte CollisionIndex, byte Dungeon)
{
    internal RoomVramPatch? VramPatch { get; init; }
}

/// <summary>Movement and scroll probe assembled from logical layouts, atlases, and metatile properties.</summary>
public partial class LogicalRoomWalkPreview : Node2D
{
    private static readonly (StringName Action, DPad Button)[] Directions =
    [
        ("ui_right", DPad.Right), ("ui_left", DPad.Left), ("ui_up", DPad.Up), ("ui_down", DPad.Down),
    ];

    private Game _game;
    private LogicalRoomWalk _walk = null!;
    private Func<LayoutAddress, LogicalRoomVisual?> _admit = null!;
    private RoomCamera _camera;
    private LinkWalkPose _pose = null!;
    private Texture2D[,] _link = null!;
    private Texture2D[] _pitPoses = [];
    private bool _moved;
    private bool _iceWasCoasting;
    private bool _beltWasCarrying;
    private bool _pauseOnFirstArrow;
    private bool _pauseOnTektiteLeap;
    private Texture2D[] _tektitePoses = [];
    private Texture2D[] _moldormPoses = [];
    private bool _replayPartOverlap, _replaySideContact, _replaySideSword;
    private OracleRandom _roomRandom = null!;
    private Texture2D[] _keesePoses = [];
    private Texture2D[] _stalfosPoses = [];
    private readonly Dictionary<byte, Texture2D[]> _swordMoblinPoses = [];
    private readonly Dictionary<byte, Texture2D[,]> _darknutPoses = [];
    private Texture2D[] _gelPoses = [], _archerPoses = [], _arrowPoses = [];
    private Texture2D? _movingBlockArt;
    private Texture2D[] _revealPuffPoses = [];
    private readonly Dictionary<string, Texture2D[]> _roomPuffArt = new();
    private string? _blockArtTileset;
    private readonly Dictionary<(string Tileset, byte Metatile), Texture2D> _movingMetatileArt = new();
    private readonly Dictionary<(TilesetAtlas Atlas, byte Tile), Texture2D> _blockMetatiles = [];
    private Texture2D? _changedBackground, _scrollBackground;
    private readonly Dictionary<ushort, NativeTextbox?> _chestText = [];
    private readonly Dictionary<(NativeTextbox, int), Texture2D> _itemTextImages = [];
    private readonly Dictionary<NpcTalkPlacement, (NpcIdleArtwork Idle, Texture2D[] Sprites)> _npcArt = [];
    private readonly Dictionary<NpcTalkPlacement, (NpcIdleArtwork Idle, Texture2D[] Sprites)> _npcCueWalkArt = [];
    private NativeTextbox? _activeItemText;
    private NativeTextbox[] _groundTreasureTexts = [];
    private HeartPieceAwardTiming? _heartPieceTiming;
    private GroundTreasureArtwork? _groundTreasureArt;
    private RewardRoomArtwork? _sideRewardArt;
    private Texture2D? _holdPose;
    private readonly Dictionary<byte, Texture2D?> _treasureArt = [];
    private int _tileRevision;
    private DirectRoomLanding? _fixtureLanding;
    private bool _swordShortcutOnA;
    private Texture2D[,]? _swordPoses;
    private Texture2D[,]? _smokePoses;
    private Texture2D[]? _grassDebris, _seasonalGrassDebris;
    private readonly Dictionary<byte, Texture2D> _itemDrops = [];
    private static readonly StringName ItemA = "logical_item_a";
    private static readonly StringName ItemB = "logical_item_b";


    private GameplayAudioPlayer? _gameplayAudio;

    internal void PlayTextboxCommand(byte command) => _gameplayAudio?.PlayTextboxCommand(command);

    internal void EnableAudio(RoomMusicCatalog music, Func<byte, Stream?> open, bool verify,
        RoomObjectCatalog? freshOpening = null, byte mode = 0)
    {
        _walk.EnableAudio(music, freshOpening, mode);
        _gameplayAudio = new(_game, _walk.Audio, open, verify);
        AddChild(_gameplayAudio);
    }

    internal void Initialize(Game game, LogicalRoomVisual initial, Func<LayoutAddress, LogicalRoomVisual?> admit,
        GroundWalking walking, OverworldEdges edges, WarpCatalog warps, LinkWalkSprite link, byte? spawnTile,
        Func<LayoutAddress, LogicalRoomVisual?>? admitSideView = null, ushort roomSeed = 0x715a, DirectRoomLanding? fixtureLanding = null,
        (WalkingPosition Position, int Facing)? fixtureStart = null, int? spawnFacing = null)
    {
        _game = game;
        _roomRandom = new(roomSeed);
        _fixtureLanding = fixtureLanding;
        _admit = address => admit(address) ?? admitSideView?.Invoke(address);
        Bind(ItemA, Key.Z, JoyButton.A);
        Bind(ItemB, Key.X, JoyButton.B);
        var position = fixtureStart?.Position ?? fixtureLanding?.Position ?? (spawnTile is byte tile ? PositionAt(initial, tile) : FindStart(initial));
        var facing = fixtureStart?.Facing ?? fixtureLanding?.Facing ?? spawnFacing ?? 2;
        _walk = new(walking, edges, warps, address => admit(address)?.Ground, initial.Ground, position);
        _walk.EnableGroundEffects(facing);
        if (admitSideView is not null)
            _walk.EnableSideViewStairs(address => admitSideView(address)?.Ground);
        _pitPoses = Enumerable.Range(0, 3).Select(frame =>
        {
            using var image = Image.CreateFromData(LinkWalkSprite.Size, LinkWalkSprite.Size, false, Image.Format.Rgba8, link.RenderFallRgba(frame));
            return (Texture2D)ImageTexture.CreateFromImage(image);
        }).ToArray();
        _camera = RoomCamera.CenterAt(position, initial.Background.GetWidth(), initial.Background.GetHeight());
        _link = new Texture2D[4, link.FrameCount];
        for (var direction = 0; direction < 4; direction++)
        for (var frame = 0; frame < link.FrameCount; frame++)
        {
            using var image = Image.CreateFromData(LinkWalkSprite.Size, LinkWalkSprite.Size, false,
                Image.Format.Rgba8, link.RenderRgba(direction, frame));
            _link[direction, frame] = ImageTexture.CreateFromImage(image);
        }
        _pose = new LinkWalkPose(link, facing);
        if (fixtureLanding is { } arrival)
            GD.Print($"LOGICAL_ROOM_WARP_FIXTURE {game} {initial.Ground.Address} tile={arrival.Tile:x2} facing={arrival.Facing} seed={roomSeed:x4}");
        GD.Print($"LOGICAL_ROOM_WALK_OK {game} {initial.Ground.Address} x={position.X:x4} y={position.Y:x4}");
    }

    internal byte RoomFlagsAt(LayoutAddress address) => _walk.RoomFlagsAt(address);
    internal void EnableImportedIce(IceMotion motion) => _walk.EnableIceMotion(motion);
    internal bool HasStoryFlag(byte flag) => _walk.HasStoryFlag(flag);
    internal void SeedRoomFlags(LayoutAddress room, byte flags) => _walk.SeedRoomFlags(room, flags);
    internal void EnableApproachCues(IEnumerable<RoomApproachCue> cues, Func<ushort, NativeTextbox?> textFactory)
        => _walk.EnableApproachCues(cues, textFactory);

    internal void EnableArrivalCues(IEnumerable<RoomArrivalCue> cues, Func<ushort, NativeTextbox?> textFactory)
        => _walk.EnableArrivalCues(cues, textFactory);

    internal void EnableImportedVerticalWarps(RoomEntryCatalog rooms)
        => _walk.EnableVerticalWarpWalks(address => rooms.EdgeWarpsIn(address.Group, address.Index));

    private static readonly StringName ReloadSideReward = "logical_reload_side_reward";
    private bool _directSideReward;
    private bool _directSideLadders;

    internal void StartSideViewRoom(byte initialFlags, bool ladders)
    {
        (_directSideReward, _directSideLadders) = (true, ladders);
        if (!InputMap.HasAction(ReloadSideReward))
        {
            InputMap.AddAction(ReloadSideReward);
            InputMap.ActionAddEvent(ReloadSideReward, new InputEventKey { PhysicalKeycode = Key.R });
        }
        _walk.SeedRoomFlags(initialFlags);
        _walk.StartSideViewRoom();
        GD.Print($"LOGICAL_ROOM_SIDE_START {_game} {_walk.Room.Address} x={_walk.Position.X:x4} y={_walk.Position.Y:x4}");
    }

    internal void EnableDungeonFloors(DungeonLayoutCatalog floors) => _walk.EnableDungeonFloors(floors);

    internal void EnableDungeonDoors(RoomEntryCatalog rooms, DungeonShutterRules? enemyDoors = null,
        RoomObjectCatalog? objects = null, byte mode = 0)
    {
        _walk.EnableDungeonDoors(room =>
        {
            if (_admit(room.Address) is not { } visual)
                return null;
            var records = objects?.Select(room.Address.Group, room.Address.Index, mode).ToArray() ?? [];
            return new(rooms.KeyDoorsIn(visual.Layout).ToArray(), rooms.EntryShuttersIn(visual.Layout).ToArray(),
                enemyDoors?.In(room.Address, records).ToArray(),
                EnemyCountIsPartial: records.Any(actor => actor is { Kind: RoomObjectKind.PositionedInteraction, Id: 0x13 }),
                TriggerGates: enemyDoors?.TriggerGatesIn(room.Address, records).ToArray());
        });
    }

    internal void EnableFloorBlocks(RoomEntryCatalog rooms, RoomObjectCatalog objects, byte mode, DungeonScriptCatalog? scripts,
        FloorPartArtwork? artwork, ObjectWaterHazards? waterHazards = null)
    {
        _blockArtTileset = artwork?.BlockTileset;
        if (artwork is not null)
        {
            using var image = Image.CreateFromData(FloorPartArtwork.Size, FloorPartArtwork.Size, false,
                Image.Format.Rgba8, artwork.BlockRgba);
            _movingBlockArt = ImageTexture.CreateFromImage(image);
        }
        _revealPuffPoses = artwork?.RevealPuffRgba.Select(frame =>
        {
            using var image = Image.CreateFromData(RoomRevealPuff.Size, RoomRevealPuff.Size, false, Image.Format.Rgba8, frame);
            return (Texture2D)ImageTexture.CreateFromImage(image);
        }).ToArray() ?? [];
        _walk.EnableFloorBlocks(room =>
        {
            if (_admit(room.Address) is not { } visual)
                return null;
            var heldTiles = objects.BlockGatesIn(room.Address, mode).Select(gate => (int)gate.Tile).ToHashSet();
            return new(rooms.FloorBlocksIn(visual.Layout).ToArray(), heldTiles,
                objects.InitialFloorBlockTrigger(room.Address, visual.Layout, mode, scripts, visual.Dungeon),
                cell => (visual.Layout.TileAt(cell & 15, cell >> 4), visual.Ground.Collision.Tiles[cell]),
                tile => waterHazards?.IsWater(visual.CollisionIndex, tile) == true);
        });
    }

    private readonly Texture2D?[] _doorKeyPoses = new Texture2D?[2];

    internal void EnableKeyDoorPresentation(Func<ushort, NativeTextbox?> find, Func<byte, byte[]?> findKeyGraphic)
    {
        _walk.EnableKeyDoorHints(find);
        for (byte kind = 0; kind < _doorKeyPoses.Length; kind++)
        {
            if (findKeyGraphic(kind) is not { } pixels)
                continue;
            using var image = Image.CreateFromData(TreasureArtwork.Size, TreasureArtwork.Size, false, Image.Format.Rgba8, pixels);
            _doorKeyPoses[kind] = ImageTexture.CreateFromImage(image);
        }
    }

    internal void GrantFixtureKey(bool bossKey = false)
    {
        if (_walk.Room.DungeonIndex == 0xff)
            throw new ArgumentException("The fixture key requires a dungeon room.");
        if (bossKey)
            _walk.DungeonItems.GrantBossKey(_walk.Room.DungeonIndex);
        else
            _walk.DungeonItems.Keys.Grant(_walk.Room.DungeonIndex);
    }

    internal void EnableTileSequences(RoomEntryCatalog rooms)
        => _walk.EnableTileSequences(room => rooms.TileSequenceIn(room.Group, room.Index), _roomRandom);

    internal void EnableNpcTalk(RoomEntryCatalog rooms, IReadOnlySet<byte> storyFlags,
        Func<NpcTalkPlacement, (NpcIdleArtwork? Idle, NativeTextbox? Text, NativeTextbox? Repeat, NativeTextbox? Cue, NpcIdleArtwork? CueWalk)?> load, RoomNpcSpawnCatalog? spawns = null)
    {
        _walk.EnableNpcs(room => Admit(room).ToArray(), storyFlags.Contains, spawns is null ? null : spawns.RetainsCues);

        IEnumerable<NpcDialogue> Admit(LogicalRoomGround room)
        {
            var ordinary = rooms.NpcTalkIn(room.Address.Group, room.Address.Index);
            var conditional = spawns?.In(room.Address, _walk.RoomFlagsAt(room.Address)) ?? [];
            foreach (var placement in ordinary.Concat(conditional))
            {
                if (placement.RequiredStoryFlag != 0 && !storyFlags.Contains(placement.RequiredStoryFlag) && !_walk.HasStoryFlag(placement.RequiredStoryFlag) ||
                    load(placement) is not { } assets)
                    continue;
                RememberArtwork(_npcArt, assets.Idle, placement);
                RememberArtwork(_npcCueWalkArt, assets.CueWalk, placement);
                GD.Print($"LOGICAL_ROOM_NPC {_game} {room.Address} text={placement.Text:x4}");
                yield return new(placement, assets.Text, assets.Repeat, assets.Cue);
            }
        }
    }

    private static void RememberArtwork(Dictionary<NpcTalkPlacement, (NpcIdleArtwork Idle, Texture2D[] Sprites)> cache,
        NpcIdleArtwork? artwork, NpcTalkPlacement placement)
    {
        if (artwork is null || cache.ContainsKey(placement))
            return;
        var poses = artwork.Poses.Select(pixels =>
        {
            using var image = Image.CreateFromData(NpcIdleArtwork.Size, NpcIdleArtwork.Size, false, Image.Format.Rgba8, pixels);
            return (Texture2D)ImageTexture.CreateFromImage(image);
        }).ToArray();
        cache.Add(placement, (artwork, poses));
    }

    internal void EnableTileDoorways(WarpSurfaces surfaces)
        => _walk.EnableTileDoorways(surfaces, room =>
        {
            var visual = _admit(room.Address);
            return visual is null ? null : new(visual.Layout, visual.CollisionIndex);
        });

    internal void EnableImportedActors(RoomObjectCatalog objects, ActorMotion motion, byte[][] poses, BodyContact body, byte mode,
        DungeonScriptCatalog scripts, EnemySpawnSurfaces? surfaces, StalfosArtwork? stalfos, byte initialDefeatFixture = 0,
        GelArtwork? gels = null, ItemDropRules? itemDrops = null,
        DarknutCapture? darknut = null, byte[][]? redDarknut = null,
        CardinalArcherCapture? archer = null, EnemyArrowCapture? arrows = null, SwordMoblinResources? swordMoblin = null, TektiteResources? tektite = null, SwordMoblinResources? redMoblin = null, MoldormResources? moldorm = null, GroundOctorokArtwork? octorok = null, byte[]? bladeTrapPixels = null, byte[][]? beetlePixels = null, byte[][]? polsPixels = null)
    {
        _keesePoses = poses.Select(pixels =>
        {
            using var image = Image.CreateFromData(KeeseArtwork.Size, KeeseArtwork.Size, false, Image.Format.Rgba8, pixels);
            return (Texture2D)ImageTexture.CreateFromImage(image);
        }).ToArray();
        _stalfosPoses = stalfos?.Poses.Select(pixels =>
        {
            using var image = Image.CreateFromData(StalfosArtwork.Size, StalfosArtwork.Size, false, Image.Format.Rgba8, pixels);
            return (Texture2D)ImageTexture.CreateFromImage(image);
        }).ToArray() ?? [];
        _gelPoses = gels?.Poses.Select(pixels =>
        {
            using var image = Image.CreateFromData(GelArtwork.Size, GelArtwork.Size, false, Image.Format.Rgba8, pixels);
            return (Texture2D)ImageTexture.CreateFromImage(image);
        }).ToArray() ?? [];
        if (archer is not null)
            _archerPoses = archer.Poses.Select(pixels => SpriteTexture(pixels, CardinalArcherCapture.Size)).ToArray();
        if (arrows is not null)
            _arrowPoses = Enumerable.Range(0, 8).Select(pose => SpriteTexture(arrows.PosePixels(pose), EnemyArrowCapture.Size)).ToArray();
        if (swordMoblin is not null)
            BindSwordMoblin(1, swordMoblin);
        if (redMoblin is not null)
            BindSwordMoblin(0, redMoblin);

        void BindSwordMoblin(byte subtype, SwordMoblinResources art)
            => _swordMoblinPoses[subtype] = Enumerable.Range(0, 8).Select(pose =>
                SpriteTexture(art.Pose(pose / 2, pose % 2), SwordMoblinResources.Size)).ToArray();
        if (tektite is not null)
            _tektitePoses = Enumerable.Range(0, 4).Select(pose =>
                SpriteTexture(tektite.Pose(pose / 2, (pose & 1) != 0), TektiteResources.Size)).ToArray();
        if (moldorm is not null)
            _moldormPoses = Enumerable.Range(0, MoldormResources.PoseCount).Select(pose =>
                SpriteTexture(moldorm.Pose(pose), MoldormResources.Size)).ToArray();
        if (octorok is not null)
            LoadGroundOctorokArt(octorok);
        if (bladeTrapPixels is not null)
            _blueBladeTrapArt = Texture(bladeTrapPixels, BlueBladeTrapArtwork.Size);
        if (beetlePixels is not null)
            _beetlePoses = beetlePixels.Select(pixels => Texture(pixels, SpikedBeetleArtwork.Size)).ToArray();
        if (polsPixels is not null)
            _polsPoses = polsPixels.Select(pixels => Texture(pixels, PolsVoiceArtwork.Size)).ToArray();
        static Texture2D SpriteTexture(byte[] pixels, int size)
        {
            using var image = Image.CreateFromData(size, size, false, Image.Format.Rgba8, pixels);
            return ImageTexture.CreateFromImage(image);
        }
        if (darknut is not null)
            LoadDarknutPoses(1, darknut.RenderRgba);
        if (redDarknut is not null)
            LoadDarknutPoses(0, (direction, frame) => redDarknut[direction * 2 + frame]);

        void LoadDarknutPoses(byte subtype, Func<int, int, byte[]> source)
        {
            var posesForSubtype = new Texture2D[4, 2];
            for (var direction = 0; direction < 4; direction++)
            for (var frame = 0; frame < 2; frame++)
            {
                using var image = Image.CreateFromData(DarknutCapture.Size, DarknutCapture.Size, false, Image.Format.Rgba8,
                    source(direction, frame));
                posesForSubtype[direction, frame] = ImageTexture.CreateFromImage(image);
            }
            _darknutPoses.Add(subtype, posesForSubtype);
        }
        var firstAdmission = true;
        _walk.EnableEnemiesWithArrival((room, arrival, defeated) =>
        {
            var visual = _admit(room.Address)!;
            if (firstAdmission)
                defeated |= initialDefeatFixture;
            firstAdmission = false;
            var enemies = RoomEnemyActors.Admit(room.Address, objects.Select(room.Address.Group, room.Address.Index, mode),
                motion, room.Collision, _roomRandom, arrival.Edge, defeated,
                surfaces is null ? null : tile => surfaces.CanSpawn(visual.CollisionIndex,
                    visual.Layout, room.Collision, tile), stalfos?.Contact, itemDrops, darknut, hasRedDarknut: redDarknut is not null,
                metatileAt: tile => _walk.MetatileAt(tile, visual.Layout.TileAt(tile & 15, tile >> 4)), archerBody: archer?.Body, swordMoblin: swordMoblin, tektite: tektite, redMoblin: redMoblin, warpArrivalTile: arrival.WarpTile, moldorm: moldorm, enableGroundOctoroks: octorok is not null, enableBladeTraps: bladeTrapPixels is not null, enableBeetles: beetlePixels is not null, enablePolsVoice: polsPixels is not null);
            if (enemies.TileDropProducers.Count > 0)
                GD.Print($"LOGICAL_ROOM_DROP_PRODUCERS {_game} {room.Address} count={enemies.TileDropProducers.Count}");
            if (enemies.Archers.Count > 0)
                GD.Print($"LOGICAL_ROOM_ARCHERS {_game} {room.Address} count={enemies.Archers.Count}");
            if (enemies.Tektites.Count != 0)
                GD.Print($"LOGICAL_ROOM_TEKTITES {_game} {room.Address} count={enemies.Tektites.Count}");
            if (enemies.Octoroks.Count != 0)
                GD.Print($"LOGICAL_ROOM_OCTOROKS {_game} {room.Address} count={enemies.Octoroks.Count}");
            if (enemies.Moldorms.Count != 0)
                GD.Print($"LOGICAL_ROOM_MOLDORM {_game} {room.Address} count={enemies.Moldorms.Count}");
            if (enemies.SwordMoblins.Count > 0)
                GD.Print($"LOGICAL_ROOM_SWORD_MOBLIN {_game} {room.Address} count={enemies.SwordMoblins.Count}");
            if (enemies.Darknuts.Count > 0)
                GD.Print($"LOGICAL_ROOM_DARKNUT {_game} {room.Address} count={enemies.Darknuts.Count} subtype={enemies.Darknuts[0].Subtype}");
            if (enemies.Keese is { } flock)
            {
                GD.Print($"LOGICAL_ROOM_KEESE {_game} {room.Address} count={flock.Actors.Count}");
                if (arrival.WarpTile is not null)
                    GD.Print($"LOGICAL_ROOM_WARP_KEESE {_game} {room.Address} " +
                        string.Join(" ", flock.Actors.Select(actor => $"{actor.RoomSlot}:{actor.Position.X >> 8:x2},{actor.Position.Y >> 8:x2}")) +
                        $" rng={_roomRandom.State:x4}");
            }
            if (enemies.Stalfos is { } group)
                GD.Print($"LOGICAL_ROOM_STALFOS {_game} {room.Address} count={group.Actors.Count}");
            if (enemies.Gels is { } gelGroup)
                GD.Print($"LOGICAL_ROOM_GELS {_game} {room.Address} count={gelGroup.Actors.Count}");
            return enemies;
        }, body, _fixtureLanding is { } landing ? EnemyRoomArrival.FromWarp(landing.Tile) : EnemyRoomArrival.FromScroll(ScreenEdge.Up),
            admitSideView: true);
        _walk.EnableRewards((room, tiles) => new(scripts, objects.Select(room.Address.Group, room.Address.Index, mode),
            tiles, _admit(room.Address)!.Metatiles, room.DungeonIndex));
    }

    internal void EnableImportedSideRewards(RoomObjectCatalog objects, DungeonScriptCatalog scripts,
        RupeeTreasureCatalog treasures, byte mode, Func<byte, NativeTextbox?> loadText, Func<byte, byte[]?> loadArt)
    {
        _walk.EnableSideViewRewards(room =>
        {
            _sideRewardArt = null;
            if (scripts.RupeePickup(objects.Select(room.Address.Group, room.Address.Index, mode), room.DungeonIndex, treasures) is not { } pickup ||
                loadText(pickup.Treasure.Text) is not { } text)
                return null;
            _sideRewardArt = new(loadArt(pickup.Treasure.Graphics), text);
            return new(pickup, text);
        });
    }

    internal void EnableFloorSwitches(RoomObjectCatalog objects, byte mode)
        => _walk.EnableFloorSwitches((room, tiles) =>
        {
            if (_admit(room.Address) is not { Layout: var layout })
                return null;
            return RoomFloorSwitches.Admit(tiles, objects.Select(room.Address.Group, room.Address.Index, mode),
                tile => (tile & 15) < layout.Width && (tile >> 4) < layout.Height ? layout.TileAt(tile & 15, tile >> 4) : (byte)0x0c);
        });

    internal void EnableImportedDungeonTitles(RoomObjectCatalog objects, DungeonEntryTitles titles, byte mode,
        Func<ushort, NativeTextbox?> load)
        => _walk.EnableDungeonTitles(room =>
            titles.Find(room.DungeonIndex, objects.Select(room.Address.Group, room.Address.Index, mode)) is { } placement &&
            load(placement.Text) is { } box ? new(placement, box) : null);

    internal void EnableImportedCrystalSwitches(RoomObjectCatalog objects, byte mode, CrystalSwitchRules rules)
        => _walk.EnableCrystalSwitches(rules, objects, mode, room => _admit(room.Address) is { } visual
            ? new(visual.Layout, visual.CollisionIndex, visual.Metatiles) : null);

    internal void EnableImportedSigns(SignTextCatalog signs, Func<ushort, NativeTextbox?> text)
        => _walk.EnableSigns(signs, address => _admit(address)?.Layout, text);

    internal void EnableImportedGroundTreasure(RoomObjectCatalog objects, byte mode, GroundTreasureArtwork artwork,
        NativeTextbox[] texts, HeartPieceAwardTiming timing)
    {
        (_groundTreasureArt, _groundTreasureTexts, _heartPieceTiming) = (artwork, texts, timing);
        _walk.EnableGroundTreasures(room => objects.FixedHeartPiece(room.Address, mode));
    }

    internal void SeedHeartPieceFixture(int count)
    {
        _walk.LoadHeartPieces(count);
        _walk.Vitality.QueueHit(new(0xf8, 0, 0, 0, EnemyContact.Body));
    }

    internal void EnableImportedChests(RoomEntryCatalog rooms, Func<ushort, NativeTextbox?> loadText, Func<byte, byte[]?> loadArt, byte[]? heldPose)
    {
        if (heldPose is not null)
        {
            using var image = Image.CreateFromData(HeldItemPose.Size, HeldItemPose.Size, false, Image.Format.Rgba8, heldPose);
            _holdPose = ImageTexture.CreateFromImage(image);
        }
        _walk.EnableChests(room =>
        {
            if (rooms.ChestIn(room.Address.Group, room.Address.Index) is not { } placement ||
                _admit(room.Address) is not { } visual)
                return null;
            if (!_chestText.TryGetValue(placement.TextId, out var text))
                _chestText.Add(placement.TextId, text = loadText(placement.TextId));
            if (text is null)
                return null;
            if (!_treasureArt.ContainsKey(placement.Graphics))
            {
                Texture2D? texture = null;
                if (loadArt(placement.Graphics) is { } pixels)
                {
                    using var image = Image.CreateFromData(TreasureArtwork.Size, TreasureArtwork.Size, false, Image.Format.Rgba8, pixels);
                    texture = ImageTexture.CreateFromImage(image);
                }
                _treasureArt.Add(placement.Graphics, texture);
            }
            return new(placement, visual.Layout.TileAt(placement.Tile & 15, placement.Tile >> 4), visual.Dungeon);
        });
    }

    private static Texture2D ReadRgbTexture(BinaryReader reader, int width, int height)
    {
        var pixels = reader.ReadBytes(width * height * 3);
        if (pixels.Length != width * height * 3)
            throw new InvalidDataException("Truncated RGB artwork.");
        using var image = Image.CreateFromData(width, height, false, Image.Format.Rgb8, pixels);
        return ImageTexture.CreateFromImage(image);
    }

    private static void Bind(StringName action, Key key, JoyButton joy)
    {
        if (InputMap.HasAction(action))
            return;
        InputMap.AddAction(action);
        InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
        InputMap.ActionAddEvent(action, new InputEventJoypadButton { ButtonIndex = joy });
    }

    internal void EnableSwordTerrain(BreakableTiles rules)
    {
        _walk.EnableSwordTerrain(room => _admit(room.Address) is { } visual
            ? new(rules, visual.Layout, visual.Metatiles, visual.CollisionIndex)
            : null);
    }

    internal void EnableItemDropRules(ItemDropRules rules) => _walk.EnableItemDropRules(rules, _roomRandom);

    internal void EnableGroundItemDrop(byte kind, byte[] pixels)
    {
        using var image = Image.CreateFromData(GroundDropArtwork.Size, GroundDropArtwork.Size,
            false, Image.Format.Rgba8, pixels);
        _itemDrops.Add(kind, ImageTexture.CreateFromImage(image));
        _walk.EnableGroundItemDrop(kind);
    }

    internal void EnableGrassDebris(GrassDebrisArtwork artwork, bool seasonal)
    {
        var poses = Enumerable.Range(0, GrassDebrisArtwork.PoseCount).Select(pose =>
        {
            using var image = Image.CreateFromData(GrassDebrisArtwork.Size, GrassDebrisArtwork.Size,
                false, Image.Format.Rgba8, artwork.Pose(pose));
            return (Texture2D)ImageTexture.CreateFromImage(image);
        }).ToArray();
        if (seasonal)
            _seasonalGrassDebris = poses;
        else
            _grassDebris = poses;
    }

    internal void EquipFixtureSword(LinkSwordArtwork sword, DeathPuffArtwork smoke, int facing = 0, bool swordShortcutOnA = false)
    {
        _swordShortcutOnA = swordShortcutOnA;
        LoadSword(sword, facing);
        _walk.Inventory.Grant(InventoryItem.Sword, 1);
        _pose.Reset(_walk.Facing);
        LoadEnemyDefeatArt(smoke);
    }

    internal void LoadSword(LinkSwordArtwork sword, int? facing = null)
    {
        _walk.EnableSword(sword, initialFacing: facing ?? _walk.Facing);
        _swordPoses = new Texture2D[4, 4];
        for (var direction = 0; direction < 4; direction++)
        for (var phase = 0; phase < 4; phase++)
            _swordPoses[direction, phase] = Texture(sword.RenderRgba(direction, phase), LinkSwordArtwork.Size);
    }

    internal void LoadEnemyDefeatArt(DeathPuffArtwork smoke)
    {
        if (_smokePoses is not null)
            return;
        _smokePoses = new Texture2D[DeathPuffArtwork.FrameCount, 2];
        for (var frame = 0; frame < DeathPuffArtwork.FrameCount; frame++)
        for (var palette = 0; palette < 2; palette++)
            _smokePoses[frame, palette] = Texture(smoke.RenderRgba(frame, palette), DeathPuffArtwork.Size);
    }

    private static int GridOffset(int camera) => ((camera + 4) & ~7) - camera;

    private static WalkingPosition PositionAt(LogicalRoomVisual room, byte tile)
    {
        if ((tile & 15) >= room.Layout.Width || (tile >> 4) >= room.Layout.Height ||
            room.Ground.Collision.Tiles[tile] != 0 || room.Ground.Terrain.Types[tile] != 0)
            throw new ArgumentException("The selected start tile must be ordinary walkable ground.");
        return new((ushort)(((tile & 15) * 16 + 8) << 8), (ushort)(((tile >> 4) * 16 + 8) << 8));
    }

    private static WalkingPosition FindStart(LogicalRoomVisual room)
    {
        var centerX = room.Layout.Width / 2;
        var centerY = room.Layout.Height / 2;
        var best = int.MaxValue;
        var start = default(WalkingPosition);
        for (var y = 1; y < room.Layout.Height - 1; y++)
        for (var x = 1; x < room.Layout.Width - 1; x++)
        {
            var tile = y * 16 + x;
            var distance = Math.Abs(centerX - x) + Math.Abs(centerY - y);
            if (distance >= best || room.Ground.Collision.Tiles[tile] != 0 || room.Ground.Terrain.Types[tile] != 0)
                continue;
            best = distance;
            start = new((ushort)((x * 16 + 8) << 8), (ushort)((y * 16 + 8) << 8));
        }
        return best == int.MaxValue ? throw new InvalidOperationException("No ordinary ground for a preview spawn was found.") : start;
    }

    internal void PauseOnFirstArrow() => _pauseOnFirstArrow = true;
    internal void PauseOnTektiteLeap() => _pauseOnTektiteLeap = true;
    internal void ReplayPartOverlap() => _replayPartOverlap = true;
    internal void ReplaySideContact(bool sword)
        => (_replaySideContact, _replaySideSword) = (!sword, sword);

    public override void _PhysicsProcess(double delta)
    {
        if (TickSaveMenu() || TickDungeonMap() || TickEquipment() || TickEncounterOpeningCheck() || TickRewardRoutePrefix())
            return;
        var buttons = DPad.None;
        foreach (var (action, mask) in Directions)
            if (Input.IsActionPressed(action))
                buttons |= mask;
        if (_directSideReward)
        {
            if (!_directSideLadders)
                buttons &= DPad.Left | DPad.Right;
            if (Input.IsActionJustPressed(ReloadSideReward) && _walk.ReloadDirectSideViewReward())
            {
                _pose.Reset(_walk.Facing);
                if (_admit(_walk.Room.Address) is { } reloaded)
                    _camera = RoomCamera.CenterAt(_walk.Position, reloaded.Background.GetWidth(), reloaded.Background.GetHeight());
                GD.Print($"LOGICAL_ROOM_SIDE_REWARD_RELOADED {_walk.Room.Address} wallet={_walk.Rupees} flags={_walk.RoomFlags:x2}");
            }
        }
        var room = _walk.Room.Address;
        var position = _walk.Position;
        var health = _walk.Vitality.Health;
        var incoming = _walk.Scrolling;
        var enteringDoorway = _walk.DoorwayActive;
        var titleWasOpen = _walk.DungeonTitleBox is not null;
        var bossDoorWasOpen = _walk.KeyDoors?.BossDoorPassable == true;
        var keyHintWasOpen = _walk.KeyDoorHint is not null;
        var litTorches = _walk.LitTorchCount;
        var rangedSeed = _walk.RangedSeed;
        var boomerangState = _walk.Boomerang?.State ?? 0;
        var crystalBits = _walk.CrystalSwitchBits;
        var companionPhase = _walk.Companion?.Phase;
        var companionWet = _walk.Companion?.InWater == true;
        var cartPhase = _walk.ActiveMinecart?.Phase ?? MinecartPhase.Parked;
        var aimingSeed = _walk.AimingRangedSeed;
        var spinnerWasActive = _walk.DungeonSpinners.Any(actor => actor.State >= 2);
        var spinnerWasTurning = _walk.DungeonSpinners.Any(actor => actor.Pose >= 4);
        var switchWasBroken = _walk.SwitchBroken;
        var switchBox = _walk.SwitchText;
        var wasSideView = _walk.InSideView;
        var sideTextWasOpen = _walk.SideViewReward?.Text.IsOpen == true;
        var priorGashaSeeds = _walk.Inventory.GashaSeeds;
        var wasChoosingGasha = _walk.GashaPrompt?.IsChoosing == true;
        var owlWasOpen = _walk.OwlText is not null;
        var owlAwaitedInput = _walk.OwlText?.AwaitsInput == true;
        var signWasOpen = _walk.SignText is not null;
        var signAwaitedInput = _walk.SignText?.AwaitsInput == true;
        var priorPushPhase = _walk.ScenePushBody?.Phase;
        var priorPushText = _walk.PushSceneTextId;
        var followingBefore = _walk.RoomFollower?.Following == true;
        var performanceTextWasOpen = _walk.PresentationText is not null;
        var panoramaWasOpen = _walk.PanoramaFrame is not null;
        var npcTextWasOpen = _walk.NpcText is not null;
        var approachTextWasOpen = _walk.ApproachText is not null;
        var arrivalTextWasOpen = _walk.ArrivalText is not null;
        var harvestText = _walk.GashaHarvestText;
        var harvesting = _walk.GashaTreeShrink is not null && _walk.ControlsLocked;
        var wasEnteringSideView = _walk.EnteringSideView;
        var lavaPhase = _walk.LavaPhase;
        var priorPit = _walk.Pit?.Phase;
        var block = _walk.MovingBlock;
        var flags = _walk.RoomFlags;
        var puffWasVisible = _walk.RewardPuffs.Any();
        var revealWasVisible = _walk.PersistentRevealVisible;
        var chestWasVisible = _walk.RoomScriptChestVisible;
        var gatesWereOpen = _walk.EnemyGates?.AllPassable == true;
        var triggerGatesWereOpen = _walk.TriggerGates?.AllPassable == true;
        var latched = _walk.Enemies?.Gels?.Actors.Any(gel => gel.Phase == GelPhase.Attached) == true;
        var alreadyScrolling = incoming is not null;
        var alive = _walk.Enemies?.Keese?.Actors.Count(actor => actor.Health > 0);
        var count = _walk.Enemies?.EnemyCount;
        var roomEnemyCount = _walk.RoomEnemyCount;
        var oldBracelet = _walk.BraceletStage;
        var oldSwimming = _walk.Swimming;
        var wasSubmerged = _walk.Submerged;
        var oldStroke = _walk.FlipperStrokePhase;
        var mountWarpWasPending = _walk.MountedWarpActive;
        var depthWasPending = _walk.DepthTransition;
        var oldPegasus = _walk.PegasusTime;
        var jumping = _walk.FeatherFrame is not null;
        var wasDigging = _walk.ShovelDirt is not null;
        var oldBombStage = _walk.Bomb?.Stage;
        var heldBomb = _walk.Bomb?.Held == true;
        var beforeBombTiles = _walk.ChangedTiles.Count;
        var hadBraceletDebris = _walk.StoneDebris is not null;
        var items = (Input.IsActionPressed(ItemA) ? ((_swordShortcutOnA || BraceletEquipped) && _walk.Npcs.Count == 0 ? ItemButtons.B : ItemButtons.A) : ItemButtons.None)
            | (Input.IsActionPressed(ItemB) ? ItemButtons.B : ItemButtons.None);
        var textClosed = false;
        if (_activeItemText is { } box)
        {
            var wasAwaitingInput = box.AwaitsInput;
            box.Tick(Input.IsActionJustPressed(ItemA) || Input.IsActionJustPressed(ItemB),
                Directions.Any(entry => Input.IsActionJustPressed(entry.Action)), _walk.Frame);
            if (!wasAwaitingInput && box.AwaitsInput && _walk.RoomTreasure?.TextRequested == true)
                GD.Print($"LOGICAL_ROOM_GROUND_TREASURE_WAITING {_game} {room} pieces={_walk.HeartPieces}");
            if (_walk.HeartPieceAwardNumber != 0 && _heartPieceTiming is { } timing)
            {
                var oldCapacity = _walk.Vitality.MaxHealth;
                _walk.AdvanceHeartPiecePresentation(box.PublicationIndex, timing);
                if (_walk.Vitality.MaxHealth != oldCapacity)
                    GD.Print($"LOGICAL_ROOM_HEART_CONTAINER {_game} {room} health={_walk.Vitality.Health}/{_walk.Vitality.MaxHealth}");
            }
            textClosed = !box.IsOpen;
            if (textClosed)
            {
                var kind = _walk.TreasureSource?.Text is not null ? "TREASURE_SOURCE"
                    : _walk.RoomTreasure?.TextRequested == true ? "GROUND_TREASURE" : "CHEST";
                GD.Print($"LOGICAL_ROOM_{kind}_TEXT_CLOSED {_game} {room}");
                _activeItemText = null;
            }
        }
        textClosed |= TickEncounterText();
        var wasOpen = _walk.Chest?.IsOpen ?? false;
        var keys = _walk.DungeonItems.Keys.Count(_walk.Room.DungeonIndex);
        if (_replayPartOverlap)
            (buttons, items) = PartOverlapReplay.Input(_walk.Frame + 1);
        if (_replaySideContact || _replaySideSword)
            (buttons, items) = (SideContactReplay.Input(_walk.Frame + 1),
                _replaySideSword && _walk.Frame + 1 == SideContactReplay.SwordTick ? ItemButtons.B : ItemButtons.None);
        ApplyRecordedInput(ref buttons, ref items);
        TickTorchRevealFixture();
        var previousShopStage = _walk.Shop?.Stage;
        var previousSeedStock = _walk.EmberSeeds;
        var hangingSeeds = _walk.TreeSeeds.Count(seed => seed.Phase == TreeSeedPhase.Hanging);
        textClosed |= TickShopChoice(ref buttons, ref items);
        textClosed |= TickRingCounterText(buttons, items);
        var wasSpinning = _walk.Sword.SpinningTick >= 0;
        var wasSwordReady = _walk.Sword.ChargedTick >= 0;
        _walk.Tick(buttons, items, textClosed);
        UpdateRoomPresentationFade();
        _gameplayAudio?.UpdateAudio();
        if (block is not null && _walk.MovingBlock is null && _walk.SwimSplashes.LastOrDefault() is { Frame: 0, Origin.X: not 0 } splash)
            GD.Print($"LOGICAL_ROOM_BLOCK_SPLASH {_game} {room} x={splash.Origin.X >> 8:x2} y={splash.Origin.Y >> 8:x2} frame={_walk.Frame}");
        if (!wasSwordReady && _walk.Sword.ChargedTick >= 0)
            GD.Print($"LOGICAL_ROOM_SWORD_CHARGED {_game} {room} frame={_walk.Frame}");
        if (wasSpinning != (_walk.Sword.SpinningTick >= 0))
            GD.Print($"LOGICAL_ROOM_SWORD_SPIN {_game} {room} active={!wasSpinning} frame={_walk.Frame}");
        if (_walk.SwordTerrainContact is { DuringSpin: true, Changed: true } spinCut)
            GD.Print($"LOGICAL_ROOM_SWORD_SPIN_CUT {_game} {room} tile={spinCut.Tile:x2} frame={_walk.Frame}");
        PublishTreasureSourceText();
        if (panoramaWasOpen != (_walk.PanoramaFrame is not null))
            GD.Print($"LOGICAL_ROOM_PRESENTATION {_game} {_walk.Room.Address} {(panoramaWasOpen ? "closed" : "opened")}");
        if (performanceTextWasOpen != (_walk.PresentationText is not null))
            GD.Print($"LOGICAL_ROOM_PERFORMANCE_TEXT {_game} {_walk.Room.Address} {(performanceTextWasOpen ? "closed" : "opened")} text={_walk.PresentationTextId:x4}");
        if (followingBefore != (_walk.RoomFollower?.Following == true))
            GD.Print($"LOGICAL_ROOM_FOLLOWER {_game} {_walk.Room.Address} {(followingBefore ? "released" : "joined")}");
        if (priorPushPhase != _walk.ScenePushBody?.Phase)
            GD.Print($"LOGICAL_ROOM_SCRIPTED_PUSH {_game} {_walk.Room.Address} {_walk.ScenePushBody?.Phase}");
        if (priorPushText != _walk.PushSceneTextId)
            GD.Print($"LOGICAL_ROOM_PUSH_TEXT {_game} {_walk.Room.Address} text={_walk.PushSceneTextId:x4}");
        ObserveReplayCompletion();
        if (mountWarpWasPending != _walk.MountedWarpActive)
            GD.Print($"LOGICAL_ROOM_MOUNTED_WARP {_game} {_walk.Room.Address} pending={_walk.MountedWarpActive} dest={_walk.Destination} frame={_walk.Frame}");
        if (depthWasPending != _walk.DepthTransition)
            GD.Print($"LOGICAL_ROOM_WATER_DEPTH {_game} {_walk.Room.Address} " +
                $"pending={_walk.DepthTransition} dest={_walk.Destination} frame={_walk.Frame}");
        if (oldStroke != _walk.FlipperStrokePhase)
            GD.Print($"LOGICAL_ROOM_SWIM_STROKE {_game} {_walk.Room.Address} phase={_walk.FlipperStrokePhase} " +
                $"frame={_walk.Frame} speed={_walk.FlipperSpeed} x={_walk.Position.X:x4} y={_walk.Position.Y:x4}");
        if (wasSubmerged != _walk.Submerged)
            GD.Print($"LOGICAL_ROOM_DIVE {_game} {_walk.Room.Address} submerged={_walk.Submerged} " +
                $"frame={_walk.Frame} x={_walk.Position.X:x4} y={_walk.Position.Y:x4} contact={_walk.Vitality.CanBeHit}");
        ObserveShop(previousShopStage);
        if (!wasChoosingGasha && _walk.GashaPrompt?.IsChoosing == true)
            GD.Print($"LOGICAL_ROOM_GASHA_CHOICE {_game} {room} frame={_walk.Frame}");
        if (_walk.Inventory.GashaSeeds < priorGashaSeeds)
            GD.Print($"LOGICAL_ROOM_GASHA_PLANTED {_game} {room} seeds={_walk.Inventory.GashaSeeds} frame={_walk.Frame}");
        if (!owlWasOpen && _walk.OwlTextLine is ushort owlLine)
            GD.Print($"LOGICAL_ROOM_OWL_OPEN {_game} {room} line={owlLine:x4} seeds={_walk.MysterySeeds}");
        else if (!owlAwaitedInput && _walk.OwlText?.AwaitsInput == true)
            GD.Print($"LOGICAL_ROOM_OWL_WAITING {_game} {room}");
        if (!signWasOpen && _walk.SignTextLine is ushort signLine)
            GD.Print($"LOGICAL_ROOM_SIGN_OPEN {_game} {room} line={signLine:x4} x={_walk.Position.X:x4} y={_walk.Position.Y:x4}");
        else if (!signAwaitedInput && _walk.SignText?.AwaitsInput == true)
            GD.Print($"LOGICAL_ROOM_SIGN_WAITING {_game} {room}");
        else if (signWasOpen && _walk.SignText is null)
            GD.Print($"LOGICAL_ROOM_SIGN_CLOSED {_game} {room}");
        ObserveSeedTree(previousSeedStock, hangingSeeds);
        ObserveOctorokStones();
        ObserveBladeTraps();
        ObserveBeetles();
        ObservePolsVoice();
        ObserveWoodenShield();
        AdmitEncounterText();
        ObservePegasus(oldPegasus);
        ObserveLava(lavaPhase);
        ObserveBoomerang(boomerangState);
        ObserveMinecart(cartPhase);
        ObserveCompanion(companionPhase, companionWet);
        if (crystalBits != _walk.CrystalSwitchBits)
            GD.Print($"LOGICAL_ROOM_CRYSTAL_SWITCH {_game} {_walk.Room.Address} bits={_walk.CrystalSwitchBits:x2} frame={_walk.Frame}");
        if (!aimingSeed && _walk.AimingRangedSeed)
            GD.Print($"LOGICAL_ROOM_RANGED_SEED_AIM {_game} {room}");
        if (rangedSeed is null && _walk.RangedSeed is { } fired)
            GD.Print($"LOGICAL_ROOM_RANGED_SEED_FIRE {_game} {room} angle={fired.Angle:x2} frame={_walk.Frame} seeds={_walk.EmberSeeds}");
        if (_walk.Room.Address == room && _walk.LitTorchCount > litTorches && _walk.RangedSeed is not null && rangedSeed is not null)
            GD.Print($"LOGICAL_ROOM_RANGED_SEED_TORCH {_game} {room} lit={_walk.LitTorchCount} frame={_walk.Frame}");
        if (_walk.Room.Address == room && _walk.LitTorchCount > litTorches)
            GD.Print($"LOGICAL_ROOM_EMBER_TORCH {_game} {room} lit={_walk.LitTorchCount} seeds={_walk.EmberSeeds}");
        if (!spinnerWasTurning && _walk.DungeonSpinners.Any(actor => actor.Pose >= 4))
            GD.Print($"LOGICAL_ROOM_SPINNER_TURN {_game} {_walk.Room.Address}");
        if (spinnerWasActive && _walk.Room.Address == room && !_walk.DungeonSpinners.Any(actor => actor.State >= 2))
            GD.Print($"LOGICAL_ROOM_SPINNER_EXIT {_game} {room} x={_walk.Position.X:x4} y={_walk.Position.Y:x4}");
        if (!switchWasBroken && _walk.SwitchBroken)
            GD.Print($"LOGICAL_ROOM_BREAKABLE_SWITCH {_game} {_walk.Room.Address} tile={_walk.BreakableSwitch?.Tile:x2}");
        if (switchBox != _walk.SwitchText && _walk.SwitchText is not null)
            GD.Print($"LOGICAL_ROOM_SWITCH_TEXT {_game} {_walk.Room.Address}");
        if (!bossDoorWasOpen && _walk.KeyDoors?.BossDoorPassable == true)
            GD.Print($"LOGICAL_ROOM_BOSS_DOOR_OPEN {_game} {_walk.Room.Address} keyHeld={_walk.DungeonItems.HasBossKey(_walk.Room.DungeonIndex)}");
        if (!keyHintWasOpen && _walk.KeyDoorHint is not null)
            GD.Print($"LOGICAL_ROOM_KEY_DOOR_HINT {_game} {_walk.Room.Address}");
        if (!titleWasOpen && _walk.DungeonTitleBox is not null)
            GD.Print($"LOGICAL_ROOM_DUNGEON_TITLE {_walk.Room.Address} x={_walk.Position.X:x4} y={_walk.Position.Y:x4}");
        else if (titleWasOpen && _walk.DungeonTitleBox is null)
            GD.Print($"LOGICAL_ROOM_DUNGEON_TITLE_CLOSED {_walk.Room.Address}");
        TickRoomSprite();
        if (!heldBomb && _walk.Bomb?.Held == true)
            GD.Print($"LOGICAL_ROOM_BOMB_HELD {_game} {room} stock={_walk.BombStock}");
        if (heldBomb && _walk.Bomb is { Held: false, Stage: OracleBombStage.Airborne })
            GD.Print($"LOGICAL_ROOM_BOMB_DROPPED {_game} {room}");
        if (oldBombStage != OracleBombStage.Burst && _walk.Bomb?.Stage == OracleBombStage.Burst)
            GD.Print($"LOGICAL_ROOM_BOMB_BURST {_game} {room}");
        if (_walk.Room.Address == room && _walk.Bomb?.Stage == OracleBombStage.Burst && _walk.ChangedTiles.Count > beforeBombTiles)
            GD.Print($"LOGICAL_ROOM_BOMB_TERRAIN {_game} {room} count={_walk.ChangedTiles.Count}");
        if (!wasDigging && _walk.ShovelDirt is { } dig)
            GD.Print($"LOGICAL_ROOM_SHOVEL_DIG {_game} {_walk.Room.Address} tile={(dig.Y & 0xf0) | dig.X >> 4:x2}");
        if (!jumping && _walk.FeatherFrame is not null)
            GD.Print($"LOGICAL_ROOM_FEATHER_JUMP {_game} {room} x={_walk.Position.X:x4} y={_walk.Position.Y:x4}");
        if (jumping && _walk.FeatherFrame is null)
            GD.Print($"LOGICAL_ROOM_FEATHER_LAND {_game} {room} x={_walk.Position.X:x4} y={_walk.Position.Y:x4}");
        if (oldSwimming != _walk.Swimming)
            GD.Print($"LOGICAL_ROOM_FLIPPERS {_game} {room} stage={_walk.Swimming} x={_walk.Position.X:x4} y={_walk.Position.Y:x4}");
        if (oldBracelet != _walk.BraceletStage)
            GD.Print($"LOGICAL_ROOM_BRACELET_STAGE {_walk.Room.Address} stage={_walk.BraceletStage} tile={_walk.HeldBraceletMetatile:x2}");
        if (!hadBraceletDebris && _walk.StoneDebris is not null)
            GD.Print($"LOGICAL_ROOM_BRACELET_IMPACT {_walk.Room.Address} tile={_walk.ThrownBraceletMetatile:x2}");
        if (_replayPartOverlap && _walk.Enemies?.Arrows.FirstOrDefault() is { } flyingArrow &&
            _walk.GroundDrops.FirstOrDefault(drop => drop.Visible) is { } activeDrop)
        {
            GD.Print($"LOGICAL_ROOM_SHARED_PARTS {_game} {_walk.Room.Address} arrow={flyingArrow.Slot} item={activeDrop.Slot} kind={activeDrop.Kind}");
            SetPhysicsProcess(false);
            QueueRedraw();
            return;
        }
        if (_pauseOnTektiteLeap && _walk.Enemies?.Tektites.FirstOrDefault(actor => actor.Z <= -0x0f00) is { } hopper)
        {
            GD.Print($"LOGICAL_ROOM_TEKTITE_LEAP {_game} {room} height={-(hopper.Z >> 8)}");
            SetPhysicsProcess(false);
            QueueRedraw();
            return;
        }
        if (_pauseOnFirstArrow && _walk.Enemies?.Arrows.FirstOrDefault() is { } arrow)
        {
            GD.Print($"LOGICAL_ROOM_ARROW_LIVE {_game} {_walk.Room.Address} x={arrow.Position.X:x4} y={arrow.Position.Y:x4} slot={arrow.Slot}");
            SetPhysicsProcess(false);
            QueueRedraw();
            return;
        }
        if (_walk.Room.Address == room && flags != _walk.RoomFlags)
            GD.Print($"LOGICAL_ROOM_SCRIPT_FLAGS {_game} {room} flags={_walk.RoomFlags:x2}");
        if (!puffWasVisible && _walk.RewardPuffs.Any())
            GD.Print($"LOGICAL_ROOM_REVEAL_PUFF {_game} {room}");
        if (room == _walk.Room.Address && !revealWasVisible && _walk.PersistentRevealVisible)
            GD.Print($"LOGICAL_ROOM_PERSISTENT_REVEAL {_game} {room}");
        if (room == _walk.Room.Address && !chestWasVisible && _walk.RoomScriptChestVisible)
            GD.Print($"LOGICAL_ROOM_SCRIPT_CHEST_VISIBLE {_game} {room} frame={_walk.Frame}");
        if (room == _walk.Room.Address && roomEnemyCount is > 0 && _walk.RoomEnemyCount == 0)
            GD.Print($"LOGICAL_ROOM_ENCOUNTER_CLEAR {_game} {room} frame={_walk.Frame}");
        if (room == _walk.Room.Address && !gatesWereOpen && _walk.EnemyGates?.AllPassable == true)
            GD.Print($"LOGICAL_ROOM_ENEMY_GATE_OPEN {_game} {room} frame={_walk.Frame}");
        if (_walk.FloorTriggerTarget == FloorBlockTriggerTarget.EnemyShutter && !gatesWereOpen && _walk.EnemyGates?.AllPassable == true)
            GD.Print($"LOGICAL_ROOM_BLOCK_GATE_OPEN {_game} {room}");
        if (room == _walk.Room.Address && !triggerGatesWereOpen && _walk.TriggerGates?.AllPassable == true)
            GD.Print($"LOGICAL_ROOM_TRIGGER_GATES_OPEN {_game} {room}");
        if (block is null && _walk.MovingBlock is { } sliding)
            GD.Print($"LOGICAL_ROOM_BLOCK_MOVING {_game} {room} tile={sliding.Source:x2}");
        if (block is not null && _walk.MovingBlock is null && room == _walk.Room.Address)
            GD.Print($"LOGICAL_ROOM_BLOCK_SETTLED {_game} {room}");
        if (!wasOpen && _walk.Chest is { IsOpen: true } opened && room == _walk.Room.Address)
            GD.Print($"LOGICAL_ROOM_CHEST_OPEN {_game} {room} treasure=${opened.Placement.Treasure:x2}");
        if (!textClosed && _activeItemText is null && _walk.RoomTreasure?.TextRequested == true &&
            _walk.HeartPieceAwardNumber is var ordinal && ordinal > 0 && ordinal <= _groundTreasureTexts.Length)
        {
            var groundBox = _groundTreasureTexts[ordinal - 1];
            _activeItemText = groundBox;
            groundBox.Open();
            GD.Print($"LOGICAL_ROOM_GROUND_TREASURE_TEXT {_game} {room} pieces={_walk.HeartPieces}");
        }
        if (!textClosed && _activeItemText is null && _walk.Chest is { TextRequested: true } chest &&
            _chestText.GetValueOrDefault(chest.Placement.TextId) is { } newBox)
        {
            _activeItemText = newBox;
            newBox.Open();
            var dungeon = _admit(room)!.Dungeon;
            GD.Print($"LOGICAL_ROOM_CHEST_TEXT {_game} {room} text=${chest.Placement.TextId:x4} " +
                $"map={_walk.DungeonItems.HasMap(dungeon)} compass={_walk.DungeonItems.HasCompass(dungeon)} " +
                $"bossKey={_walk.DungeonItems.HasBossKey(dungeon)} gashaSeeds={_walk.Inventory.GashaSeeds} mermaidSuit={_walk.HasMermaidSuit} plaque={_walk.HasQuestTreasure(QuestTreasure.MastersPlaque)}");
        }
        if (!latched && _walk.Enemies?.Gels?.Actors.Any(gel => gel.Phase == GelPhase.Attached) == true)
            GD.Print($"LOGICAL_ROOM_GEL_ATTACHED {_game} {room} health={_walk.Vitality.Health}");
        if (alive is int healthy && _walk.Enemies?.Keese is { } flock &&
            flock.Actors.Count(actor => actor.Health > 0) < healthy && room == _walk.Room.Address)
            GD.Print($"LOGICAL_ROOM_SWORD_HIT {_game} {room}");
        if (_walk.Enemies?.EnemyCount is int after && count is int before && after < before && room == _walk.Room.Address)
            GD.Print($"LOGICAL_ROOM_ENEMY_DEFEATED {_game} {room} count={after}");
        if (!ReferenceEquals(harvestText, _walk.GashaHarvestText) && _walk.GashaHarvestText is not null)
            GD.Print($"LOGICAL_ROOM_GASHA_HARVEST {_game} {_walk.Room.Address} " +
                (_walk.HoldingGashaRing ? $"ring={_walk.Rings.Rings[^1]:x2}" :
                    _walk.HeldGashaPrize is byte prize ? $"reward={prize} rupees={_walk.Rupees}" : "picked up"));
        if (harvesting && !_walk.ControlsLocked)
            GD.Print($"LOGICAL_ROOM_GASHA_HARVEST_COMPLETE {_game} {_walk.Room.Address}");
        if (!arrivalTextWasOpen && _walk.ArrivalText is not null)
            GD.Print($"LOGICAL_ROOM_ARRIVAL_TEXT {_game} {_walk.Room.Address} opened");
        if (!approachTextWasOpen && _walk.ApproachText is not null)
            GD.Print($"LOGICAL_ROOM_APPROACH_TEXT_OPEN {_game} {_walk.Room.Address}");
        if (approachTextWasOpen && _walk.ApproachText is null)
            GD.Print($"LOGICAL_ROOM_APPROACH_TEXT_CLOSED {_game} {_walk.Room.Address}");
        if (!npcTextWasOpen && _walk.NpcText is not null)
            GD.Print($"LOGICAL_ROOM_NPC_TEXT {_game} {_walk.Room.Address} opened text={_walk.NpcTextId:x4}");
        if (npcTextWasOpen && _walk.NpcText is null)
            GD.Print($"LOGICAL_ROOM_NPC_TEXT {_game} {_walk.Room.Address} closed");
        if (!sideTextWasOpen && _walk.SideViewReward?.Text.IsOpen == true)
            GD.Print($"LOGICAL_ROOM_SIDE_REWARD {_game} {_walk.Room.Address} rupees={_walk.Rupees}");
        if (!wasEnteringSideView && _walk.EnteringSideView)
            GD.Print($"LOGICAL_ROOM_STAIRS_DESCENT {_game} {room}");
        if (!enteringDoorway && _walk.DoorwayActive)
            GD.Print($"LOGICAL_ROOM_DOORWAY {_game} {room} to {_walk.Destination}");
        if (enteringDoorway && !_walk.DoorwayActive)
            GD.Print($"LOGICAL_ROOM_DOORWAY_OK {_game} {_walk.Room.Address} x={_walk.Position.X:x4} y={_walk.Position.Y:x4}");
        if (room == _walk.Room.Address && _walk.DungeonItems.Keys.Count(_walk.Room.DungeonIndex) < keys)
            GD.Print($"LOGICAL_ROOM_KEY_SPENT {_game} {room}");
        if (!alreadyScrolling && _walk.Scrolling is { } direction)
        {
            GD.Print($"LOGICAL_ROOM_SCROLL {_game} {room} → {_walk.Destination} {direction}");
            if (_walk.Destination is { } to && _admit(to) is { } target &&
                _walk.DestinationTileChanges is { Count: > 0 } changes)
                _scrollBackground = RenderBackground(target, changes);
        }
        if (room != _walk.Room.Address)
        {
            _scrollBackground = null;
            GD.Print($"LOGICAL_ROOM_ARRIVED {_game} {_walk.Room.Address} x={_walk.Position.X:x4} y={_walk.Position.Y:x4}");
            if (alreadyScrolling && _walk.LargeScrollFrame is { IsComplete: true } landing)
                _camera = landing.Camera;
            else if ((enteringDoorway || wasSideView != _walk.InSideView) && _admit(_walk.Room.Address) is { } entered)
                _camera = RoomCamera.CenterAt(_walk.Position, entered.Background.GetWidth(), entered.Background.GetHeight());
        }
        if (_walk.TileRevision != _tileRevision || room != _walk.Room.Address || _drawnStagePaletteFrame != _walk.StagePaletteFrame)
        {
            var tileWrites = _walk.TileRevision != _tileRevision;
            _tileRevision = _walk.TileRevision;
            _drawnStagePaletteFrame = _walk.StagePaletteFrame;
            _changedBackground = null;
            if ((_walk.ChangedTiles.Count != 0 || _drawnStagePaletteFrame >= 0) && _admit(_walk.Room.Address) is { } visual)
            {
                _changedBackground = RenderBackground(visual, _walk.ChangedTiles, _walk.ActiveStagePalette);
                if (tileWrites)
                    GD.Print($"LOGICAL_ROOM_SCRIPT_TILES {_game} {_walk.Room.Address} count={_walk.ChangedTiles.Count}");
            }
        }
        if (_walk.Pit is { } pit && pit.Phase != priorPit)
            GD.Print($"LOGICAL_ROOM_PIT {_game} {room} phase={pit.Phase} health={_walk.Vitality.Health}");
        if (_walk.Vitality.Health != health)
            GD.Print($"LOGICAL_ROOM_CONTACT {_game} health={_walk.Vitality.Health} recoil={_walk.Vitality.Knockback}");
        if (!_moved && _walk.Position != position)
        {
            _moved = true;
            GD.Print($"LOGICAL_ROOM_MOVE_OK {_game} {_walk.Room.Address} x={_walk.Position.X:x4} y={_walk.Position.Y:x4}");
        }
        var coasting = buttons == DPad.None && _walk.OnIce && _walk.Position != position;
        if (coasting && !_iceWasCoasting)
            GD.Print($"LOGICAL_ROOM_ICE_COAST {_game} {_walk.Room.Address} x={_walk.Position.X:x4} y={_walk.Position.Y:x4}");
        _iceWasCoasting = coasting;
        var beltCarrying = buttons == DPad.None && _walk.ConveyorMoved;
        if (beltCarrying && !_beltWasCarrying)
            GD.Print($"LOGICAL_ROOM_CONVEYOR_CARRY {_game} {_walk.Room.Address} x={_walk.Position.X:x4} y={_walk.Position.Y:x4}");
        _beltWasCarrying = beltCarrying;

        if (!_walk.InSideView && _walk.Pit?.Phase == PitPhase.Recovering)
            _pose.Reset(_walk.Facing);
        else
            _pose.Tick(_walk.PoseAngle, alreadyScrolling || _walk.Pit?.ControlsLocked == true, buttons, _walk.AdjacentWalls);
        _pose.SetFacing(_walk.Facing);
        if (_walk.Scrolling is null && _admit(_walk.Room.Address) is { } current)
            _camera = _camera.Follow(_walk.Position, current.Background.GetWidth(), current.Background.GetHeight());
        if (_replaySideContact && _walk.InSideView && _walk.Vitality.Health < health)
        {
            GD.Print($"LOGICAL_ROOM_SIDE_CONTACT_OK {_game} {_walk.Room.Address} frame={_walk.Frame} health={_walk.Vitality.Health}");
            SetPhysicsProcess(false);
        }
        if (_replaySideSword && _walk.InSideView && _walk.Enemies?.Keese?.Actors.Any(actor => actor.Defeat.Age == 0) == true)
        {
            GD.Print($"LOGICAL_ROOM_SIDE_SWORD_OK {_game} {_walk.Room.Address} frame={_walk.Frame} health={_walk.Vitality.Health}");
            SetPhysicsProcess(false);
        }
        QueueRedraw();
    }

    internal void SeedWaterFixture(byte tile) => _walk.SeedWaterFixture(tile, 0xfa, 0x10);

    internal void LoadRoomPuffArt(Stream source)
    {
        using var pack = new BinaryReader(source);
        if (!pack.ReadBytes(5).AsSpan().SequenceEqual("ORQA\x01"u8))
            throw new InvalidDataException("Invalid room puff artwork.");
        var key = pack.ReadBytes(6);
        if (key.Length != 6)
            throw new InvalidDataException("Missing room puff tileset.");
        var poses = new Texture2D[RoomRevealPuff.Duration];
        for (var index = 0; index < poses.Length; index++)
        {
            var size = RoomRevealPuff.Size;
            var pixels = pack.ReadBytes(size * size * 4);
            if (pixels.Length != size * size * 4)
                throw new InvalidDataException("Truncated room puff pose.");
            poses[index] = Texture(pixels, size);
        }
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected room puff artwork data.");
        _roomPuffArt[Convert.ToHexString(key).ToLowerInvariant()] = poses;
    }

    internal void LoadMovingMetatileArt(Stream source)
    {
        const int size = 24;
        using var pack = new BinaryReader(source);
        if (!pack.ReadBytes(5).AsSpan().SequenceEqual("ORQA\x01"u8))
            throw new InvalidDataException("Invalid moving metatile artwork.");
        var tile = pack.ReadByte();
        var key = pack.ReadBytes(6);
        var pixels = pack.ReadBytes(size * size * 4);
        if (key.Length != 6 || pixels.Length != size * size * 4 || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid moving metatile artwork size.");
        _movingMetatileArt[(Convert.ToHexString(key).ToLowerInvariant(), tile)] = Texture(pixels, size);
    }

    private (Texture2D Art, Vector2 Anchor) BlockTexture(LogicalRoomVisual visual, MovingFloorBlock block)
    {
        var tile = block.Metatile ?? visual.Layout.TileAt(block.Source & 15, block.Source >> 4);
        if (_movingMetatileArt.GetValueOrDefault((TilesetAtlas.Key(visual.Ground.Tileset), tile)) is { } native)
            return (native, native.GetSize() / 2);
        if (tile is >= 0x18 and <= 0x1c && _movingBlockArt is { } art && TilesetAtlas.Key(visual.Ground.Tileset) == _blockArtTileset)
            return (art, art.GetSize() / 2);
        var key = (visual.Atlas, tile);
        if (!_blockMetatiles.TryGetValue(key, out var texture))
        {
            using var image = Image.CreateFromData(16, 16, false, Image.Format.Rgb8, visual.Atlas.RenderMetatileRgb(tile));
            _blockMetatiles.Add(key, texture = ImageTexture.CreateFromImage(image));
        }
        return (texture, new Vector2(8, 6));
    }

    private int _drawnStagePaletteFrame = -1;

    private static Texture2D RenderBackground(LogicalRoomVisual visual, IReadOnlyDictionary<int, byte> changes, ReadOnlySpan<byte> palette = default)
    {
        var pixels = visual.Atlas.RenderRgb(visual.Layout, changes, palette);
        visual.VramPatch?.ApplyRgb(pixels, visual.Layout.Width * 16, visual.Layout.Height * 16, changes, palette);
        using var image = Image.CreateFromData(visual.Layout.Width * 16, visual.Layout.Height * 16, false, Image.Format.Rgb8, pixels);
        return ImageTexture.CreateFromImage(image);
    }

    private Texture2D TextboxTexture(NativeTextbox text, int index)
    {
        if (!_itemTextImages.TryGetValue((text, index), out var texture))
        {
            using var image = Image.CreateFromData(NativeTextbox.Width, NativeTextbox.Height, false,
                Image.Format.Rgb8, text.RenderRgb(index).ToArray());
            _itemTextImages.Add((text, index), texture = ImageTexture.CreateFromImage(image));
        }
        return texture;
    }

    public override void _Draw()
    {
        if (_walk is null || DrawSaveMenu())
            return;
        // These menus are full handheld frames, not part of the room beneath the HUD.
        DrawSetTransform(MenuScreenOffset);
        var menuVisible = DrawDungeonMap() || DrawEquipment() || DrawRingMenu();
        DrawSetTransform(Vector2.Zero);
        if (menuVisible || _admit(_walk.Room.Address) is not { } current)
            return;
        var view = new Rect2(0, 0, RoomBackground.Width, RoomBackground.Height);
        var (shakeX, shakeY) = _walk.ScreenShakeOffset;
        var camera = new Vector2(_camera.X + shakeX, _camera.Y + shakeY);
        var sourceOrigin = Vector2.Zero;
        Vector2? targetOrigin = null;
        if (_walk.Scrolling is { } scroll && _walk.Destination is { } destination && _admit(destination) is { } target)
        {
            var width = current.Background.GetWidth();
            var height = current.Background.GetHeight();
            var offset = scroll switch
            {
                ScreenEdge.Up => new Vector2(0, -height),
                ScreenEdge.Right => new Vector2(width, 0),
                ScreenEdge.Down => new Vector2(0, height),
                ScreenEdge.Left => new Vector2(-width, 0),
                _ => Vector2.Zero,
            };
            if (_walk.LargeScrollFrame is { } large)
                camera = new(large.Camera.X, large.Camera.Y);
            else
            {
                sourceOrigin = new(-Math.Min(0, offset.X), -Math.Min(0, offset.Y));
                camera = new(_walk.ScrollFrame.CameraX, _walk.ScrollFrame.CameraY);
            }
            targetOrigin = sourceOrigin + offset;
            DrawClipped(_scrollBackground ?? target.Background, targetOrigin.Value - camera);
        }

        DrawClipped(_changedBackground ?? current.Background, sourceOrigin - camera);
        var drewUnderwaterSwimmer = DrawUnderwaterSwimmer(sourceOrigin - camera, DrawClipped);
        DrawGashaTreeShrink(current.Atlas, sourceOrigin - camera, DrawClipped);
        DrawRailDoor(current, sourceOrigin - camera, DrawClipped);
        if (_walk.Scrolling is null && _walk.Enemies?.Keese is { } flock)
            foreach (var actor in flock.Actors)
            {
                var pixel = new Vector2(actor.Position.X >> 8, actor.Position.Y >> 8) - camera;
                if (actor.Visible)
                {
                    var bat = _keesePoses[actor.Pose];
                    DrawClipped(bat, pixel - bat.GetSize() / 2);
                }
                else if (actor.Defeat.Frame is int frame && _smokePoses is { } smoke)
                {
                    var puff = smoke[frame, actor.Defeat.Palette(_walk.Frame - 1)];
                    DrawClipped(puff, pixel - puff.GetSize() / 2);
                }
            }

        if (_walk.Scrolling is null && _walk.Enemies?.Stalfos is { } group)
            foreach (var actor in group.Actors)
            {
                var pixel = new Vector2(actor.Position.X >> 8, actor.Position.Y >> 8) - camera;
                if (actor.Visible)
                {
                    var pose = _stalfosPoses[actor.Pose];
                    DrawClipped(pose, pixel - pose.GetSize() / 2);
                }
                else if (actor.Defeat.Frame is int frame && _smokePoses is { } smoke)
                {
                    var puff = smoke[frame, actor.Defeat.Palette(_walk.Frame - 1)];
                    DrawClipped(puff, pixel - puff.GetSize() / 2);
                }
            }

        if (_walk.Scrolling is null && _walk.Enemies is { } roomEnemies)
            foreach (var darknut in roomEnemies.Darknuts)
            {
                var pixel = sourceOrigin + new Vector2(darknut.Position.X >> 8, darknut.Position.Y >> 8) - camera;
                if (!darknut.Removed && _darknutPoses.TryGetValue(darknut.Subtype, out var variants))
                {
                    var posed = variants[darknut.Direction, darknut.Frame];
                    DrawClipped(posed, pixel - posed.GetSize() / 2);
                }
                else if (darknut.PuffFrame is int puffFrame && _smokePoses is { } smoke)
                {
                    var puff = smoke[puffFrame, darknut.PuffPalette(_walk.Frame - 1)];
                    DrawClipped(puff, pixel - puff.GetSize() / 2);
                }
            }

        if (_walk.Scrolling is null && _walk.Enemies is { } swordRoom)
            foreach (var actor in swordRoom.SwordMoblins)
            {
                var pixel = sourceOrigin + new Vector2(actor.Position.X >> 8, actor.Position.Y >> 8) - camera;
                if (actor.Visible && _swordMoblinPoses.TryGetValue(actor.Subtype, out var variants))
                {
                    var texture = variants[actor.Direction * 2 + actor.Frame];
                    DrawClipped(texture, pixel - texture.GetSize() / 2);
                }
                else if (actor.Defeat.Frame is { } frame && _smokePoses is { } smoke)
                {
                    var texture = smoke[frame, actor.Defeat.Palette(_walk.Frame - 1)];
                    DrawClipped(texture, pixel - texture.GetSize() / 2);
                }
            }

        if (_walk.Scrolling is null)
        {
            foreach (var archer in (_walk.Enemies?.Archers ?? []).Concat(_walk.EncounterArchers))
            {
                var pixel = sourceOrigin + new Vector2(archer.Position.X >> 8, archer.Position.Y >> 8) - camera;
                if (archer.Visible && _archerPoses.Length != 0)
                {
                    var texture = _archerPoses[archer.Facing * 2 + archer.Pose];
                    DrawClipped(texture, pixel - texture.GetSize() / 2);
                }
                else if (archer.Defeat.Frame is { } frame && _smokePoses is { } smoke)
                {
                    var texture = smoke[frame, archer.Defeat.Palette(_walk.Frame - 1)];
                    DrawClipped(texture, pixel - texture.GetSize() / 2);
                }
            }
            if (_arrowPoses.Length != 0)
                foreach (var arrow in (_walk.Enemies?.Arrows ?? []).Concat(_walk.EncounterArrows))
                {
                    var texture = _arrowPoses[arrow.Pose];
                    var pixel = sourceOrigin + new Vector2(arrow.Position.X >> 8, (arrow.Position.Y >> 8) + (arrow.Z >> 8)) - camera;
                    DrawClipped(texture, pixel - texture.GetSize() / 2);
                }
        }

        if (_walk.MovingBlock is { } block)
        {
            var point = new Vector2(block.Position.X >> 8, block.Position.Y >> 8);
            var (blockArt, anchor) = BlockTexture(current, block);
            DrawClipped(blockArt, sourceOrigin + point - camera - anchor);
        }
        var puffKey = TilesetAtlas.Key(current.Ground.Tileset);
        var puffArt = _roomPuffArt.GetValueOrDefault(puffKey) ?? (puffKey == _blockArtTileset ? _revealPuffPoses : []);
        if (puffArt.Length != 0)
            foreach (var puff in _walk.RewardPuffs)
            {
                var texture = puffArt[puff.Frame];
                DrawClipped(texture, sourceOrigin + new Vector2(puff.X, puff.Y) - camera - texture.GetSize() / 2);
            }
        if (_walk.SideViewReward is { } sideReward && _sideRewardArt is { } rewardArt)
            rewardArt.DrawReward(this, sideReward.Walk.Reward, view, camera);
        var grass = _walk.Room.Address.Group == 0 ? _seasonalGrassDebris ?? _grassDebris : _grassDebris;
        if (_walk.Scrolling is null && grass is { } debrisPoses)
            foreach (var debris in _walk.TileDebris)
                if (debris.Pose is { } pose)
                {
                    var texture = debrisPoses[pose];
                    var point = new Vector2(debris.Position.X >> 8, debris.Position.Y >> 8);
                    DrawClipped(texture, sourceOrigin + point - camera - texture.GetSize() / 2);
                }

        if (_walk.Scrolling is null)
            foreach (var drop in _walk.GroundDrops)
                if (drop.Visible && _itemDrops.TryGetValue(drop.Kind, out var item))
                {
                    var point = new Vector2(drop.Position.X >> 8, (drop.Position.Y >> 8) + (drop.Z >> 8));
                    DrawClipped(item, sourceOrigin + point - camera - item.GetSize() / 2);
                }

        DrawGels(aboveLink: false);
        DrawTektites(aboveLink: false);
        DrawMoldorms();
        DrawGroundOctoroks(sourceOrigin - camera, DrawClipped);
        DrawBladeTraps(sourceOrigin - camera, DrawClipped);
        DrawBeetles(sourceOrigin - camera, DrawClipped);
        DrawPolsVoice(sourceOrigin - camera, DrawClipped);
        DrawOwls(sourceOrigin - camera, DrawClipped);
        DrawSeedTree(sourceOrigin - camera, DrawClipped);
        DrawGashaNuts(sourceOrigin - camera, DrawClipped);
        DrawEmber(sourceOrigin - camera, DrawClipped);
        DrawGaleSeed(sourceOrigin - camera, DrawClipped);
        DrawBoomerang(sourceOrigin - camera, DrawClipped);
        DrawParkedMinecarts(sourceOrigin - camera, DrawClipped);
        DrawShovelDirt(sourceOrigin - camera, DrawClipped);
        DrawBomb(sourceOrigin - camera, DrawClipped, held: false);
        if (_walk.Scrolling is null && _spinnerPoses.Length != 0)
            foreach (var spinner in _walk.DungeonSpinners)
            {
                var spinnerArt = _spinnerPoses[spinner.Red ? 1 : 0][spinner.Pose];
                var center = spinner.Placement.Center;
                var point = sourceOrigin + new Vector2(center.X >> 8, center.Y >> 8) - camera;
                DrawClipped(spinnerArt, point - spinnerArt.GetSize() / 2);
            }
        if (_walk.Scrolling is null && _walk.BreakableSwitch is { } placed && _switchPoses.Length != 0)
        {
            var part = _switchPoses[_walk.SwitchBroken ? 1 : 0];
            var point = sourceOrigin + new Vector2(placed.Position.X >> 8, placed.Position.Y >> 8) - camera;
            DrawClipped(part, point - part.GetSize() / 2);
        }
        if (_roomSprite is { Animation.Pose: { } actorPose } ambient)
            DrawClipped(ambient.Poses[actorPose], sourceOrigin + ambient.Offset - camera);
        var stageActors = _walk.PresentationActors.ToArray();
        DrawNpcs(behindLink: true);
        if (!stageActors.Any(pose => pose.Actor.Anchor == StageActor.Follower))
            DrawFollower(true, sourceOrigin - camera, DrawClipped);
        DrawPushEpisodeProp(true, sourceOrigin - camera, DrawClipped);
        DrawStageActors(stageActors, true, sourceOrigin - camera, DrawClipped);
        DrawEncounterObserver(behindLink: true);
        if (_walk.OpeningEncounter is { } opening && _encounterVisuals.GetValueOrDefault(_walk.Room.Address) is { } scene)
        {
            if (opening.PatchPublished)
                DrawClipped(scene.Patch, sourceOrigin + new Vector2((opening.Recipe.Tile & 15) * 16,
                    (opening.Recipe.Tile >> 4) * 16) - camera);
            foreach (var actor in new[] { opening.Npc, opening.RightActor, opening.LeftActor, opening.Effect })
                if (actor.Pose is { } pose)
                {
                    var image = scene.Poses[pose];
                    var pixel = new Vector2(actor.Position.X >> 8, (actor.Position.Y >> 8) + (actor.Z >> 8));
                    DrawClipped(image, sourceOrigin + pixel - camera - image.GetSize() / 2);
                }
        }
        var holdingGroundTreasure = _walk.RoomTreasure?.TextRequested == true;
        var sprite = _walk.HeldGashaPrize is not null && _gashaHoldPose is not null ? _gashaHoldPose
            : holdingGroundTreasure && _groundTreasureArt is { } groundSprite ? groundSprite.Holding
            : _walk.Chest is { TextRequested: true, Placement.SpawnMode: 6 } && _holdPose is not null ? _holdPose
            : _walk.Sword.Active && _swordPoses is { } swords ? swords[_walk.Facing, _walk.Sword.Phase]
                : _link[_pose.Direction, _pose.Frame];
        var (x, y) = SmallRoomScroll.PixelPosition(_walk.Position, _walk.Scrolling);
        var position = new Vector2(x, _walk.LeavingSideView && y >= 0xf0 ? y - 256 : y);
        var toolPose = SwordSpinPose() ?? TreasureSourceHoldPose() ?? RingGiftPose() ?? LavaPose() ?? CompanionAirPose() ?? FeatherPose() ?? BraceletPose() ?? ShovelPose() ?? SwimPose() ?? WoodenShieldPose();
        var linkPosition = position + new Vector2(0, (_walk.GaleElevation ?? _walk.ActiveMinecart?.RiderElevation ?? _walk.Companion?.LinkElevation ?? _walk.FeatherElevation) >> 8);
        var drewMinecart = DrawRiddenMinecart(sourceOrigin + position - camera, DrawClipped);
        var drewCompanion = DrawCompanion(sourceOrigin - camera, DrawClipped);
        var drawOrdinaryLink = !drewCompanion && !drewMinecart && !drewUnderwaterSwimmer && !stageActors.Any(pose => pose.Actor.Anchor == StageActor.Player);
        if (drawOrdinaryLink && toolPose is not null)
            DrawClipped(toolPose, sourceOrigin + linkPosition - camera - toolPose.GetSize() / 2);
        else if (drawOrdinaryLink && !_walk.InSideView && _walk.Pit is { Phase: PitPhase.Falling } falling)
            DrawClipped(_pitPoses[falling.FallFrame], sourceOrigin + position - camera - sprite.GetSize() / 2);
        else if (drawOrdinaryLink && _walk.LavaPhase != LavaFallPhase.Hidden && (_walk.InSideView || _walk.Pit?.Phase != PitPhase.Hidden))
            DrawClipped(sprite, sourceOrigin + linkPosition - camera - sprite.GetSize() / 2);
        DrawSwimSplashes(sourceOrigin - camera, DrawClipped);
        DrawGashaHeldPrize(sourceOrigin - camera, DrawClipped);
        DrawShop(sourceOrigin - camera, position, DrawClipped);
        DrawRingCounter(sourceOrigin - camera, DrawClipped);
        DrawTreasureSource(sourceOrigin - camera, position, DrawClipped);
        DrawBraceletObjects(sourceOrigin - camera, position, toolPose is not null, DrawClipped);
        DrawPegasusStart(sourceOrigin - camera, DrawClipped);
        DrawBomb(sourceOrigin - camera, DrawClipped, held: true);
        DrawStageActors(stageActors, false, sourceOrigin - camera, DrawClipped);
        DrawNpcs(behindLink: false);
        if (!stageActors.Any(pose => pose.Actor.Anchor == StageActor.Follower))
            DrawFollower(false, sourceOrigin - camera, DrawClipped);
        DrawPushEpisodeProp(false, sourceOrigin - camera, DrawClipped);
        DrawSceneLightning(sourceOrigin - camera, DrawClipped);
        DrawEncounterObserver(behindLink: false);
        DrawGels(aboveLink: true);
        DrawTektites(aboveLink: true);
        if (_walk.Scrolling is null && _groundTreasureArt is { } treasureArt && _walk.RoomTreasure is { } groundTreasure)
        {
            if (holdingGroundTreasure)
                DrawClipped(treasureArt.Item, sourceOrigin + position + new Vector2(treasureArt.HeldX, treasureArt.HeldY)
                    - camera - treasureArt.Item.GetSize() / 2);
            else if (groundTreasure.Visible)
                DrawClipped(treasureArt.Item, sourceOrigin + new Vector2(groundTreasure.Position.X >> 8, groundTreasure.Position.Y >> 8)
                    - camera - treasureArt.Item.GetSize() / 2);
        }
        if (_walk.Scrolling is null && _walk.KeyDoors?.KeySprite is { } doorKey && _doorKeyPoses[doorKey.Boss ? 1 : 0] is { } icon)
        {
            var point = sourceOrigin + new Vector2(doorKey.Position.X >> 8, (doorKey.Position.Y >> 8) + doorKey.Height) - camera;
            DrawClipped(icon, point - icon.GetSize() / 2);
        }
        if (_walk.Chest is { DisplayPosition: { } held } chest &&
            _treasureArt.GetValueOrDefault(chest.Placement.Graphics) is { } art)
            DrawClipped(art, new Vector2(held.X >> 8, held.Y >> 8) - camera - art.GetSize() / 2);
        if (!DrawGashaChoice(_camera, DrawClipped) && (_walk.DungeonTitleBox ?? _walk.GashaHarvestText ?? _walk.GashaText ?? _walk.OwlText ?? _walk.SignText ?? _walk.KeyDoorHint ?? _walk.SwitchText ?? _activeEncounterText ?? _walk.PushSceneText ?? _walk.PresentationText ?? _walk.ArrivalText ?? _walk.ApproachText ?? _walk.NpcText ?? _activeItemText) is { ImageIndex: int index } text)
        {
            var texture = TextboxTexture(text, index);
            // The original chooses the opposite portion of the screen
            // from Link, then aligns the textbox to the background grid.
            if (text == _walk.NpcText)
            {
                var (left, top) = text.WorldPosition(_walk.Position, _camera);
                DrawClipped(texture, new Vector2(left, top));
            }
            else if (text == _walk.PushSceneText || text == _walk.PresentationText || text == _walk.ArrivalText || text == _walk.ApproachText || text == _walk.DungeonTitleBox)
                DrawClipped(texture, new Vector2(text.Left, text.Top));
            else
            {
                var fieldY = (_walk.Position.Y >> 8) - _camera.Y;
                var top = unchecked((byte)(fieldY - (text == _walk.SignText || text == _walk.OwlText ? 0 : 16))) < 0x48 ? 80 : 8;
                DrawClipped(texture, new Vector2(text.Left + GridOffset(_camera.X), top + GridOffset(_camera.Y)));
            }
        }
        if (_walk.SideViewReward is not null)
            _sideRewardArt?.DrawText(this);
        var whiteFade = Math.Max(Math.Max(_walk.DepthFade, _walk.GaleFade), _walk.MountedWarpFade);
        if (whiteFade > 0)
            DrawRect(view, new Color(1, 1, 1, Math.Min(whiteFade, 31) / 31f));
        var startupPresentation = DrawStartupPresentation();
        if (DrawRoomPresentation() || startupPresentation)
            return;
        DrawString(ThemeDB.FallbackFont, new Vector2(0, -8), $"{_game} {_walk.Room.Address} • shared room walk", fontSize: 12);
        var activeDarknut = _walk.Enemies?.Darknuts.FirstOrDefault(enemy => !enemy.Removed);
        var activeSwordMoblin = _walk.Enemies?.SwordMoblins.FirstOrDefault(enemy => enemy.Visible);
        var label = ShopControls() ?? SeedTreeControls() ?? (_walk.GashaPrompt?.IsChoosing == true ? "Left / Right: choose · Z: confirm"
            : _walk.GashaText?.IsOpen == true || _walk.GashaHarvestText?.IsOpen == true ? "Z / X: continue"
            : _walk.DungeonTitleBox is not null || _walk.OwlText is not null || _walk.SignText is not null || _walk.KeyDoorHint is not null || _walk.SwitchText is not null || _activeEncounterText is not null || _activeItemText is not null || _walk.NpcText is not null ? "Z / X: continue"
            : _iceWasCoasting ? "Ice • Sliding after release"
            : _beltWasCarrying ? "Conveyor • Moving without input"
            : _walk.Npcs.Count > 0 ? "Arrow keys / D-pad • Z: talk"
            : _walk.Enemies?.Gels?.Actors.Any(gel => gel.Phase == GelPhase.Attached) == true ? "Gel attached • Tap buttons to shake it off"
            : _walk.Enemies?.Gels is { } gels ? $"Gels: {gels.EnemyCount} • health {_walk.Vitality.Health}/{_walk.Vitality.MaxHealth}"
            : BraceletEquipped ? "Z: grab or throw • Pull back to lift"
            : _walk.LavaPhase == LavaFallPhase.Sinking ? "Lava • Sinking"
            : _walk.LavaPhase is LavaFallPhase.Recovering or LavaFallPhase.Hidden ? $"Lava • Health {_walk.Vitality.Health}/{_walk.Vitality.MaxHealth}"
            : _walk.Companion is { Phase: CompanionRidePhase.Riding } ? "Riding Dimitri • X: dismount on land"
            : _walk.Companion is not null ? "Arrow keys / D-pad • Walk up to Dimitri to mount"
            : _walk.ActiveMinecart is { Phase: MinecartPhase.Riding } ? "Riding minecart"
            : _walk.Minecarts.Count > 0 ? "Arrow keys / D-pad • Push against the cart to board"
            : _walk.Inventory.Level(InventoryItem.Boomerang) > 0 ? "Arrow keys / D-pad • X: throw boomerang"
            : _walk.Inventory.Level(InventoryItem.Shovel) > 0 ? "X: dig with the Shovel"
            : _walk.Inventory.Level(InventoryItem.Bomb) > 0 ? $"X: pick up or drop • {_walk.BombStock} bombs left"
            : _walk.Inventory.B == InventoryItem.Feather && _walk.Inventory.A == InventoryItem.SeedSatchel &&
                _walk.SelectedSatchelSeed == SatchelSeed.Pegasus
                ? (_walk.PegasusTime > 0 ? "Pegasus boost active • X: Roc's Feather" : "Z: Pegasus Seed • X: Roc's Feather")
            : _walk.Inventory.Level(InventoryItem.Feather) > 0 ? "Arrow keys / D-pad • X: Roc's Feather"
            : _walk.Underwater ? "Tap direction: swim • X: surface"
            : _walk.HasMermaidSuit && _walk.Swimming == FlipperStage.Swimming ? "Tap direction: swim • X: dive"
            : _walk.Submerged ? "Z: stroke • X: surface"
            : _walk.Swimming == FlipperStage.Swimming ? "Z: stroke • X: dive"
            : _walk.HasFlippers ? "Arrow keys / D-pad • Flippers equipped"
            : _swordShortcutOnA ? $"Arrow keys / D-pad • Z: sword • health {_walk.Vitality.Health}/{_walk.Vitality.MaxHealth}"
            : _swordPoses is not null ? $"Z: open chest · X: L1 sword • enemies {_walk.Enemies?.EnemyCount?.ToString() ?? "?"}"
            : _walk.Inventory.Level(_walk.RangedSeedLauncher) != 0
                ? (_game == Game.Ages ? $"Hold X to aim • Release to fire • {_walk.EmberSeeds} left" : $"X: Slingshot • {_walk.EmberSeeds} left")
            : _walk.SelectedSatchelSeed == SatchelSeed.Mystery ? $"X: Mystery Seed • {_walk.MysterySeeds} left"
            : _walk.SelectedSatchelSeed == SatchelSeed.Gale ? $"X: Gale Seed • {_walk.GaleSeeds} left"
            : _walk.Inventory.Level(InventoryItem.SeedSatchel) != 0 ? (_walk.SelectedSatchelSeed == SatchelSeed.Pegasus
                ? (_walk.PegasusTime > 0 ? $"Pegasus boost active • {_walk.PegasusSeeds} left" : $"X: Pegasus Seed • {_walk.PegasusSeeds} left")
                : $"X: Ember Seed • {_walk.EmberSeeds} left")
            : _walk.DungeonSpinners.Count != 0 ? "Arrow keys / D-pad • dungeon turnstile"
            : _walk.SideViewReward?.Text.IsOpen == true ? $"Z / X: continue • Rupees: {_walk.Rupees}"
            : _directSideReward ? $"Arrows: move • R: reload • Rupees: {_walk.Rupees}"
            : _walk.InSideView && _walk.SideViewReward is null ? $"Arrow keys / D-pad • Side-view • health {_walk.Vitality.Health}/{_walk.Vitality.MaxHealth}"
            : _walk.InSideView ? $"Arrow keys / D-pad • Side-view ladders • Rupees: {_walk.Rupees}"
            : _walk.Enemies?.Tektites is { Count: > 0 } hoppers && hoppers.Any(actor => actor.Visible)
                ? (hoppers.Any(actor => actor.Z < 0) ? "Tektite • airborne" : "Tektite • waiting to leap")
            : activeSwordMoblin is not null ? $"Sword Masked Moblin • health {_walk.Vitality.Health}/{_walk.Vitality.MaxHealth}"
            : activeDarknut is not null ? (activeDarknut.State is 9 or 10 ? "Darknut • pursuing Link" : "Darknut • patrolling")
            : _walk.TriggerGates?.AllPassable == true ? "Pressure switch pressed • Shutters open"
            : _walk.FloorTriggerTarget == FloorBlockTriggerTarget.RoomScript
                ? (_walk.PersistentRevealVisible ? "Stairs revealed" : "Push the block to reveal the stairs")
            : _walk.FloorTriggerTarget == FloorBlockTriggerTarget.EnemyShutter
                ? (_walk.EnemyGates?.AllPassable == true ? "Shutter open"
                    : _walk.Enemies?.EnemyCount is > 0 ? "Defeat the enemies before pushing the block" : "Push the block to open the shutter")
            : _walk.TriggerGates is not null ? "Find the pressure switch"
            : _walk.Chest is not null ? "Arrow keys / D-pad · Z: open chest"
            : _walk.KeyDoors?.HasBossDoor == true ? $"Arrow keys / D-pad • Boss Key: {(_walk.DungeonItems.HasBossKey(current.Dungeon) ? "held" : "missing")}"
            : _walk.KeyDoors is not null ? $"Arrow keys / D-pad • Small keys: {_walk.DungeonItems.Keys.Count(current.Dungeon)}"
            : _walk.Enemies?.EnemyCount is > 0 || _walk.Vitality.Health < _walk.Vitality.MaxHealth
                ? $"Arrow keys / D-pad • Health {_walk.Vitality.Health}/{_walk.Vitality.MaxHealth}"
                : "Arrow keys / D-pad • movement preview");
        DrawString(ThemeDB.FallbackFont, new Vector2(0, view.Size.Y + 15), label, fontSize: 10);
        if (_walk.Vitality.Health < _walk.Vitality.MaxHealth && !label.Contains("health", StringComparison.OrdinalIgnoreCase))
            DrawString(ThemeDB.FallbackFont, new Vector2(0, view.Size.Y + 28),
                $"Health {_walk.Vitality.Health}/{_walk.Vitality.MaxHealth}", fontSize: 10);

        void DrawMoldorms()
        {
            if (_walk.Scrolling is not null || _moldormPoses.Length == 0 || _walk.Enemies is not { } enemies)
                return;
            foreach (var actor in enemies.Moldorms)
            {
                if (actor.Visible)
                {
                    DrawPart(actor.TailPosition(1), _moldormPoses[9]);
                    DrawPart(actor.TailPosition(0), _moldormPoses[8]);
                    DrawPart(actor.Position, _moldormPoses[actor.Pose]);
                }
                else if (actor.Defeat.Frame is int frame && _smokePoses is { } smoke)
                    DrawPart(actor.Position, smoke[frame, actor.Defeat.Palette(_walk.Frame - 1)]);
            }

            void DrawPart(WalkingPosition at, Texture2D texture)
            {
                var point = sourceOrigin + new Vector2(at.X >> 8, at.Y >> 8) - camera;
                DrawClipped(texture, point - texture.GetSize() / 2);
            }
        }

        void DrawTektites(bool aboveLink)
        {
            if (_walk.Scrolling is not null || _tektitePoses.Length == 0 || _walk.Enemies is not { } enemies)
                return;
            foreach (var actor in enemies.Tektites)
            {
                var point = sourceOrigin + new Vector2(actor.Position.X >> 8, (actor.Position.Y >> 8) + (actor.Z >> 8)) - camera;
                if (actor.Visible && aboveLink == (actor.Z < 0))
                {
                    var texture = _tektitePoses[actor.Subtype * 2 + (actor.ExtendedPose ? 1 : 0)];
                    DrawClipped(texture, point - texture.GetSize() / 2);
                }
                else if (!aboveLink && actor.Defeat.Frame is int frame && _smokePoses is { } smoke)
                {
                    var puff = smoke[frame, actor.Defeat.Palette(_walk.Frame - 1)];
                    DrawClipped(puff, point - puff.GetSize() / 2);
                }
            }
        }

        void DrawGels(bool aboveLink)
        {
            if (_walk.Scrolling is not null || _gelPoses.Length == 0 || _walk.Enemies?.Gels is not { } group)
                return;
            foreach (var gel in group.Actors)
            {
                var pixel = new Vector2(gel.Position.X >> 8, (gel.Position.Y >> 8) + (gel.Z >> 8)) - camera;
                if (gel.Visible && aboveLink == gel.DrawAboveLink)
                {
                    var texture = _gelPoses[gel.Pose];
                    DrawClipped(texture, pixel - texture.GetSize() / 2);
                }
                else if (!aboveLink && gel.Defeat.Frame is int frame && _smokePoses is { } smoke)
                {
                    var puff = smoke[frame, gel.Defeat.Palette(_walk.Frame)];
                    DrawClipped(puff, pixel - puff.GetSize() / 2);
                }
            }
        }

        void DrawEncounterObserver(bool behindLink)
        {
            if (_walk.Scrolling is not null || _walk.OpeningEncounter is not null ||
                _walk.EncounterObserver is not { } observer || (observer.Position.Y <= _walk.Position.Y) != behindLink ||
                !_encounterVisuals.TryGetValue(_walk.Room.Address, out var art))
                return;
            var sprite = art.Observer[observer.Pose];
            var pixel = new Vector2(observer.Position.X >> 8, observer.Position.Y >> 8);
            DrawClipped(sprite, sourceOrigin + pixel - camera - sprite.GetSize() / 2);
        }

        void DrawNpcs(bool behindLink)
        {
            DrawCast(_walk.Npcs, sourceOrigin, _walk.NpcAge, incoming: false);
            if (targetOrigin is { } origin)
                DrawCast(_walk.IncomingNpcs, origin, 0, incoming: true);

            void DrawCast(IReadOnlyList<NpcDialogue> cast, Vector2 roomOrigin, int age, bool incoming)
            {
                var (_, linkY) = SmallRoomScroll.PixelPosition(_walk.Position, _walk.Scrolling);
                foreach (var npc in cast)
                {
                    var placement = npc.Placement;
                    if (!incoming && stageActors.Any(pose => pose.Actor.Anchor == (placement.X << 8 | placement.Y)))
                        continue;
                    if (placement.VisibleUpdates != 0 && age >= placement.VisibleUpdates ||
                        !_npcArt.TryGetValue(placement, out var art) ||
                        art.Idle.At(age - 2, incoming ? null : _walk.ArrivalCastCueAge(art.Idle.CastCue)) is not { } staged)
                        continue;
                    var movement = Math.Max(0, age - placement.MoveAfter);
                    var point = roomOrigin + new Vector2((npc.Position.X >> 8) + movement * placement.MoveX + staged.OffsetX,
                        (npc.Position.Y >> 8) + movement * placement.MoveY + staged.OffsetY);
                    if ((point.Y <= sourceOrigin.Y + linkY) != behindLink)
                        continue;
                    var sprite = npc.MotionAge is int motion && _npcCueWalkArt.TryGetValue(placement, out var walking)
                        ? walking.Sprites[walking.Idle.PoseAt(motion)]
                        : art.Sprites[staged.Index];
                    DrawClipped(sprite, point - camera - sprite.GetSize() / 2);
                }
            }
        }

        void DrawClipped(Texture2D texture, Vector2 at)
        {
            var clip = view.Intersection(new Rect2(at, texture.GetSize()));
            if (clip.HasArea())
                DrawTextureRectRegion(texture, clip, new Rect2(clip.Position - at, clip.Size));
        }
    }
}


namespace Oracles;

/// <summary>Binds Ages warps and time portals to the session's shared scroll and camera lifecycle.</summary>
public sealed class AgesRoomTransitionController : RoomTransitionController
{
    public const int TimeWarpInitializeFrames = 1;
    public const int TimeWarpDissolveFrames = 48;
    public const int TimeWarpDissolveBufferSteps = 6;
    public const int TimeWarpDissolveCommitBufferStep = 5;
    public const int TimeWarpSetupFrames = 2;
    public const int TimeWarpSourceEffectFrames = 120;
    public const int TimeWarpSourceTrailFrames = 60;
    public const int TimeWarpArrivalWaitFrames = 30;
    public const int TimeWarpArrivalEffectFrames = 16;
    public const int TimeWarpArrivalFlickerFrames = 30;

    private readonly TimePortalDatabase _timePortals;
    private readonly TimeWarpEffectDatabase _timeWarpEffects = new();
    private readonly TimeWarpLandingDatabase _timeWarpLanding = new();
    private readonly FairiesWoodsScramblerDatabase _fairiesWoodsScrambler = new();
    private CollapsingFloorDatabase? _collapsingFloorsSourceCache;
    private CollapsingFloorDatabase _collapsingFloors => _collapsingFloorsSourceCache ??= new(AssetRoot);
    private TimeWarpPhase _timeWarpPhase;
    private bool _timeWarp;
    private int _timeWarpPhaseFrame;
    private int _timeWarpPaletteVBlanks;
    private int _timeWarpGlobalFrame;
    private int _timeWarpDissolveStep = -1;
    private int _timeWarpDissolveBufferStep = -1;
    private int _timeWarpAppliedDissolveStep = -1;
    private double _timeWarpTickAccumulator;
    private bool TimeWarpCreatesPortal => _entities.RuntimeState.ReadField("wLinkTimeWarpTile") == 0;
    private byte _timeWarpDestinationFlags;
    private bool _timeWarpArrivalRejected;
    private OracleRoomData? _timeWarpSourceRoom;
    private bool _timeWarpSourcePositionOccupied;
    private TimeWarpEffect? _timeWarpEffect;
    private readonly Dictionary<CanvasItem, Material?> _dissolvedItems = new();
    private ShaderMaterial? _dissolveMaterial;

    private static readonly (int Even, int Odd)[] TimeWarpDissolveMasks =
    {
        (0xdd, 0xff), (0xdd, 0xbb), (0x55, 0xbb), (0x55, 0xaa),
        (0x11, 0xaa), (0x11, 0x88), (0x00, 0x88), (0x00, 0x00)
    };

    internal bool TimeWarpActive => _timeWarp && _warpActive;
    // func_03_7244 keeps the source special-object page intact until the
    // state2/cbb3_02 120-count handoff explicitly deletes $d000.
    internal bool NativeTimeWarpSourceLink => TimeWarpActive && _timeWarpPhase is
        TimeWarpPhase.TimeWarpInitialize or TimeWarpPhase.TimeWarpDissolve or
        TimeWarpPhase.TimeWarpSetup or TimeWarpPhase.TimeWarpSourceEffect;
    private protected override bool ExtendedSequenceActive => _timeWarp;
    private protected override bool RetainsDestinationLinkPosition => base.RetainsDestinationLinkPosition ||
        _timeWarp && _entities.RuntimeState.ReadField("wcddf") != 0;
    internal override bool PaletteFadeActive => base.PaletteFadeActive || TimeWarpActive && (_timeWarpPhase switch
    {
        TimeWarpPhase.TimeWarpInitialize => true,
        TimeWarpPhase.TimeWarpDissolve => TimeWarpInitializeFrames + _timeWarpPhaseFrame < FastPaletteFadeFrames,
        TimeWarpPhase.TimeWarpBlackFadeIn => _timeWarpPhaseFrame < FastPaletteFadeFrames,
        TimeWarpPhase.TimeWarpArrivalFadeIn => _timeWarpPhaseFrame + _timeWarpPaletteVBlanks < WarpFadeFrames,
        TimeWarpPhase.TimeWarpWhiteFadeOut or TimeWarpPhase.TimeWarpReturnFadeOut => _timeWarpPhaseFrame < WarpFadeFrames,
        _ => false
    });
    internal bool TimeWarpDestinationActive => TimeWarpActive && _timeWarpPhase is
        TimeWarpPhase.TimeWarpArrivalFadeIn or TimeWarpPhase.TimeWarpArrivalWait or
        TimeWarpPhase.TimeWarpArrivalEffect or TimeWarpPhase.TimeWarpArrivalFlicker or
        TimeWarpPhase.TimeWarpRejectedFlicker or TimeWarpPhase.TimeWarpRejectedEffect or
        TimeWarpPhase.TimeWarpRejectedWait or TimeWarpPhase.TimeWarpReturnFadeOut;
    // After cutscene03's load and the single cutscene00 destination
    // object visit, warpTransition6 runs inside ordinary cutscene01.
    internal bool NativeTimeWarpArrivalMotionOwner => TimeWarpDestinationActive &&
        _timeWarpPhase != TimeWarpPhase.TimeWarpReturnFadeOut;
    internal bool NativeOrdinaryTimeWarpArrivalPass => TimeWarpDestinationActive &&
        _timeWarpPhase != TimeWarpPhase.TimeWarpReturnFadeOut &&
        (_timeWarpPhase != TimeWarpPhase.TimeWarpArrivalFadeIn || _timeWarpPhaseFrame != 0);
    // warpTransition6's actual destination handler owns these clocks.
    // The full room load itself still leaves state00 until its first visit.
    internal (int Substate, int Counter)? NativeTimeWarpArrivalRegisters => !NativeOrdinaryTimeWarpArrivalPass
        ? null : _timeWarpPhase switch
        {
            TimeWarpPhase.TimeWarpArrivalFadeIn => (1, TimeWarpArrivalWaitFrames),
            TimeWarpPhase.TimeWarpArrivalWait => (1, TimeWarpArrivalWaitFrames - _timeWarpPhaseFrame),
            TimeWarpPhase.TimeWarpArrivalEffect => (_timeWarpArrivalRejected ? 4 : 2, TimeWarpArrivalEffectFrames - _timeWarpPhaseFrame),
            TimeWarpPhase.TimeWarpArrivalFlicker => (3, TimeWarpArrivalFlickerFrames - _timeWarpPhaseFrame),
            TimeWarpPhase.TimeWarpRejectedFlicker => (5, 0x78 - _timeWarpPhaseFrame),
            TimeWarpPhase.TimeWarpRejectedEffect => (6, 0x10 - _timeWarpPhaseFrame),
            TimeWarpPhase.TimeWarpRejectedWait => (7, 0x14 - _timeWarpPhaseFrame),
            _ => null
        };
    internal int TimeWarpPhaseFrame => _timeWarpPhaseFrame;
    internal int TimeWarpDissolveStep => _timeWarpDissolveStep;
    internal int TimeWarpDissolveBufferStep => _timeWarpDissolveBufferStep;
    internal int TimeWarpAppliedDissolveStep => _timeWarpAppliedDissolveStep;
    internal string TimeWarpPhaseName => _timeWarp ? _timeWarpPhase.ToString() : PhaseName;
    internal TimeWarpEffect? ActiveTimeWarpEffect => _timeWarpEffect;
    internal static (int Even, int Odd) TimeWarpDissolveMaskForValidation(int step) =>
        TimeWarpDissolveMasks[step];

    public AgesRoomTransitionController(
        RoomSession rooms, WarpDatabase warps, RoomView roomView, RoomLoadColumnRevealOverlay roomLoadReveal,
        Player player, Camera2D camera, ColorRect warpFade, Hud hud, DialogueBox dialogue,
        RoomEntityManager entities, DeathRespawnPointController deathRespawnPoints, OracleSoundEngine sound,
        TimePortalDatabase timePortals)
        : base(RequireAges(rooms),warps,roomView,roomLoadReveal,player,camera,warpFade,hud,dialogue,entities,deathRespawnPoints,sound)
    {
        _timePortals = timePortals;
        if (_timeWarpEffects.DissolveFrames != TimeWarpDissolveFrames ||
            _timeWarpEffects.SourceEffectFrames != TimeWarpSourceEffectFrames ||
            _timeWarpEffects.SourceTrailFrames != TimeWarpSourceTrailFrames ||
            _timeWarpEffects.ArrivalWaitFrames != TimeWarpArrivalWaitFrames ||
            _timeWarpEffects.ArrivalEffectFrames != TimeWarpArrivalEffectFrames ||
            _timeWarpEffects.ArrivalFlickerFrames != TimeWarpArrivalFlickerFrames)
        {
            throw new InvalidOperationException(
                "Imported CUTSCENE_TIMEWARP timing disagrees with the runtime state machine.");
        }
    }

    private static RoomSession RequireAges(RoomSession rooms) => rooms.SaveData.Game == OracleGame.Ages ? rooms :
        throw new ArgumentException("Ages transition sequences require Ages room content.",nameof(rooms));
    internal bool RequestDeepWaterDive(Player player, int packedPosition)
        => RequestUnderwaterTravel(player, packedPosition, surface: false);

    internal bool RequestUnderwaterSurface(Player player, ActiveTerrainInfo terrain)
    {
        if (UnderwaterTravelDisabled() ||
            (_rooms.CurrentRoom.TilesetFlags & (int)TilesetFlags.Underwater) == 0 ||
            terrain.Terrain.Type == TerrainType.Whirlpool)
            return false;
        if (terrain.Terrain.Type == TerrainType.WarpHole)
            return RequestUnderwaterTravel(player, terrain.PackedPosition, surface: false);
        if (!UnderwaterSurfacingDatabase.Shared.CanSurface(
            _rooms.ActiveGroup, _rooms.CurrentRoom.Id, _rooms.CurrentRoom.TilesetFlags,
            terrain.PackedPosition, _rooms.SaveData.HasGlobalFlag(AgesGlobalFlag.WaterPollutionFixed),
            _rooms.CurrentDungeonIndex, _rooms.SaveData.ReadField("wJabuWaterLevel")))
            return false;
        return RequestUnderwaterTravel(player, terrain.PackedPosition, surface: true);
    }

    private bool UnderwaterTravelDisabled() =>
        IsTransitioning || AllScreenTransitionsDisabledSource() || ScreenTransitionsDisabledSource() ||
        _entities.RuntimeState.ReadField("wDisableScreenTransitions") != 0;

    private bool RequestUnderwaterTravel(Player player, int packedPosition, bool surface)
    {
        // link.s:checkForUnderwaterTransition@levelDown writes a direct
        // warp before the rest of this object pass. cutscene01 consumes it
        // after func_60e9, rather than advancing a fade inside Link's update.
        if (UnderwaterTravelDisabled()) return false;
        int group = _rooms.ActiveGroup, room = _rooms.CurrentRoom.Id;
        int destinationGroup = (group + (surface ? -2 : 2)) & 7;
        int destinationRoom = room;
        if ((_rooms.CurrentRoom.TilesetFlags & (int)TilesetFlags.Dungeon) != 0)
        {
            destinationGroup = group;
            destinationRoom = surface
                ? _rooms.DungeonMaps.DungeonStairDestination(_rooms.CurrentDungeonIndex, room, floorDelta: 1).Room
                : _rooms.DungeonMaps.DungeonHoleDestination(_rooms.CurrentDungeonIndex, room).Room;
        }
        if (!_rooms.HasRoom(destinationGroup, destinationRoom))
            throw new NotSupportedException($"checkForUnderwaterTransition {(surface ? "@dungeon" : "@levelDown")}: room {group:x1}:{room:x2} " +
                $"position ${packedPosition:x2} has unavailable destination {destinationGroup:x1}:{destinationRoom:x2}.");
        RequestNativeFadeOutWarp(new(group, room, packedPosition, 0, WarpSourceTransition.FadeOut,
            destinationGroup, destinationRoom, packedPosition, 0, WarpDestinationTransition.Basic, DirectFadeOut: true),
            linkHandlerRequest: true);
        return true;
    }

    internal override bool TryGetScreenTransitionDestination(
        Vector2I direction,
        out int targetId)
    {
        if (EyePuzzleDatabase.For(AssetRoot).TryResolve(_entities.RuntimeState, _rooms.ActiveGroup,
                _rooms.CurrentRoom.Id, direction, out targetId)) return true;
        if (_rooms.ActiveGroup == 0 &&
            !_rooms.SaveData.HasGlobalFlag(
                AgesGlobalFlag.ForestUnscrambled) &&
            _fairiesWoodsScrambler.TryResolve(
                _rooms.CurrentRoom.Id, direction, out targetId))
        {
            return true;
        }
        return base.TryGetScreenTransitionDestination(direction,out targetId);
    }
    private protected override void CommitScreenTransition(Vector2I direction) =>
        EyePuzzleDatabase.For(AssetRoot).CommitTransition(_entities.RuntimeState,_rooms.ActiveGroup,_rooms.CurrentRoom.Id,direction);
    private protected override bool TryGetSpecialHoleWarp(int packedPosition, out Warp warp) =>
        _collapsingFloors.TryGetHoleWarp(_rooms.ActiveGroup,_rooms.CurrentRoom.Id,packedPosition,out warp);
    private protected override bool TryResolveTileWarp(OracleRoomData room, int position, byte tile, out Warp warp, out bool staircaseCue)
    {
        staircaseCue = false;
        if (_entities.RuntimeState.ReadField("wDisableWarps") != 0 && _warps.IsWarpTile(room.ActiveCollisions,tile))
        {
            warp = new(_rooms.ActiveGroup,room.Id,position,0,WarpSourceTransition.FadeOut,
                _rooms.ActiveGroup,room.Id,position,0,WarpDestinationTransition.Basic);
            return true;
        }
        if (base.TryResolveTileWarp(room,position,tile,out warp,out staircaseCue)) return true;
        staircaseCue = TryGetDungeonStairFallback(position,tile,out warp);
        return staircaseCue;
    }
    private bool TryGetDungeonStairFallback(
        int packedPosition,
        byte tile,
        out Warp warp)
    {
        int dungeon = _rooms.CurrentDungeonIndex;
        if (dungeon < 0 ||
            !_warps.IsWarpTile(_rooms.CurrentRoom.ActiveCollisions, tile))
        {
            warp = default;
            return false;
        }

        int floorDelta = (tile & 0x01) == 0 ? 1 : -1;
        DungeonCell destination = _rooms.DungeonMaps.DungeonStairDestination(
            dungeon,
            _rooms.CurrentRoom.Id,
            floorDelta);
        warp = new Warp(
            _rooms.ActiveGroup,
            _rooms.CurrentRoom.Id,
            packedPosition,
            EdgeMask: 0,
            SourceTransition: WarpSourceTransition.FadeOut,
            DestinationGroup: _rooms.ActiveGroup,
            DestinationRoom: destination.Room,
            DestinationPosition: packedPosition,
            DestinationParameter: 0,
            DestinationTransition: WarpDestinationTransition.Basic,
            DirectFadeOut: true);
        return true;
    }
    public void ApplyTimePortalWarp(Player player, Vector2 portalPosition)
    {
        BeginTimePortalWarp(
            player,
            portalPosition,
            createDestinationPortal: false,
            clearExistingPortal: false);
    }

    internal void ApplyTimePortalWarp(Player player, TimePortal portal)
    {
        RequireActive();
        BeginTimePortalWarp(
            player,
            portal.Position,
            createDestinationPortal: false,
            clearExistingPortal: portal.Temporary);
    }

    internal void ApplyHarpTimeWarp(Player player, Vector2 playerPosition)
    {
        BeginTimePortalWarp(
            player,
            playerPosition,
            createDestinationPortal: true,
            clearExistingPortal: false);
    }

    private void BeginTimePortalWarp(
        Player player,
        Vector2 portalPosition,
        bool createDestinationPortal,
        bool clearExistingPortal)
    {
        RequireActive();
        int destinationGroup = _rooms.ActiveGroup ^ 0x01;
        if (_warpActive || _rooms.ActiveGroup is not (0 or 1) ||
            !_rooms.HasRoom(destinationGroup, _rooms.CurrentRoom.Id))
            return;

        if (clearExistingPortal)
            _rooms.SaveData.ClearTimePortalLocation();
        var memory = _entities.RuntimeState;
        // CUTSCENE_TIMEWARP state3 reads wActiveTilePos, not Link's center.
        // Harp retains the terrain publication from Link's update; portal
        // contact instead publishes the interaction's own tile (timeportal.s).
        int position = createDestinationPortal ? memory.ReadField("wActiveTilePos") :
            _rooms.CurrentRoom.GetPackedPosition(portalPosition);
        if (!createDestinationPortal)
        {
            memory.SetField("wActiveTilePos", (byte)position);
            memory.SetField("wActiveTileIndex", _rooms.CurrentRoom.ReadNativeLayoutByte((byte)position, memory));
        }
        _timeWarpSourceRoom = _rooms.CurrentRoom;
        _timeWarpSourcePositionOccupied = _entities.TimeWarpPositionOccupied(_timeWarpLanding, position);
        _pendingWarp = new Warp(
            _rooms.ActiveGroup, _rooms.CurrentRoom.Id, position, 0, 0,
            destinationGroup, _rooms.CurrentRoom.Id, position, 0, WarpDestinationTransition.TimeWarp);
        _timeWarp = true;
        _suppressDestinationMusic = false;
        _warpActive = true;
        _timeWarpPhase = TimeWarpPhase.TimeWarpInitialize;
        _warpFrame = 0.0f;
        _timeWarpPhaseFrame = 0;
        _timeWarpTickAccumulator = 0.0;
        _timeWarpGlobalFrame = _entities.FrameCounter;
        _timeWarpDissolveStep = -1;
        _timeWarpDissolveBufferStep = -1;
        _timeWarpAppliedDissolveStep = -1;
        // harpFluteParent.s and interactionBeginTimewarp publish their
        // actual object/collision masks on the request update, before the
        // main thread selects cutscene1b. The US Harp instruction is $6d.
        byte disabled = createDestinationPortal ? (byte)0x6d : (byte)0x81;
        memory.SetField("wDisabledObjects", disabled);
        memory.SetField("wDisableLinkCollisionsAndMenu", disabled);
        memory.SetField("wLinkTimeWarpTile",
            createDestinationPortal ? (byte)0 : (byte)(position + 1));
        memory.SetField("wcde0",
            createDestinationPortal ? disabled : (byte)(position + 1));
        _timeWarpArrivalRejected = false;
        _destinationWalk = false;
        _dialogue.Close();
        // interactionBeginTimewarp copies the portal's position into w1Link,
        // forces DIR_DOWN, and calls restartSound before CUTSCENE_TIMEWARP is
        // serviced on the next update.
        if (createDestinationPortal)
        {
            // harpFluteParent.s calls clearAllItemsAndPutLinkOnGround. A
            // portal contact instead retains the existing animation/items.
            player.ClearNativeItemParents();
            player.DropHeldItemsForScript();
            _entities.ClearPhysicalPlayerItems();
        }
        player.BeginTimeWarpTransition(portalPosition, portalContact: !createDestinationPortal);
        _sound.RestartSound();
        _roomView.SetBackgroundFade(Colors.Black, 0.0f);
        ClearRoomLoadColumnReveal();
        SetFade(0.0f);
    }

    /// <inheritdoc/>
    public override void UpdateWarp(double delta)
    {
        if (!_warpActive) return;
        if (TransitionObjectPassSuspended)
        {
            ResumeTransitionObjectPass();
            return;
        }
        if (_timeWarp)
        {
            _timeWarpTickAccumulator += delta * FixedUpdateClock.UpdatesPerSecond;
            if (_timeWarpTickAccumulator + 0.000001 >= 1.0)
            {
                _timeWarpTickAccumulator -= 1.0;
                AdvanceTimeWarpFrame();
                // this cutscene rewrites one graphics buffer per vblank. A
                // render/driver hitch (notably the first shader compilation)
                // must slow the sequence instead of consuming several masks
                // before another frame can be drawn.
                _timeWarpTickAccumulator = Math.Min(
                    _timeWarpTickAccumulator, 0.999999);
            }
            return;
        }

        base.UpdateWarp(delta);
    }
    private void AdvanceTimeWarpFrame()
    {
        bool destinationUpdate = TimeWarpDestinationActive;
        var sourceGroup = _rooms.ActiveGroup;
        bool enemiesDisabled = _timeWarpPhase is TimeWarpPhase.TimeWarpInitialize or
            TimeWarpPhase.TimeWarpReturnFadeOut ||
            _timeWarpPhase == TimeWarpPhase.TimeWarpArrivalFadeIn && PaletteFadeActive ||
            _timeWarpPhase == TimeWarpPhase.TimeWarpDissolve &&
                TimeWarpInitializeFrames + _timeWarpPhaseFrame < FastPaletteFadeFrames;
        _timeWarpGlobalFrame = _entities.FrameCounter & 0xff;
        _timeWarpPhaseFrame++;
        switch (_timeWarpPhase)
        {
            case TimeWarpPhase.TimeWarpInitialize:
                // state 0 starts the fast BG-only black fade, leaves OBJ
                // palettes untouched, prepares all loaded object graphics for
                // masking, and hides the status bar.
                // CUTSCENE_TIMEWARP state 0 clears wScrollMode before
                // updateAllObjects. Always-update actors keep animating but
                // cannot create effects gated on its ordinary-room bit.
                _entities.RuntimeState.SetField("wScrollMode", 0);
                _entities.ObjectGraphics.ClearResidentHeaders();
                _hud.HideStatusBar();
                _hud.SetHiddenStatusBarFade(Colors.Black, _timeWarpPhaseFrame / FastPaletteFadeFrames);
                _roomView.SetBackgroundFade(
                    Colors.Black,
                    _timeWarpPhaseFrame / FastPaletteFadeFrames);
                if (_timeWarpPhaseFrame >= TimeWarpInitializeFrames)
                {
                    BeginTimeWarpDissolve();
                    SetTimeWarpPhase(TimeWarpPhase.TimeWarpDissolve);
                }
                break;

            case TimeWarpPhase.TimeWarpDissolve:
                int dissolveFrame = _timeWarpPhaseFrame - 1;
                int step = Math.Min(
                    TimeWarpDissolveMasks.Length - 1,
                    dissolveFrame / TimeWarpDissolveBufferSteps);
                int bufferStep = dissolveFrame % TimeWarpDissolveBufferSteps;
                SetTimeWarpDissolvePosition(step, bufferStep);
                _roomView.SetBackgroundFade(
                    Colors.Black,
                    Math.Min(1.0f,
                        (TimeWarpInitializeFrames + _timeWarpPhaseFrame) /
                        FastPaletteFadeFrames));
                _hud.SetHiddenStatusBarFade(Colors.Black, _roomView.BackgroundFadeAlpha);
                if (_timeWarpPhaseFrame >= TimeWarpDissolveFrames)
                {
                    _entities.Clear();
                    SetTimeWarpPhase(TimeWarpPhase.TimeWarpSetup);
                }
                break;

            case TimeWarpPhase.TimeWarpSetup:
                // state 2 substeps $00/$01 reload the tilemap, then create
                // INTERAC_TIMEWARP $dd:$00 with counter1=120.
                if (_timeWarpPhaseFrame == 1)
                {
                    // reloadTileMap calls setScreenTransitionState02, which
                    // restores the ordinary scroll-mode bit before objects.
                    _entities.RuntimeState.SetField("wScrollMode", 1);
                }
                if (_timeWarpPhaseFrame >= TimeWarpSetupFrames)
                {
                    // func_03_7244@state2@cbb3_01 publishes the selector at
                    // source-effect birth, after both tilemap setup updates.
                    _entities.RuntimeState.SetField("wcc50",(byte)
                        ((_entities.RuntimeState.ReadField("wTilesetFlags") & 0x80) == 0 ? 1 : 2));
                    SpawnTimeWarpEffect(source: true);
                    _sound.PlaySound(SoundId.SndTimewarpInitiated);
                    SetTimeWarpPhase(TimeWarpPhase.TimeWarpSourceEffect);
                }
                break;

            case TimeWarpPhase.TimeWarpSourceEffect:
                if (_timeWarpPhaseFrame >= TimeWarpSourceEffectFrames)
                {
                    // CUTSCENE_TIMEWARP creates $dd:$02 and then calls
                    // objectDelete_de on $d000 (w1Link). Link remains intact
                    // through the object-gfx masking and source expansion,
                    // then disappears at this exact 120-count handoff.
                    if (_timeWarpSourcePositionOccupied)
                        _pendingWarp = _pendingWarp with
                        {
                            DestinationPosition = _rooms.CurrentRoom.GetPackedPosition(_player.Position)
                        };
                    _timeWarpEffect?.BeginSourceTrail(_player.Position);
                    _player.ClearLinkObjectForCutscene();
                    SetTimeWarpPhase(TimeWarpPhase.TimeWarpSourceTrail);
                }
                break;

            case TimeWarpPhase.TimeWarpSourceTrail:
                if (_timeWarpPhaseFrame >= TimeWarpSourceTrailFrames)
                    SetTimeWarpPhase(TimeWarpPhase.TimeWarpBlackFadeIn);
                break;

            case TimeWarpPhase.TimeWarpBlackFadeIn:
                // keep the source tilemap fully masked. The original palette
                // handoff transitions the displayed field from black to white;
                // exposing the unfaded Godot room between those palette
                // operations produces a map flash that the hardware path does
                // not present.
                _roomView.SetBackgroundFade(Colors.Black, 1.0f);
                if (_timeWarpPhaseFrame >= FastPaletteFadeFrames)
                {
                    SetTimeWarpPhase(TimeWarpPhase.TimeWarpWhiteFadeOut);
                    // the cutscene observes palette mode 0 on this update and
                    // immediately calls fadeoutToWhite. Apply its first step
                    // now so there is no fully neutral source-room frame
                    // between the black and white fades.
                    _timeWarpPhaseFrame = 1;
                    SetFade(_timeWarpPhaseFrame / WarpFadeFrames);
                }
                break;

            case TimeWarpPhase.TimeWarpWhiteFadeOut:
                _roomView.SetBackgroundFade(Colors.Black, 1.0f);
                SetFade(_timeWarpPhaseFrame / WarpFadeFrames);
                if (_timeWarpPhaseFrame >= WarpFadeFrames)
                {
                    SetFade(1.0f);
                    // func_03_7244@state3 selects CUTSCENE_03. The
                    // next main-thread visit executes the destination load.
                    SetTimeWarpPhase(TimeWarpPhase.TimeWarpDestinationLoad);
                }
                break;

            case TimeWarpPhase.TimeWarpDestinationLoad:
                LoadWarpDestination();
                break;

            case TimeWarpPhase.TimeWarpArrivalFadeIn:
                if (_timeWarpPhaseFrame == 1)
                {
                    // warpTransition6@substate0 first runs on the object
                    // pass after cutscene03 has allocated and cleared Link.
                    _player.Face(Vector2I.Down);
                    _player.InitializeHiddenStandingWarpAnimation();
                    _entities.RuntimeState.SetField("wMenuDisabled", 0xd0);
                }
                int paletteFrame = _timeWarpPhaseFrame + _timeWarpPaletteVBlanks;
                SetFade(1.0f - Mathf.Min(paletteFrame, WarpFadeFrames) / WarpFadeFrames);
                if (paletteFrame >= WarpFadeFrames)
                {
                    SetFade(0.0f);
                    SetTimeWarpPhase(TimeWarpPhase.TimeWarpArrivalWait);
                }
                break;

            case TimeWarpPhase.TimeWarpArrivalWait:
                if (_timeWarpPhaseFrame >= TimeWarpArrivalWaitFrames)
                {
                    SpawnTimeWarpEffect(source: false);
                    _timeWarpArrivalRejected =
                        _entities.RuntimeState.ReadField("wSentBackByStrangeForce") == 1 ||
                        !_timeWarpLanding.CanStandOnTile(_rooms.CurrentRoom, _player.Position,
                            _player.Inventory.HasTreasure(TreasureId.MermaidSuit)) ||
                        _entities.TimeWarpPositionOccupied(_timeWarpLanding, _pendingWarp.DestinationPosition);
                    SetTimeWarpPhase(TimeWarpPhase.TimeWarpArrivalEffect);
                }
                break;

            case TimeWarpPhase.TimeWarpArrivalEffect:
                if (_timeWarpPhaseFrame >= TimeWarpArrivalEffectFrames)
                {
                    _player.PublishNativeLinkVisibility(0xc0);
                    _sound.PlaySound(SoundId.SndTimewarpCompleted);
                    SetTimeWarpPhase(_timeWarpArrivalRejected
                        ? TimeWarpPhase.TimeWarpRejectedFlicker : TimeWarpPhase.TimeWarpArrivalFlicker);
                }
                break;

            case TimeWarpPhase.TimeWarpArrivalFlicker:
                // objectFlickerVisibility uses b=$03: only global frames
                // divisible by four are invisible.
                _player.SetNativeLinkVisibilityBit((_timeWarpGlobalFrame & 0x03) != 0);
                if (_timeWarpPhaseFrame >= TimeWarpArrivalFlickerFrames)
                    FinishWarp();
                break;

            case TimeWarpPhase.TimeWarpRejectedFlicker:
                _player.SetNativeLinkVisibilityBit((_timeWarpGlobalFrame & 3) != 0);
                if (_timeWarpPhaseFrame >= 0x78)
                {
                    SpawnTimeWarpEffect(source: false);
                    SetTimeWarpPhase(TimeWarpPhase.TimeWarpRejectedEffect);
                }
                break;

            case TimeWarpPhase.TimeWarpRejectedEffect:
                _player.SetNativeLinkVisibilityBit((_timeWarpGlobalFrame & 3) != 0);
                if (_timeWarpPhaseFrame >= 0x10)
                {
                    _player.SetNativeLinkVisibilityBit(false);
                    SetTimeWarpPhase(TimeWarpPhase.TimeWarpRejectedWait);
                }
                break;

            case TimeWarpPhase.TimeWarpRejectedWait:
                if (_timeWarpPhaseFrame >= 0x14)
                {
                    // warpTransition6 substate 7 returns through a direct
                    // white fade, without replaying CUTSCENE_TIMEWARP.
                    int packed = _rooms.CurrentRoom.GetPackedPosition(_player.Position);
                    if ((_timeWarpDestinationFlags & 0x10) == 0)
                        _rooms.SaveData.SetRoomFlag(_rooms.ActiveGroup, _rooms.CurrentRoom.Id, OracleSaveData.RoomFlagVisited, false);
                    _pendingWarp = new Warp(_rooms.ActiveGroup, _rooms.CurrentRoom.Id, packed, 0, 0,
                        _rooms.ActiveGroup ^ 1, _rooms.CurrentRoom.Id, packed, 0, WarpDestinationTransition.TimeWarp);
                    _entities.RuntimeState.SetField("wLinkTimeWarpTile", (byte)(packed + 1));
                    _entities.RuntimeState.SetField("wcddf", (byte)(packed + 1));
                    byte strangeForce = _entities.RuntimeState.ReadField("wSentBackByStrangeForce");
                    if (strangeForce != 0)
                        _entities.RuntimeState.SetField("wSentBackByStrangeForce", (byte)(strangeForce + 1));
                    _sound.PlaySound(SoundId.SndTimewarpCompleted);
                    SetTimeWarpPhase(TimeWarpPhase.TimeWarpReturnFadeOut);
                }
                break;

            case TimeWarpPhase.TimeWarpReturnFadeOut:
                SetFade(_timeWarpPhaseFrame / WarpFadeMaximumOffset);
                if (_timeWarpPhaseFrame >= WarpFadeFrames)
                    SetTimeWarpPhase(TimeWarpPhase.TimeWarpDestinationLoad);
                break;
        }
        // room loading clears wDisabledObjects. During destination Link's
        // substate machine, other objects keep animating and consuming RNG;
        // wMenuDisabled/checkLinkCollisionsEnabled still prevent contact.
        // cutscene03 returns after initializeRoom; the first destination
        // object pass is admitted by the next logical update.
        if (TimeWarpActive && sourceGroup == _rooms.ActiveGroup)
        {
            if (destinationUpdate)
                StartTransitionObjectPass(_entities.RunObjectPass(FixedUpdateClock.UpdateDelta, _player,
                    timeWarpArrival: true, enemiesDisabled: enemiesDisabled, loadArrivalGraphics: true));
            else
                StartTransitionObjectPass(RunTimeWarpSourceObjects(enemiesDisabled));
        }
    }

    private IEnumerator<byte> RunTimeWarpSourceObjects(bool enemiesDisabled)
    {
        byte mask = _entities.RuntimeState.ReadField("wDisabledObjects");
        using var pass = _entities.RunTimeWarpSource(_player, interactionsDisabled: (mask & 0x02) != 0,
            enemiesDisabled: (mask & 0x84) != 0 || enemiesDisabled);
        while (pass.MoveNext()) yield return pass.Current;
        // updateAllObjects still clamps the cleared Link coordinate bytes.
        // Perform that tail only after the entire live slot pass completes.
        ScreenBoundaryController.ClampRetiredLink(_player, _rooms.CurrentRoom);
    }

    private protected override void AdvanceTransitionGraphicsVBlank()
    {
        // The palette thread can finish a transfer while the main timewarp
        // phase and Link remain suspended at the same native object slot.
        if (_timeWarpPhase == TimeWarpPhase.TimeWarpArrivalFadeIn)
        {
            _timeWarpPaletteVBlanks++;
            SetFade(1.0f - Mathf.Min(_timeWarpPhaseFrame + _timeWarpPaletteVBlanks, WarpFadeFrames) / WarpFadeFrames);
        }
        else base.AdvanceTransitionGraphicsVBlank();
    }

    private void SetTimeWarpPhase(TimeWarpPhase phase)
    {
        _timeWarpPhase = phase;
        _timeWarpPhaseFrame = _timeWarpPaletteVBlanks = 0;
    }

    private protected override void BeforeDestinationLoad()
    {
        if (!_timeWarp) return;
        _timeWarpEffect?.StopImmediately(); _timeWarpEffect = null;
        EndTimeWarpDissolve(); _roomView.ClearBackgroundFade();
    }
    private protected override void BeforeDestinationLayout(Warp warp)
    {
        if (!_timeWarp) return;
        _timeWarpDestinationFlags = _rooms.SaveData.GetRoomFlags(warp.DestinationGroup,warp.DestinationRoom);
        if (_entities.RuntimeState.ReadField("wcddf") == 0 && _timeWarpLanding.SentBackByStrangeForce(_rooms.CurrentRoom.Id))
            _entities.RuntimeState.SetField("wSentBackByStrangeForce",1);
    }
    private protected override OracleRoomData LoadDestinationRoom(Warp warp)
    {
        bool returningThroughTime = _timeWarp && _entities.RuntimeState.ReadField("wcddf") != 0;
        OracleRoomData room;
        if (returningThroughTime)
        {
            // func_131f restores the saved source layout, collision bytes and
            // tilemap from banks 2/6, preserving unsaved cuts and dug tiles.
            room = _timeWarpSourceRoom ?? throw new InvalidOperationException(
                "warpTransition6 return has no saved source room layout.");
            _rooms.SetLoadedRoom(warp.DestinationGroup, room);
        }
        else
            room = base.LoadDestinationRoom(warp);
        if (_timeWarp && !returningThroughTime)
        {
            _timePortals.ApplyEntryTileReplacement(
                room, warp.DestinationPosition, _entities.FrameCounter);
            int returnTile = _entities.RuntimeState.ReadField("wLinkTimeWarpTile");
            if (returnTile != 0)
            {
                _timePortals.ApplyReturnTileReplacement(
                    room, returnTile - 1, _entities.FrameCounter);
            }
        }
        return room;
    }
    private protected override void BeginDestinationPresentation(Vector2 spawn)
    {
        if (!_timeWarp) { base.BeginDestinationPresentation(spawn); return; }
        // cutscene03 has placed the Link object but not visited its
        // destination handler. The first object pass selects DIR_DOWN.
        _destinationWalk = false;
        _player.Face(Vector2I.Up);
        _player.ClearNativeLinkRegistersForRoomLoad();
        _player.Visible = false;
        _hud.Visible = true;
        SetTimeWarpPhase(TimeWarpPhase.TimeWarpArrivalFadeIn);
    }
    private protected override void OnWarpFinished()
    {
        if (_timeWarp)
        {
            _timeWarpEffect = null;
            EndTimeWarpDissolve();
            _roomView.ClearBackgroundFade();
            _hud.Visible = true;
            if (TimeWarpCreatesPortal)
            {
                int packed = _pendingWarp.DestinationPosition;
                Vector2 position = new(
                    (packed & 0x0f) * OracleRoomData.MetatileSize + 8,
                    (packed >> 4) * OracleRoomData.MetatileSize + 8);
                _rooms.SaveData.SetTimePortalLocation(
                    _rooms.ActiveGroup,
                    _rooms.CurrentRoom.Id,
                    packed);
                _entities.TrySpawnTemporaryTimePortal(position);
            }
            if (_entities.RuntimeState.ReadField("wSentBackByStrangeForce") != 0)
                _dialogue.ShowMessage(_timeWarpLanding.StrangeForceText, _player.Position.Y);
            // Release Link's warpTransition6 substate-zero menu lock before
            // the remaining object visits. A destination script can already
            // own its independent menu lock (e.g. the first-past villager).
            if (_entities.RuntimeState.ReadField("wMenuDisabled") == 0xd0)
                _entities.RuntimeState.SetField("wMenuDisabled", 0);
            _entities.RuntimeState.SetField("wSentBackByStrangeForce", 0);
            _entities.RuntimeState.SetField("wcddf", 0);
            _entities.RuntimeState.SetField("wcde0", 0);
            // warpTransition6 restores Link and writes $88 inside his native
            // handler, before updateLinkInvincibilityCounter on that visit.
            // This controller finishes the handler after the ordinary Link pass.
            _player.ApplyInteractionInvincibility(0x78);
            _player.AdvanceLinkInvincibilityCounter();
            // The final source handler sets c2 before restoring state01.
            _player.PublishNativeLinkVisibility(0xc2);
        }
        _timeWarp = false;
        _timeWarpPhase = TimeWarpPhase.None;
        _entities.RuntimeState.SetField("wLinkTimeWarpTile",0);
        _timeWarpSourceRoom = null;
    }
    private protected override void OnOrdinaryWarpStarting()
    {
        _timeWarp = false;
        _entities.RuntimeState.SetField("wLinkTimeWarpTile",0);
    }
    private void SpawnTimeWarpEffect(bool source)
    {
        int selector = _entities.RuntimeState.ReadField("wcc50");
        if (selector is not (1 or 2))
            throw new NotSupportedException($"object_code/ages/interactions/timewarp.s: INTERAC $dd var03=0x{selector:x2} requires unimported PALH 0x{((selector + 0xc0) & 255):x2}.");
        _timeWarpEffect?.StopImmediately();
        _timeWarpEffect = new TimeWarpEffect(_entities, _timeWarpEffects,
            _player.Position, source, selector);
    }

    private void BeginTimeWarpDissolve()
    {
        EndTimeWarpDissolve();
        var shader = new Shader
        {
            Code = @"shader_type canvas_item;
uniform int even_mask = 255;
uniform int odd_mask = 255;
void fragment() {
    vec4 pixel = texture(TEXTURE, UV) * COLOR;
    ivec2 source_pixel = ivec2(floor(UV / TEXTURE_PIXEL_SIZE));
    int x = source_pixel.x & 7;
    int mask = (source_pixel.y & 1) == 0 ? even_mask : odd_mask;
    if ((mask & (128 >> x)) == 0) {
        pixel.a = 0.0;
    }
    COLOR = pixel;
}"
        };
        _dissolveMaterial = new ShaderMaterial { Shader = shader };

        Node root = _player.GetParent();
        foreach (Node child in root.GetChildren())
        {
            if (child is not CanvasItem canvas || child == _roomView ||
                child == _camera || child == _player)
                continue;
            _dissolvedItems[canvas] = canvas.Material;
            canvas.Material = _dissolveMaterial;
        }
        // CUTSCENE_TIMEWARP masks four object-gfx chunks and two bank-6
        // object/companion chunks on six consecutive updates. Link's graphics
        // are loaded separately straight into VRAM and are not among them.
        // Our objects share one material, so commit its next aggregate mask
        // after the final source-buffer pass.
        _timeWarpDissolveStep = 0;
        _timeWarpDissolveBufferStep = -1;
        SetTimeWarpDissolveMaterialMask(-1);
    }

    private void SetTimeWarpDissolvePosition(int step, int bufferStep)
    {
        _timeWarpDissolveStep = Math.Clamp(step, 0, TimeWarpDissolveMasks.Length - 1);
        _timeWarpDissolveBufferStep = Math.Clamp(
            bufferStep, 0, TimeWarpDissolveBufferSteps - 1);
        if (_timeWarpDissolveBufferStep == TimeWarpDissolveCommitBufferStep)
            SetTimeWarpDissolveMaterialMask(_timeWarpDissolveStep);
    }

    private void SetTimeWarpDissolveMaterialMask(int step)
    {
        if (_dissolveMaterial is null)
            return;
        _timeWarpAppliedDissolveStep = step;
        (int even, int odd) = step < 0
            ? (0xff, 0xff)
            : TimeWarpDissolveMasks[step];
        _dissolveMaterial.SetShaderParameter("even_mask", even);
        _dissolveMaterial.SetShaderParameter("odd_mask", odd);
    }

    private void EndTimeWarpDissolve()
    {
        foreach ((CanvasItem item, Material? material) in _dissolvedItems)
        {
            if (GodotObject.IsInstanceValid(item))
                item.Material = material;
        }
        _dissolvedItems.Clear();
        _dissolveMaterial = null;
        _timeWarpDissolveStep = -1;
        _timeWarpDissolveBufferStep = -1;
        _timeWarpAppliedDissolveStep = -1;
    }

}

internal enum TimeWarpPhase
{
    None,
    TimeWarpInitialize,
    TimeWarpDissolve,
    TimeWarpSetup,
    TimeWarpSourceEffect,
    TimeWarpSourceTrail,
    TimeWarpBlackFadeIn,
    TimeWarpWhiteFadeOut,
    TimeWarpDestinationLoad,
    TimeWarpArrivalFadeIn,
    TimeWarpArrivalWait,
    TimeWarpArrivalEffect,
    TimeWarpArrivalFlicker,
    TimeWarpRejectedFlicker,
    TimeWarpRejectedEffect,
    TimeWarpRejectedWait,
    TimeWarpReturnFadeOut
}

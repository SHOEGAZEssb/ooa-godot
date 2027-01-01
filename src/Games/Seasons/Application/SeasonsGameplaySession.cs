
namespace Oracles;

internal partial class SeasonsGameplaySession : GameplaySceneGraph, IGameplayObjectPhases, IGameplayForegroundPhases
{
    internal SeasonsWorldData World { get; private set; } = null!;
    private SeasonsOpeningData? _openingData;
    // some original room actors still use these records when revisiting after Impa.
    internal SeasonsOpeningData OpeningData => _openingData ??= new(World);
    internal SeasonsOpeningEvent? Opening { get; private set; }
    internal SeasonsOpeningEvent StartOpening(SeasonsOpeningPhase phase) => Opening ??= new(this, phase);
    internal SeasonsOpeningEvent ActiveOpening => Opening ?? throw new InvalidOperationException(
        "An active Seasons opening cutscene is required by this interaction.");
    internal Player Link => Player;
    internal OracleSoundEngine Sound => _session?.Sound!;
    internal OracleSaveData Save => _session?.Rooms.SaveData!;
    internal OracleRuntimeState Memory => _session?.Rooms.RuntimeState!;
    internal OracleRandom Random => _session?.Entities.Random!;
    internal RoomSession Rooms => _session?.Rooms!;
    internal DeathRespawnPointController Checkpoints => _session?.Checkpoints!;
    internal OracleRoomData Room => Rooms.CurrentRoom;
    internal RoomCollision Collision { get; private set; } = null!;
    internal CombatController Combat => _session?.Combat!;
    internal int FrameCounter => Memory.FrameCounter;
    internal int RoomId => Room.Id;
    internal byte DisabledObjects
    {
        get => Memory.ReadField("wDisabledObjects");
        set => Memory.SetField("wDisabledObjects", value);
    }
    internal int Signal(int index) => Memory.ReadWramByte(0xcfd0 + index);
    internal void Signal(int index, int value) => Memory.SetWramByte(0xcfd0 + index, unchecked((byte)value));
    internal bool Fading => Opening?.Fading == true || Transitions.PaletteFadeActive;
    internal SeasonsRoomTransitionController Transitions { get; private set; } = null!;
    internal bool Scrolling => Transitions.ScrollActive || Transitions.RoomPackTransitionActive;
    internal bool Complete => Phase == SeasonsOpeningPhase.Complete;
    internal SeasonsOpeningPhase Phase => Opening?.Phase ?? SeasonsOpeningPhase.Complete;
    internal RoomEntityManager Entities => _session?.Entities!;
    internal IEnumerable<SeasonsOpeningActor> Actors => Engine is null ? [] :
        Entities.EntityAdapters<SeasonsOpeningActor>().Where(actor => !actor.Finished);
    internal InventoryState Inventory => _session?.Inventory!;
    internal StatusBarController StatusBar => Engine!.StatusBar;
    // a queued scene retains its own file and entities after its live bindings have been released.
    private GameplaySession? _session;
    private bool _released;
    internal GameplaySession? Engine => _released ? null : _session;
    internal GameplayMenus? Menus => Engine?.Menus;
    internal InteractionController Interactions => Engine!.Interactions;
    // b2_updateMenus checks actual text and menu-disable bytes, not whether
    // an interaction still owns a reward pose. Start+Select may suspend it on
    // the first update after text closes, before the next Link/object visit.
    internal bool MenuOpeningAvailable => Transitions.GameplayMenusAvailable && Opening?.Fading != true && !Dialogue.IsOpen &&
        !Link.GaleActive && !Link.IsDying && Memory.ReadField("wLinkPlayingInstrument") == 0 &&
        Opening?.NativeLink.Active != true && !Entities.PlayerMenusDisabled && !Link.ElectricShockActive;
    internal bool DebugOpeningAvailable => _flames == null && Opening?.Fading != true &&
        Opening?.NativeLink.Active != true && Opening?.Screen.Visible != true;
    // shortcut: Opening actor state is not serialized; add an event snapshot before permitting earlier captures.
    internal static bool SupportsDebugCheckpoint(OracleSaveData save, int group, int room) =>
        save.HasGlobalFlag(GlobalFlag.IntroDone) && GameplayInitialization.SelectFileEntry(save) == FileEntryRoute.Checkpoint &&
        !SeasonsRoomContent.RequiresLinkedImpaScene(group, room, save);
    internal bool CanCaptureDebugState => _flames == null && Phase == SeasonsOpeningPhase.Complete &&
        SupportsDebugCheckpoint(Save, Rooms.ActiveGroup, RoomId);
    internal int AnimationTicks { get; set; }
    private NewGameIntroScreen? _pregameScreen;
    private LinkSummonedArrival? _arrival;
    internal bool SummonedArrivalOwnsUpdate => _arrival is { VisitingRoom: false };
    internal bool? SummonedArrivalLinkAllocated => _arrival?.LinkObjectAllocated;
    private bool _arrivalInitializing, _arrivalVisiting;
    private DungeonEssenceEvent? _essenceEvent;
    private bool _foregroundScroll, _foregroundTransition, _arrivalPaletteAdvanced, _foregroundOrdinaryArrivalPass;
    private bool _foregroundCollisions;
    private FlamesOfDestruction? _flames;
    internal bool CallsOrdinaryGameplay => _flames == null && (Opening?.CallsOrdinaryGameplay ?? true);
    internal bool ButtonConsumed { get; private set; }

    internal void BindControllers(GameplaySession engine)
    {
        _session = engine;
        Entities.ScreenShakeChanged += offset => { if (Complete) RoomView.SetNativeScrollOffset(offset); };
        engine.StatusBar.InitializeNativeState();
        engine.Keyholes.SetEventHandler(
            (group,room)=>group==Rooms.ActiveGroup && room==RoomId &&
                Entities.EntityAdapters<SeasonsKeyholeRoomEntity>().Any(actor=>actor.CanTrigger),
            (group,room)=>Entities.EntityAdapters<SeasonsKeyholeRoomEntity>().Single(actor=>actor.CanTrigger).Input);
        Collision = new(Rooms,Entities,engine.Blocks,HasNeighbor,normalizeCornerWalls:false);
        Transitions = new(Rooms,World,this,Entities,Checkpoints,Sound);
        Entities.CameraUpdatesDisabledSource = () => Transitions.ScrollActive || Transitions.SubrosiaSpecialObjectPass;
        _essenceEvent=new(Rooms,Link,Inventory,Sound,Transitions,Dialogue,essence=>ShowText(essence.TextId,essence.Message));
        Entities.DungeonEssenceTriggered+=_essenceEvent.Begin;
        Entities.RoomInitializing+=(_,_)=>_essenceEvent.Cancel();
        Transitions.ScreenTransitionsDisabledSource = () => !RoomExitsEnabled || Entities.ScreenTransitionsDisabled;
        engine.BindTransitions(Transitions, Collision);
        InitializeShops();
        engine.BindInteractions(this);
        Entities.PaletteFadeActiveSource = () => Fading;
        Entities.RoomInitialized += (group,room) =>
        {
            if (!Transitions.IsTransitioning) return;
            Sound.SelectRoomMusic(group, room.Id, Save);
            if (!Transitions.SuppressesDestinationMusic) CheckPlayRoomMusic();
        };
    }

    private void CheckPlayRoomMusic()
    {
        // bank1.checkPlayRoomMusic jumps to @setMusic before the zero gate.
        // Leave wActiveMusic2 intact for scriptCmd_setMusic $ff.
        if (Sound.NativeRoomMusic == SeasonsSoundId.MusSubrosia && Save.HasGlobalFlag(SeasonsGlobalFlag.DatingRosa))
            Sound.PlayNativeMusicIfChanged(SeasonsSoundId.MusRosaDate);
        else Sound.CheckPlayRoomMusic();
    }

    internal void EnterFile(FileEntryRoute entry, Action<NewGameIntroScreen,Action> beginPregame, DebugSavestateData? debugSavestate, bool direct = false)
    {
        int startingGroup = Rooms.ActiveGroup, startingRoom = RoomId;
        bool restored = entry == FileEntryRoute.Checkpoint;
        bool nativeCheckpoint = restored && !direct && debugSavestate is null;
        if (!restored) LoadRoom(startingRoom, Save.RespawnStateModifier, spawn: false, preserveActors: true, group: startingGroup);
        else
        {
            RoomView.SetRoom(Room);
            if (startingGroup == 0)
            {
                Memory.SetField("wRoomPack", (byte)World.RoomPack(startingRoom));
                Memory.SetField("wLoadingRoomPack", (byte)World.RoomPack(startingRoom));
            }
            Memory.SetField("wScrollMode", nativeCheckpoint ? (byte)2 : (byte)1);
            if (debugSavestate is null && !nativeCheckpoint) Rooms.MarkCurrentRoomVisited();
        }
        Link.Initialize(new SeasonsPlayerWorld(this), Inventory,
            debugSavestate?.PlayerPosition ?? new Vector2(Save.RespawnX, Save.RespawnY), Random);
        Link.SetPhysicsProcess(true); Link.SetProcess(true);
        if (restored)
        {
            if (debugSavestate is not null) debugSavestate.RestoreRoomParseState(Entities,Memory);
            else if (!direct)
            {
                GameplayInitialization.RestorePlayer(Save, Link, protect: !nativeCheckpoint);
                Transitions.DeactivateWarpAtPlayerPosition(Link);
                Checkpoints.RecordRoomInitialization(Link.PrecisePosition, Save.RespawnFacing);
            }
            if (!nativeCheckpoint)
                Entities.LoadRoom(startingGroup, Room, EnemyPlacementContext.Unrestricted);
            if (direct)
            {
                Link.WarpTo(DebugRoomTravel.RequireLanding(Room, Collision));
                Transitions.DeactivateWarpAtPlayerPosition(Link);
                Checkpoints.RecordRoomInitialization();
            }
            if (!nativeCheckpoint && debugSavestate is null)
                EraOrSeasonInfoDatabase.For(Rooms.AssetRoot).TryDisplay(Rooms,Entities);
            if (debugSavestate is not null)
            {
                debugSavestate.RestoreLiveState(Save,Memory,Random,Entities);
                Link.Face(debugSavestate.PlayerFacing);
            }
            Transitions.ResetCamera();
            if (!nativeCheckpoint)
            {
                Sound.SelectRoomMusic(startingGroup, startingRoom, Save);
                CheckPlayRoomMusic();
            }
            Link.Show(); RoomView.Show();
            if(debugSavestate is null)Hud.ShowStatusBar();else Hud.RestoreStatusBarPresentation();
            if (nativeCheckpoint) Transitions.BeginCheckpointRoomLoad();
            return;
        }
        StartOpening(SeasonsOpeningPhase.Pregame);
        if (entry == FileEntryRoute.Arrival) { BeginArrival(); return; }
        Link.Hide(); RoomView.Hide(); Hud.Hide();
        _pregameScreen = new NewGameIntroScreen { Name = "Pregame", AssetRoot = SeasonsGameContent.AssetRoot, ZIndex = 30 };
        InterfaceLayer.AddChild(_pregameScreen);
        beginPregame(_pregameScreen,BeginArrival);
    }

    GameplayForegroundMode IGameplayForegroundPhases.BeginFrame(double delta)
    {
        ButtonConsumed = false;
        _foregroundScroll = Transitions.ScrollActive;
        _foregroundTransition = Transitions.IsTransitioning;
        _foregroundOrdinaryArrivalPass = Transitions.NativeOrdinaryArrivalPass;
        _foregroundCollisions = CallsOrdinaryGameplay && !Transitions.SubrosiaWarpActive;
        if (_flames is { Returning: false } scene)
        {
            scene.Advance();
            return scene.Returning ? GameplayForegroundMode.Handled : GameplayForegroundMode.ObjectsOnly;
        }
        Opening?.AdvanceFade();
        _arrivalInitializing = _arrival?.InitializingRoom == true;
        _arrivalVisiting = _arrival?.VisitingRoom == true;
        var wakingLink = _arrival is not null && Opening?.NativeLink is { Active: true } actor ? actor : null;
        if (_arrival?.Advance() == true)
        {
            wakingLink?.AdvanceFrame();
            return GameplayForegroundMode.Handled;
        }
        if (_arrivalInitializing) Hud.ShowStatusBar();
        if (_arrivalInitializing || _arrivalVisiting) return GameplayForegroundMode.ObjectsOnly;
        if (_foregroundScroll) return GameplayForegroundMode.ObjectsOnly;
        return GameplayForegroundMode.Normal;
    }

    bool IGameplayForegroundPhases.PrepareElectricShock(double delta) =>
        CallsOrdinaryGameplay && Transitions.GameplayMenusAvailable && Menus?.Inventory.GameOver != true;

    GameplayMenuDispatch IGameplayForegroundPhases.PrepareMenus(double delta)
    {
        GameplayMenus menus = Menus ?? throw new InvalidOperationException("Seasons foreground requires its bound gameplay session.");
        bool normal = CallsOrdinaryGameplay;
        bool menuDispatch = normal && Transitions.GameplayMenusAvailable && !Dialogue.IsOpen && !Link.IsDying &&
            Memory.ReadField("wLinkPlayingInstrument") == 0;
        return new(menuDispatch || menus.Inventory.IsActive, normal || menus.Map.IsActive,
            menuDispatch && MenuOpeningAvailable);
    }

    GameplayObjectUpdateMode IGameplayForegroundPhases.BeforeObjects(double delta)
    {
        if (_foregroundTransition) return GameplayObjectUpdateMode.Full;
        Opening?.AdvanceFrame();
        if (Opening?.SkipObjects != true) return GameplayObjectUpdateMode.Full;
        UpdateRoomAnimation();
        return GameplayObjectUpdateMode.ForegroundOnly;
    }

    bool IGameplayForegroundPhases.StatusBarUpdatesAllowed => _flames == null && Opening?.Screen.Visible != true;
    // bank1.s:cutscene01 reaches collisions only after getNextActiveRoom returns NC.
    bool IGameplayForegroundPhases.ObjectCollisionsAllowed => _foregroundCollisions && CallsOrdinaryGameplay &&
        !_foregroundScroll && !Transitions.IsTransitioning && !Transitions.RoomExitPending;
    void IGameplayForegroundPhases.AfterStatusBar(double delta)
    {
        if (_foregroundTransition || Complete) return;
        Opening?.AdvanceShake();
    }
    DialogueBox? IGameplayForegroundPhases.FrameDialogue => Dialogue;
    void IGameplayForegroundPhases.ApplyPresentation(bool hudBottom, bool logicalVisitComplete) => ApplyGameplayPresentation(hudBottom, logicalVisitComplete);

    private void UpdateRoomAnimation()
    {
        if (_flames == null && !_foregroundScroll && Opening?.Screen.Visible != true && Room.UpdateAnimation(++AnimationTicks)) RoomView.SetRoom(Room);
    }

    bool IGameplayObjectPhases.PrepareObjectUpdate(double delta)
    {
        Transitions.AdvanceSubrosiaBeforeObjects();
        foreach (var actor in Entities.EntityAdapters<ISeasonsPaletteUpdate>())
            actor.AdvancePaletteBeforeObjects();
        _essenceEvent?.AdvancePaletteBeforeObjects();
        if (Transitions.AdvanceRoomLoadBeforeObjects(delta)) return false;
        _arrivalPaletteAdvanced = Transitions.AdvanceStandingArrivalPaletteBeforeObjects(delta);
        return true;
    }

    bool IGameplayObjectPhases.HandleSpecialLinkUpdate()
    {
        if (_flames != null && !Link.NativeObjectSlotAllocated) return true;
        // states $06 and $0e still update the fall animation and visibility during a scroll.
        if (Transitions.ScrollActive)
        {
            if (Link.SpringLaunchActive || Link.BackgroundScrollActive) return false;
            Link.AdvanceLinkInvincibilityCounter();
            return true;
        }
        if (Link.TrampolineActive && !Transitions.IsTransitioning)
        {
            Link.AdvanceTrampoline((int)Transitions.WorldToGameplayScreen(Link.Position).Y, Transitions.LaunchToFloorAbove,
                frames => Entities.BeginScreenShake(frames));
            return true;
        }
        if (Opening?.NativeLink.Active != true) return _arrivalInitializing;
        Opening.NativeLink.AdvanceFrame();
        // This is a real special-object visit, not a skipped Link update.
        // updateSpecialObjects advances the signed invincibility byte even
        // when SPECIALOBJECT_LINK_CUTSCENE owns the animation and movement.
        Link.AdvanceLinkInvincibilityCounter();
        return true;
    }
    bool IGameplayObjectPhases.AdvanceShockDuringLinkUpdate => !CallsOrdinaryGameplay;
    bool IGameplayObjectPhases.AdvanceWarpEffects => !_arrivalPaletteAdvanced;
    bool IGameplayObjectPhases.UpdateRoomInteractions(double delta, bool resuming)
    {
        if (_flames != null) return true;
        Interactions.Update(delta, Link);
        _essenceEvent?.UpdateFrame();
        return true;
    }
    bool IGameplayObjectPhases.CanSampleRoomExit => !_foregroundTransition && RoomExitsEnabled;
    // func_1383 starts inside updateInteractions, before bank1.func_4000.
    bool IGameplayObjectPhases.ScrollOwnedUpdate => _foregroundScroll || Link.BackgroundScrollActive && Transitions.ScrollActive;
    // cutsceneTempleSinking updates its presentation without the updateAllObjects
    // tail. In particular bank1.func_4000 must leave the cleared Link slot alone.
    bool IGameplayObjectPhases.FullNativeObjectPass => !Transitions.SubrosiaSpecialObjectPass &&
        Phase != SeasonsOpeningPhase.TempleSinking;
    void IGameplayObjectPhases.AfterObjectTail(double delta)
    {
        if (!_foregroundTransition && !Transitions.ScrollActive) UpdateRoomAnimation();
    }
    bool IGameplayForegroundPhases.CutsceneRequestsAllowed => _foregroundCollisions && CallsOrdinaryGameplay &&
        !_foregroundScroll && (!_foregroundTransition && !Transitions.IsTransitioning || _foregroundOrdinaryArrivalPass);
    void IGameplayForegroundPhases.AfterCutsceneRequests(double delta)
    {
        if (_flames != null) return;
        if (_arrivalInitializing || _arrivalVisiting || Transitions.BeginRequestedNativeWarp(Link)) return;
        if (!_foregroundTransition && Transitions.BeginMountedWarp()) return;
        if (!_foregroundScroll && !_foregroundTransition && !Transitions.IsTransitioning)
        {
            Transitions.CheckRequestedTileWarp(Link);
            if (!Transitions.IsTransitioning && Memory.ReadField("wcc4c") != 0) Transitions.BeginSeasonChange(Link);
            if (!Transitions.IsTransitioning) Transitions.CommitRoomExit(Link);
        }
    }

    void IGameplayForegroundPhases.SelectRequestedCutscene(int index)
    {
        if (index == FlamesOfDestruction.Cutscene)
        {
            _flames = Entities.InteractionSlots.OccupiedSlots().Select(slot => slot.Entity)
                .OfType<FlamesOfDestructionTrigger>().Single().CreateCutscene();
            return;
        }
        if (index is not (0x06 or 0x0e)) throw new NotSupportedException($"bank1: unbound Seasons cutscene ${index:x2}.");
        StartOpening(index == 0x06 ? SeasonsOpeningPhase.Troupe : SeasonsOpeningPhase.OnoxTaunt).SelectCutscene(index);
    }

    void IGameplayForegroundPhases.AfterObjectCollisions(double delta)
    {
        if (!_arrivalVisiting) return;
        _arrival!.RecordVisit();
        _arrival = null;
        ActiveOpening.Phase = SeasonsOpeningPhase.Forest;
    }

    private void BeginArrival()
    {
        _pregameScreen?.QueueFree(); _pregameScreen = null;
        var opening = ActiveOpening;
        opening.Phase = SeasonsOpeningPhase.Arrival;
        // linkSummonedCutscene loads common graphics and selects the normal status strip.
        RoomView.Show(); Hud.ShowStatusBar();
        _arrival = new(Rooms, Link, RoomView, opening.Overlay, Entities,
            () => Mathf.FloorToInt(Transitions.WorldToGameplayScreen(Link.Position).Y), Sound,
            () => { DisabledObjects = 0; opening.NativeLink.Begin(false); });
    }

    internal void LoadRoom(int room, int season, bool spawn = true, bool preserveActors = false, int group = 0)
    {
        AnimationTicks = 0;
        Memory.SetField("wRoomStateModifier", checked((byte)season));
        if (group == 0)
        {
            Memory.SetField("wRoomPack", (byte)World.RoomPack(room));
            Memory.SetField("wLoadingRoomPack", (byte)World.RoomPack(room));
        }
        if (preserveActors) Rooms.LoadCutsceneBackground(group, room);
        else Rooms.Load(group, room);
        RoomView.SetRoom(Room);
        Memory.SetField("wScrollMode", 1);
        if (preserveActors) Entities.RebindCutsceneBackground(Room);
        else if (spawn) Entities.LoadRoom(group, Room);
        else { Entities.Clear(); Entities.RebindCutsceneBackground(Room); }
    }

    internal void FinishOpening()
    {
        Opening?.ReleasePresentation();
        Opening = null;
    }
    internal bool TryTalk()
    {
        if (Interactions.DialogueOpen || ButtonConsumed) return false;
        ButtonConsumed = Interactions.TryInteract(Link);
        return ButtonConsumed;
    }
    internal void ShowText(int id, int? position = null, int textboxFlags = 0)
    {
        Dialogue.ShowMessage(OpeningData.Text(id), Opening?.Screen.Visible == true ? DialogueScreenContext.FullScreen(Link.Position.Y) :
            DialogueScreenContext.Gameplay(Link.Position.Y,-Transitions.WorldToGameplayScreen(Vector2.Zero).Y), position, textboxFlags, id);
    }
    internal void ShowText(int id, string message)
    {
        Dialogue.ShowMessage(message,DialogueScreenContext.Gameplay(Link.Position.Y,-Transitions.WorldToGameplayScreen(Vector2.Zero).Y),null,0,id);
    }
    internal bool RoomFlag(int flag) => (Save.GetRoomFlags(0, RoomId) & flag) != 0;
    internal void OrRoomFlag(int flag) => Save.SetRoomFlag(0, RoomId, (byte)flag);
    private void ApplyGameplayPresentation(bool bottom, bool logicalVisitComplete)
    {
        var screen = Opening?.Screen;
        if (_flames is { Returning: true, InRites: false })
        {
            _flames = null;
            Memory.SetWramByte(NativeCutsceneRequest.IndexAddress, 1);
            Hud.ShowStatusBar();
        }
        bool fullScreen = screen?.Visible == true || _flames?.InRites == true;
        int top = ApplyHudPlacement(bottom, fullScreen);
        Transitions.NativeRoomUsesFullScreen = fullScreen;
        Transitions.CutsceneCameraFrozen = fullScreen || _flames != null;
        Transitions.SetGameplayScreenTop(top);
        if (_flames?.InRites == true) Transitions.SetCutsceneCameraOrigin(new(UnicornsCaveData.Shared.Rites.CameraX, 0));
        else if (screen is { Visible: true }) Transitions.SetCutsceneCameraOrigin(new(screen.CameraX,screen.CameraY));
        else if (logicalVisitComplete) Transitions.UpdateCamera();
    }
    private bool HasNeighbor(Vector2 sample) => RoomExitsEnabled &&
        Transitions.HasNeighborFor(sample);
    private bool RoomExitsEnabled => _flames == null && (Opening is null || Opening.Phase == SeasonsOpeningPhase.Troupe);
    internal void CheckRoomExit()
    {
        if (RoomExitsEnabled)
            Transitions.SampleRoomExit(Link);
    }


    internal void ReleaseRuntime()
    {
        if (Engine is not { } engine) return;
        ReleaseShops();
        _essenceEvent?.Cancel();
        engine.Dispose();
        _released = true;
    }
    public override void _ExitTree() => ReleaseRuntime();
}

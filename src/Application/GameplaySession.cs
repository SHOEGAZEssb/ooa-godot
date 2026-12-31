
namespace Oracles;

/// <summary>Owns a live room and entity graph. Scene exit retires its transitions and subscriptions.</summary>
internal sealed class GameplaySession : IDisposable
{
    private readonly GameplaySceneGraph _scene;
    private readonly OracleSaveData _save;
    private readonly OracleRuntimeState _memory;
    private readonly StatusBarController _status;
    private readonly RoomEntityManager _entities;
    private readonly RoomSession _rooms;
    private readonly InventoryState _inventory;
    private readonly IGameplayForegroundPhases _phases;
    private readonly Func<bool> _hudBottom;
    private readonly GameplayObjectDispatcher _objects;
    private readonly Action _releaseEntitySound;
    private RoomTransitionController? _transitions;
    internal RoomTransitionController Transitions => _transitions ??
        throw new InvalidOperationException("Gameplay requires its bound shared transition owner.");
    internal GameplayMenus Menus { get; }
    internal GroundTreasureController GroundTreasures { get; }
    private InteractionController? _interactions;
    internal InteractionController Interactions => _interactions ??
        throw new InvalidOperationException("Gameplay requires its bound common interaction service.");

    internal InteractionController BindInteractions(INpcInteractionScripts? scripts,
        IReadOnlyList<NpcInteractionHandler>? handlers = null)
    {
        if (!Active || _interactions is not null)
            throw new InvalidOperationException("Gameplay binds one interaction service for its active session.");
        return _interactions = new(_rooms,_entities,_scene.Player,new SignDatabase(_rooms.AssetRoot),new ChestDatabase(_rooms.AssetRoot),
            _entities.Treasures,_scene.Dialogue,_scene.WorldRoot,_scene.RoomView,
            point => _entities.WorldToScreen(point),_entities.AnimationTick,_inventory,scripts,GroundTreasures,
            _soundPlayer,() => StatusBar.DisplayedRupees == _inventory.Rupees &&
                StatusBar.DisplayedHealth == _inventory.HealthQuarters,handlers);
    }
    private readonly Action<int> _soundPlayer;
    private readonly OracleSoundEngine _sound;
    internal OverworldKeyholeController Keyholes { get; }
    internal PushBlockController Blocks { get; }
    internal DungeonKeyDoorController Keys { get; }
    internal DeathRespawnPointController Checkpoints { get; }
    internal CombatController Combat { get; }
    private (PushBlockController, DungeonKeyDoorController, OverworldKeyholeController) CreateTileContacts()
    {
        var blocks = new PushBlockController(_rooms,new PushableTileDatabase(_rooms.AssetRoot),_scene.RoomView,
            _entities.AnimationTick,_soundPlayer,_entities.PushBlockPermittedByColoredCube,_entities.RequestSomariaPush,
            braceletLevelSource:() => _inventory.BraceletLevel,movementMemory:_memory)
        {
            Name="PushBlock",BraceletObtainedSource=() => _inventory.HasTreasure(TreasureId.Bracelet)
        };
        _scene.WorldRoot.AddChild(blocks);blocks.SetPhysicsProcess(false);
        _entities.ReservedPushBlock=blocks;
        var keys = new DungeonKeyDoorController(_rooms,_inventory,_entities,_entities.Treasures,_entities.AnimationTick,_soundPlayer)
            { Name="DungeonKeyDoors" };
        _scene.WorldRoot.AddChild(keys);keys.SetPhysicsProcess(false);
        blocks.MessageRequested += TileInfoRequested;
        keys.MessageRequested += TileInfoRequested;
        var keyholes = new OverworldKeyholeController(_rooms,_inventory,_entities,new OverworldKeyholeDatabase(_rooms.AssetRoot),_sound)
            { Name="OverworldKeyholes" };
        _scene.WorldRoot.AddChild(keyholes);keyholes.SetPhysicsProcess(false);
        keyholes.MessageRequested += TileInfoRequested;
        blocks.EnteredHazard += PushBlockEnteredHazard;
        return (blocks,keys,keyholes);
    }
    private void TileInfoRequested(string message) => Interactions.ShowRoomInteractionMessage(message,_scene.Player);
    private void PushBlockEnteredHazard(Vector2 position,HazardType hazard)
    {
        _entities.SpawnItemHazardEffect(position, hazard, ObjectFellInHoleKind.PushBlock);
    }
    internal RoomSession Rooms => _rooms;
    internal RoomEntityManager Entities => _entities;
    internal InventoryState Inventory => _inventory;
    internal OracleSoundEngine Sound => _sound;
    internal StatusBarController StatusBar => _status;
    internal bool Active { get; private set; } = true;
    internal bool CanCaptureDebugState => Active && _entities.CanCaptureDebugState;

    internal void ValidateDebugState(DebugSavestateData state) => state.ValidateReconstruction(_entities);
    internal void RestoreDebugPlayerBindings()
    {
        _entities.RestoreDebugPlayerBindings(_scene.Player);
        _status.RestoreDisplay();
    }

    internal DebugSavestateData CaptureDebugState(double animationTicks)
    {
        if (!Active) throw new InvalidOperationException("Cannot capture a retired gameplay session.");
        return DebugSavestateData.Capture(_rooms,_scene.Player,_save,_memory,_entities.Random,_entities,animationTicks);
    }

    internal GameplaySession(GameplaySceneGraph scene, RoomSession rooms, RoomEntityManager entities,
        InventoryState inventory, OracleSoundEngine sound, GameplayMenuBindings bindings,
        IGameplayForegroundPhases phases, IGameplayObjectPhases objects, Func<bool> hudBottom)
    {
        OracleRuntimeState memory = rooms.RuntimeState;
        if (scene.AssetRoot != rooms.AssetRoot || rooms.AssetRoot != entities.AssetRoot ||
            !ReferenceEquals(entities.RuntimeState,memory) ||
            !ReferenceEquals(inventory.RuntimeState,memory) ||
            !ReferenceEquals(entities.SaveData,rooms.SaveData) || !ReferenceEquals(inventory.SaveData,rooms.SaveData) ||
            !ReferenceEquals(entities.Inventory,inventory))
            throw new ArgumentException("Gameplay composition requires one selected scene, room, inventory, entity, memory and menu owner.");
        _scene = scene; _save = rooms.SaveData; _memory = memory;
        _sound = sound; _soundPlayer = sound.PlaySound;
        _phases = phases; _hudBottom = hudBottom; _entities = entities; _rooms = rooms; _inventory = inventory;
        scene.Player.ApplicationUpdateOwned = true;
        scene.Dialogue.ApplicationUpdateOwned = true;
        scene.Dialogue.SetSoundPlayer(sound.PlaySound);
        scene.Dialogue.SetLinkNameProvider(() => _save.LinkName);
        scene.Dialogue.SetNativeTextAdmission(() => DialogueBox.NativeTextThreadCanStart(memory.ReadField("wScrollMode")));
        scene.Dialogue.SetBackgroundPaletteState(rooms.BackgroundPalettes);
        scene.Dialogue.SetAlternatePalettePriorityHandler(scene.Player.SetAlternateTextboxPalettePriority);
        scene.Dialogue.MessageSpeed = _save.TextSpeed;
        scene.Hud.DungeonIndex = rooms.CurrentDungeonIndex; scene.Hud.TilesetFlags = rooms.CurrentRoom.TilesetFlags;
        scene.Hud.Initialize(TreasureDatabase.For(scene.AssetRoot),inventory);
        _status = new(inventory,scene.Hud,sound.PlaySound,() => memory.FrameCounter);
        scene.RingMenuScreen.Initialize(inventory);
        _releaseEntitySound = GameplayEntitySound.Bind(entities,sound);
        Menus = new(scene,rooms,entities,inventory,memory,_status,sound,bindings,() => Transitions.IsTransitioning,
            (group, room) => DebugRooms.FromMap(group, room), () => DebugRooms.RefreshCompanion());
        GroundTreasures = new(rooms,entities,inventory,scene.Dialogue,
            position => Transitions.WorldToGameplayScreen(position),sound.PlaySound);
        scene.Player.GameOverRequested += Menus.BeginGameOver;
        _objects = new(scene.Player,entities,rooms,objects,CompleteObjects);
        (Blocks, Keys, Keyholes) = CreateTileContacts();
        Checkpoints = new(rooms, scene.Player);
        Combat = new(rooms, scene.RoomView, entities, BreakableTileDatabase.For(rooms.AssetRoot),
            rooms.SaveData, sound, entities.AnimationTick);
        entities.DeathRespawnPointRequested += Checkpoints.RecordCurrentPoint;
        inventory.Changed += SynchronizeHud;
        entities.EnemyDefeated += inventory.RecordEnemyKill;
        rooms.RoomChanged += RoomChanged;
        entities.RoomInitialized += RoomGraphicsLoaded;
        entities.ScreenWaveRequested += ApplyScreenWave;
        SynchronizeHud();
        scene.TreeExiting += Dispose;
    }

    internal DebugRoomTravel DebugRooms { get; private set; } = null!;

    internal void BindTransitions(RoomTransitionController transitions, RoomCollision collision)
    {
        if (!Active || _transitions is not null || !transitions.UsesOwners(_rooms,_entities))
            throw new ArgumentException("Gameplay requires one transition owner bound to its authoritative room and entities.");
        DebugRooms = new(this, _scene, collision);
        _transitions = transitions;
        Menus.Lifecycle.BindRoomDarkening(transitions.BeginMenuRoomDarkening, transitions.AdvanceMenuRoomDarkening);
        _entities.WorldToScreen = transitions.WorldToGameplayScreen;
        _scene.Dialogue.SetGameplayCameraYProvider(() => -transitions.WorldToGameplayScreen(Vector2.Zero).Y);
        _entities.RoomWarpRequested += ApplyRequestedWarp;
        transitions.CommonGraphicsReloadRequested += ReloadCommonGraphics;
        Menus.Map.ConfigureGale(_rooms,target => transitions.ApplyWarp(_scene.Player,new Warp(
            _rooms.ActiveGroup,_rooms.CurrentRoom.Id,0,0,0,_rooms.ActiveGroup,target.Room,target.Position,0,WarpDestinationTransition.Fall)),
            () => _scene.Player.ReturnFromGale((int)transitions.WorldToGameplayScreen(_scene.Player.Position).Y));
        _entities.GaleMenuRequested += Menus.Map.OpenGale;
    }
    private void ApplyRequestedWarp(Warp warp)=>Transitions.ApplyWarp(_scene.Player,warp);

    private IEnumerator<byte>? _foregroundGraphicsRefresh;
    internal bool ForegroundGraphicsWaiting => Active && _foregroundGraphicsRefresh is not null;
    internal bool ObjectPassSuspended => Active && (ForegroundGraphicsWaiting || _objects.GraphicsSuspended || _phases.ObjectUpdateSuspended);

    /// <summary>A suspended interaction resumes before the next playtime increment or game-key sample.</summary>
    internal void Advance()
    {
        if (!Active) return;
        _ = Transitions;
        if (!ObjectPassSuspended && _phases.MainThreadRunning && !Menus.Inventory.GameOver)
            MainThreadClock.Advance(_save,_memory);
        try { AdvanceForeground(); }
        finally
        {
            if (Active && _phases.PresentationAllowed && GodotObject.IsInstanceValid(_scene) && !_scene.IsQueuedForDeletion())
            {
                DialogueBox? dialogue = _phases.FrameDialogue;
                if (GodotObject.IsInstanceValid(dialogue)) dialogue!.AdvanceApplicationUpdate();
                _entities.ProjectNativeNpcPositions();
                // preloaded cameras can stay enabled. Only the foreground session selects the current
                // camera.
                if (_scene.RoomCamera.Enabled && !_scene.RoomCamera.IsCurrent()) _scene.RoomCamera.MakeCurrent();
                // native updateAllObjects calls updateCamera only after the object tail.
                // Presentation may still paint while a graphics continuation is pending.
                _phases.ApplyPresentation(_hudBottom(), logicalVisitComplete: !ObjectPassSuspended);
                // mainThreadStart calls drawAllSprites after runGameLogic,
                // including cutscene01's first room-scroll admission.
                if (!ObjectPassSuspended) _entities.ApplyNativeScrollDrawBoundary();
            }
        }
        if (Active) _phases.CompleteFrame();
    }

    private void AdvanceForeground()
    {
        const double delta = FixedUpdateClock.UpdateDelta;
        if (ForegroundGraphicsWaiting)
        {
            if (!_foregroundGraphicsRefresh!.MoveNext())
            {
                _foregroundGraphicsRefresh.Dispose();
                _foregroundGraphicsRefresh = null;
                AdvanceNormalForeground(delta);
            }
            else Transitions.AdvanceRoomArrivalPaletteDuringGraphicsTransfer();
            return;
        }
        if (ObjectPassSuspended)
        {
            _objects.Resume(delta, Transitions);
            return;
        }
        _objects.Cancel();
        if (!Transitions.ScrollActive) Transitions.AdvanceScrollRoomFade();
        GameplayForegroundMode mode = _phases.BeginFrame(delta);
        if (mode == GameplayForegroundMode.Handled) return;
        if (mode == GameplayForegroundMode.Normal)
        {
            // cutscene01 starts with refreshLoadedTreeGfx in both games.
            // A request made by an interaction is not processed until the
            // following main visit; graphics continuations never repeat it.
            // CUTSCENE_CREDITS $0a in both games bypasses the tree-GFX
            // refresh; its pending request remains live until a caller
            // that actually runs refreshLoadedTreeGfx.
            if (_memory.ReadWramByte(NativeCutsceneRequest.IndexAddress) != 0x0a &&
                _memory.ReadField("wLoadedTreeGfxIndex") != 0)
            {
                // refreshObjectGfx_body yields before updateMenus and
                // updateGameKeysPressed; their input is sampled on resume.
                // Room-loading/scrolling cutscene00 owns its waits at the
                // object tail; only stationary cutscene01 suspends here.
                if (_memory.ReadField("wScrollMode") == 1)
                {
                    _foregroundGraphicsRefresh = _entities.RunRoomObjectGraphicsRefresh().GetEnumerator();
                    if (_foregroundGraphicsRefresh.MoveNext())
                    {
                        Transitions.AdvanceRoomArrivalPaletteDuringGraphicsTransfer();
                        return;
                    }
                    _foregroundGraphicsRefresh.Dispose();
                    _foregroundGraphicsRefresh = null;
                }
                else _entities.RefreshRoomObjectGraphicsOwners();
            }
            AdvanceNormalForeground(delta);
        }
        else _objects.Advance(delta, Transitions);
    }

    private void AdvanceNormalForeground(double delta)
    {
        Menus.Collision.Update();
        if (Menus.Spawner.Update()) return;
        Menus.Flags.Update();
        if (Menus.Flags.IsActive || _phases.AdvanceAdditionalMenus(delta)) return;
        if (_phases.PrepareElectricShock(delta)) _scene.Player.AdvanceElectricShock();
        if (Menus.Lifecycle.IsActive) Transitions.HandOffArrivalPaletteToMenu();
        _phases.BeforeMenuUpdate();
        GameplayMenuDispatch dispatch = _phases.PrepareMenus(delta);
        if (Menus.AdvanceNormal(delta,dispatch.Inventory,dispatch.Map,dispatch.LowHealthWarning) || !Active) return;
        GameplayObjectUpdateMode objects = _phases.BeforeObjects(delta);
        if (objects == GameplayObjectUpdateMode.Handled) return;
        if (objects == GameplayObjectUpdateMode.ForegroundOnly) { CompleteObjects(delta); return; }
        _objects.Advance(delta, Transitions);
    }

    private void CompleteObjects(double delta)
    {
        if (!Active) return;
        if (_phases.StatusBarUpdatesAllowed) _status.Update(delta);
        _phases.AfterStatusBar(delta);
        if (Transitions.CompleteCheckpointRoomLoadAfterObjects())
        {
            _phases.AfterObjectCollisions(delta);
            return;
        }
        if (_phases.CutsceneRequestsAllowed && NativeCutsceneRequest.TrySelect(_memory, _phases.SelectRequestedCutscene)) return;
        _phases.AfterCutsceneRequests(delta);
        _transitions?.CompleteWarpRequestAfterObjects();
        if (_phases.ObjectCollisionsAllowed) _entities.ResolvePostObjectCollisions(_scene.Player);
        _phases.AfterObjectCollisions(delta);
        if (_phases.RoomInitializationMayComplete)
            NativeObjectStreamDatabase.For(_rooms.AssetRoot).CompleteRoomInitialization(_memory);
    }

    private void RoomChanged(int group, OracleRoomData room)
    {
        // Debug travel can replace a room while its first object pass waits for graphics.
        if (_objects.GraphicsSuspended) _objects.Cancel();
        _foregroundGraphicsRefresh?.Dispose();
        _foregroundGraphicsRefresh = null;
        SynchronizeHud();
    }

    private void RoomGraphicsLoaded(int group, OracleRoomData room)
    {
        // warps reload after cutscene03's status-gate write; scrolling retains VRAM.
        if (!_entities.ScreenTransitionActive && _transitions?.IsTransitioning != true) ReloadCommonGraphics();
    }

    private void ReloadCommonGraphics() => _status.LoadCommonGraphics(_rooms.CurrentRoom.TilesetFlags);
    private void ApplyScreenWave(int amplitude, int phase) => _scene.RoomView.SetHorizontalWave(amplitude, phase);

    private void SynchronizeHud()
    {
        Hud hud = _scene.Hud;
        hud.MaxHealthQuarters = _inventory.MaxHealthQuarters;
        hud.EquippedA = _inventory.EquippedA; hud.EquippedB = _inventory.EquippedB;
        hud.DungeonIndex = _rooms.CurrentDungeonIndex; hud.TilesetFlags = _rooms.CurrentRoom.TilesetFlags;
        hud.Refresh();
    }

    public void Dispose()
    {
        if (!Active) return;
        Active = false;
        _foregroundGraphicsRefresh?.Dispose();
        _foregroundGraphicsRefresh = null;
        _objects.Cancel();
        _entities.RoomInitialized -= RoomGraphicsLoaded;
        _entities.ScreenWaveRequested -= ApplyScreenWave;
        try
        {
            _scene.TreeExiting -= Dispose;
            Blocks.MessageRequested -= TileInfoRequested;
            Keys.MessageRequested -= TileInfoRequested;
            Keyholes.MessageRequested -= TileInfoRequested;
            Blocks.EnteredHazard -= PushBlockEnteredHazard;
            Blocks.ReleaseRuntime();
            Keys.ReleaseRuntime();
            Keyholes.ReleaseRuntime();
            _entities.DeathRespawnPointRequested -= Checkpoints.RecordCurrentPoint;
            _interactions?.Dispose();
            GroundTreasures.Dispose();
            Menus.Dispose();
            _objects.Cancel();
            _scene.Player.GameOverRequested -= Menus.BeginGameOver;
            if (_transitions is not null) _entities.GaleMenuRequested -= Menus.Map.OpenGale;
            if (_transitions is not null) _entities.RoomWarpRequested -= ApplyRequestedWarp;
            if (_transitions is not null) _transitions.CommonGraphicsReloadRequested -= ReloadCommonGraphics;
            _transitions?.Dispose();
            _inventory.Changed -= SynchronizeHud;
            _entities.EnemyDefeated -= _inventory.RecordEnemyKill;
            _rooms.RoomChanged -= RoomChanged;
            _status.Dispose();
            _entities.Dispose();
        }
        finally { _releaseEntitySound(); }
    }
}

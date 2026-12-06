
namespace Oracles;

// Ages frontend, arrival and controller bindings share the application owner;
// fixed updates, input, RNG and session state stay authoritative in GameRoot.
public partial class GameRoot
{
    private void StartAgesFile(OracleSaveData save, FileEntryRoute route)
    {
        _runtimeState = OracleRuntimeState.CreateInitialized(save.Game);
        if (route == FileEntryRoute.Arrival)
        {
            BeginAgesArrival(save);
            return;
        }
        if (route == FileEntryRoute.Pregame)
        {
            _gameplaySceneResource.BeginPreload();
            if (_newGameIntroScreen is null)
            {
                _newGameIntroScreen = new NewGameIntroScreen
                {
                    AssetRoot = AgesGameContent.AssetRoot,
                    Name = "NewGameIntro",
                    ZIndex = ScreenDrawPriority.FrontendZIndex,
                    Visible = false
                };
                AddChild(_newGameIntroScreen);
            }
            _newGameIntroScreen.Visible = true;
            BeginPregame(_newGameIntroScreen,() => BeginAgesArrival(save));
            // Health restoration has already run; dormant scene construction
            // may now prepare the initialized live file without advancing it.
            if (save.ReadWramByte(AgesWramAddress.wLinkHealth) is > 0 and < 0x80)
                _gameplayPreparation = InitializeGameplaySteps(save,
                    initialRoomLoadKind: InitialRoomLoadKind.LinkSummonedCutscene,
                    prepare: true).GetEnumerator();
            return;
        }

        _loadingSavedGame = true;
        _gameplayPreparation = InitializeGameplaySteps(save,
            forceDeathRespawn: _persistSaveData && !_launchOptions.HasWorldOverride && !_launchOptions.Has("--skip-menu"),
            prepare: true).GetEnumerator();
    }

    private void StartAgesFromGameSelect()
    {
        GameSelectScreen screen = _gameSelect!;
        screen.AgesSelected -= StartAgesFromGameSelect;
        screen.End();
        _gameSelect = null;
        _applicationInput.Clear();
        BeginBootLoading(GetNode<BootLoadingScreen>("%BootLoading"), OracleGame.Ages);
    }

    private void BeginAgesArrival(OracleSaveData save)
    {
        _newGameIntroScreen?.QueueFree();
        _newGameIntroScreen = null;
        _newGameIntro = null;
        if (_gameplayPreparation is not null)
        {
            while (_gameplayPreparation.MoveNext()) { }
            _gameplayPreparation.Dispose();
            _gameplayPreparation = null;
            GameplayPrepared = false;
        }
        else
            InitializeGameplay(save,
                initialRoomLoadKind: InitialRoomLoadKind.LinkSummonedCutscene);

        StartAgesSummon();
    }

    internal void StartAgesSummon() =>
        _arrival = new(_rooms, _player, _roomView, _warpFade, _entities,
            () => Mathf.FloorToInt(_transitions.WorldToGameplayScreen(_player.Position).Y),
            _sound, () => _sound.PlaySound(SoundId.SndSplash));

    private void PlayNayruApproachMusic()
    {
        _sound.PlayMusicIfChanged(SoundId.MusNayru);
        _sound.SetMusicVolume(2);
    }

    internal bool TryDisplayEraInfoAfterInitialRoomLoad(
        InitialRoomLoadKind initialRoomLoadKind) =>
        initialRoomLoadKind switch
        {
            // The original linkSummonedCutscene state 0 loads the arrival room
            // through its own path and never calls checkDisplayEraOrSeasonInfo.
            InitialRoomLoadKind.LinkSummonedCutscene => false,
            InitialRoomLoadKind.Ordinary =>
                _transitions.CheckDisplayEraInfoAfterFullRoomLoad(),
            _ => throw new ArgumentOutOfRangeException(
                nameof(initialRoomLoadKind),
                initialRoomLoadKind,
                "Unknown initial room-load kind.")
        };

    private IEnumerable<bool> CreateControllersSteps()
    {
        var timePortals = new TimePortalDatabase();
        var enemies = EnemyDatabase.For(AgesGameContent.AssetRoot);
        yield return false;
        GameplaySession session = CreateGameplaySession(this,
            owner => owner.BindAgesFactory(NpcDatabase.For(_rooms.AssetRoot), enemies, timePortals, _rooms),
            new GameplayMenuBindings(
                () => _transitions.GameplayMenusAvailable && !DialogueOpen &&
                    !_player.GaleActive && !_player.IsDying && _harp.PlayingInstrument == 0 && !_roomEvents.Active &&
                    !_roomEvents.MenusDisabled && !_entities.PlayerMenusDisabled && !_player.ElectricShockActive,
                () => !IsTransitioning && !DialogueOpen && !_player.GaleActive && !_player.IsDying &&
                    !_roomEvents.Active && !_roomEvents.MenusDisabled,
                FastTravelFromMap, SaveActiveFile, ReturnToTitle,
                RestartGameplayAfterDeath, RefreshDebugCompanionLayout,
                () => !IsTransitioning && !DialogueOpen && !MapMenuOpen &&
                    !InventoryMenuOpen && !_player.GaleActive && !_player.IsDying &&
                    !_player.IsUsingHarp && !_player.ElectricShockActive &&
                    !_roomEvents.Active && !_roomEvents.MenusDisabled &&
                    !_entities.PlayerMenusDisabled && !_gameplayMenus!.KidName.IsActive),
            () => ReleaseGameplayScene(), save => InitializeGameplay(save, forceDeathRespawn:true),
            CanCaptureAgesDebugSavestate,() => _animationTicks,RestoreAgesDebugSavestate);
        yield return false;
        _collision = new RoomCollision(
            _rooms, _entities, _pushBlocks, point => _transitions.HasNeighborFor(point));
        _transitions = new AgesRoomTransitionController(
            _rooms, WarpDatabase.For(AgesGameContent.AssetRoot), _roomView, _scene.RoomLoadReveal,
            _player, _roomCamera,
            _warpFade, _hud, _dialogue, _entities,
            _deathRespawnPoints, _sound, timePortals);
        session.BindTransitions(_transitions);
        _dialogue.SetGameplayCameraYProvider(
            () => -_transitions.WorldToGameplayScreen(Vector2.Zero).Y);
        _transitions.ScrollingTransitionFinished += _ => ApplyDeferredIntroMusic();
        _entities.TimePortalEntered += portal =>
            _transitions.ApplyTimePortalWarp(_player, portal);
        _entities.RoomInitializing += InitializeRoomEntryEffects;
        _entities.RoomInitialized += ApplyRoomMusic;
        _entities.ScreenShakeChanged += offset => _roomCamera.Offset = offset;
        yield return false;
        _entities.RoomTileChanged += _roomView.QueueRedraw;
        _roomEvents = new RoomEventController(
            _rooms, _entities, _transitions, _dialogue, _player, _roomView,
            _transitions.WorldToGameplayScreen, () => (long)_animationTicks,
            _scene.InterfaceLayer, _warpFade, _hud, _inventory, _treasures,
            _sound, _roomCamera, deferPreparation: true);
        _roomEvents.SetFileActions(SaveActiveFile,()=>_nativeResetRequested=true);
        foreach (bool step in _roomEvents.PrepareResources())
            yield return step;
        _npcInteractionScripts = new AgesNpcInteractionScripts(
            _rooms, _entities, _dialogue, _treasures, _entities.FamilyStateResolver,
            _inventory, () => _statusBar.DisplayedRupees == _inventory.Rupees,
            () => _roomView.QueueRedraw());
        _interactions = session.BindInteractions(_npcInteractionScripts, _roomEvents.InteractionHandlers);
        yield return false;
        _entities.DungeonEntranceTriggered += (_, message) =>
        {
            _interactions.ShowRoomInteractionMessage(message, _player);
            _deathRespawnPoints.RecordCurrentPoint();
        };
        _transitions.ScreenTransitionsDisabledSource = () =>
            _roomEvents.ScreenTransitionsDisabled ||
            _entities.ScreenTransitionsDisabled;
        _transitions.AllScreenTransitionsDisabledSource = () =>
            _roomEvents.AllScreenTransitionsDisabled;
        _keyholes.SetEventHandler(
            _roomEvents.SupportsOverworldKeyhole,
            _roomEvents.TriggerOverworldKeyhole);
        _entities.NonInteractionObjectsDisabledSource = () => _roomEvents.FreezesNonInteractionObjects;
        _entities.CameraUpdatesDisabledSource = () => _roomEvents.CameraUpdatesDisabled;
        _entities.PartPhaseUpdate = _roomEvents.UpdatePartPhase;
        _entities.InteractionPhaseUpdate = _roomEvents.UpdateInteractionPhase;
        _entities.InitializedObjectsDisabledSource = () => _transitions.AwaitingLinkWarpState;
        _entities.TextAllowsScriptSource = () => _dialogue.AllowsNativeScriptCommands ||
            (_runtimeState.ReadWramByte(AgesWramAddress.wTextIsActive) & 0x80) != 0;
        _entities.FloorToggle = new DungeonToggleController(_rooms, _runtimeState, _entities,
            _sound.PlaySound, () => (long)_animationTicks);
        var seeds = new SeedSatchelDatabase(_rooms.AssetRoot);
        _seedShooter = new SeedShooterController(_inventory, _entities, seeds, _rooms, _sound.PlaySound);
        _entities.SwitchHook = new SwitchHookController(_scene.WorldRoot, _rooms, _entities, _sound.PlaySound,
            () => (long)_animationTicks, _combat.SpawnBreakEffect, () => _pushBlocks.Active);
        _entities.Somaria = new SomariaController(_scene.WorldRoot,_rooms,_entities,_sound.PlaySound);
        _harp = new HarpController(
            _rooms, _entities, _transitions, _interactions, _sound);
        yield return false;
        _playerWorld = new AgesPlayerWorld(
            _transitions, _interactions, _collision, _keyholes,
            _combat, _entities,
            _seedShooter, _harp, _roomEvents,
            _inventory, _sound, () => _debugCollision.CollisionsDisabled, _rooms, _scene);
        _terrain = _playerWorld.Terrain;
        _roomEvents.SetBraceletActions(
            discard => _bracelet.Interrupt(_player, discard),
            () => _bracelet.Update(
                _player,
                Vector2.Zero,
                primaryHeld: false,
                secondaryHeld: false,
                itemButtonJustPressed: false));
        _bracelet.TileLifted += _roomEvents.NotifyBraceletTileLifted;
        _bracelet.TileLiftCompleted +=
            _roomEvents.NotifyBraceletTileLiftCompleted;
        _ringMenu = new RingMenuController(
            _ringMenuScreen, _dialogue, _menuLifecycle, _inventory, _saveData,
            _treasures, _roomEvents.Get<VasuShopEvent>().Database, _sound.PlaySound,
            () => _statusBar.LoadCommonGraphics(_rooms.CurrentRoom.TilesetFlags));
        _roomEvents.SetRingMenuOpener(_ringMenu.Open);
        _roomEvents.Get<VasuShopEvent>().SetRingMenuCancellation(_ringMenu.CancelOwner);
        _secretEntry = new SecretEntryController(
            _scene.InterfaceLayer, _menuLifecycle, _saveData, _inventory, _sound.PlaySound);
        _roomEvents.SetSecretMenuOpener(_secretEntry.Open);
        _npcInteractionScripts.OpenFaroreSecretMenu = _secretEntry.OpenAnyShortSecret;
        _secretList = new SecretListController(_scene.SecretListScreen, _menuLifecycle, _saveData, _sound.PlaySound);
        _npcInteractionScripts.OpenSecretList = _secretList.Open;
        _npcInteractionScripts.OpenKidName = _gameplayMenus!.KidName.Open;
        _npcInteractionScripts.FaroreTransitions = _transitions;
        _roomEvents.Get<VasuShopEvent>().SetRingSecretMenuOpener(_secretEntry.OpenRingSecret);
        _roomEvents.Get<VasuShopEvent>().SetRingSecretMenuCancellation(_secretEntry.CancelOwner);
    }
}

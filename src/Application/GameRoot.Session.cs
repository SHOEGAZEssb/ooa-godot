namespace Oracles;

public partial class GameRoot
{
    internal GameplaySceneGraph _scene = null!;
    internal RoomSession _rooms = null!;
    internal RoomEntityManager _entities = null!;
    internal InventoryState _inventory = null!;
    internal TreasureDatabase _treasures = null!;
    internal OracleSaveData _saveData = null!;
    internal Godot.Label _roomDebug => _scene.RoomDebug;
    private NewGameIntroController? _newGameIntro;
    private NewGameIntroScreen? _newGameIntroScreen;
    internal StatusBarController _statusBar => _gameplaySession!.StatusBar;
    internal DebugObjectSpawnerController _debugObjectSpawner => _gameplayMenus!.Spawner;
    public bool IsTransitioning => _gameplayMenus?.TransitionActive ?? false;
    public bool DialogueOpen => _gameplaySession is { Active: true } && _scene.Dialogue.IsOpen;

    private void StartSelectedFile(int slot, OracleSaveData save)
    {
        _activeSaveSlot = slot;
        _saveData = save;
        _sound.RestartSound();
        FileEntryRoute route = GameplayInitialization.SelectFileEntry(save);
        // checkpoint initialization has its own main-thread visit. Other
        // entry routes still consume the first visit during frontend handoff.
        if (route != FileEntryRoute.Checkpoint) _saveData.AdvancePlaytime();
        _saveData.ResetHealthIfDepleted();
        _applicationInput.Clear();
        _mainMenuScreen?.QueueFree();
        _mainMenuScreen = null;
        _mainMenu = null;
        if (save.Game == OracleGame.Seasons) StartSeasonsGameplay(save);
        else StartAgesFile(save, route);
    }

    private void BeginPregame(NewGameIntroScreen screen, System.Action complete)
    {
        _newGameIntroScreen = screen;
        screen.Dialogue.ApplicationUpdateOwned = true;
        screen.Dialogue.MessageSpeed = _saveData.TextSpeed;
        screen.Dialogue.SetLinkNameProvider(() => _saveData.LinkName);
        _newGameIntro = new(screen,() =>
        {
            complete();
            _newGameIntro = null; _newGameIntroScreen = null;
        },_sound,initializing:true,() => _saveData.ReadField("wPlaytimeCounter"));
    }

    private void CreateGameplayRoom(IRoomContent content, int group, int room,
        Func<long> animationTick, Action resetAnimationTick, bool countAsRoomEntry, Func<byte>? toggleState = null)
    {
        var rooms = new RoomSession(content, group, room, animationTick, resetAnimationTick,
            _saveData, _runtimeState, countAsRoomEntry, toggleState);
        _rooms = rooms;
        _treasures = TreasureDatabase.For(content.AssetRoot);
        _inventory = new InventoryState(_treasures, _saveData, () => rooms.CurrentDungeonIndex, _runtimeState);
    }

    private GameplaySession CreateGameplaySession<T>(T phases, Func<RoomEntityManager, IRoomEntityFactory> createFactory,
        GameplayMenuBindings menus, Action release, Action<OracleSaveData> restore, Func<bool> canCapture,
        Func<double> animationTicks, Func<DebugSavestateData, DebugCommandResult> restoreDebug)
        where T : IGameplayForegroundPhases, IGameplayObjectPhases
    {
        RoomSession rooms = _rooms;
        var entities = new RoomEntityManager(_scene.WorldRoot, rooms.AssetRoot, createFactory, _random,
            rooms.SaveData, rooms.RuntimeState, _inventory, _treasures, ItemDropDatabase.For(rooms.AssetRoot),
            rooms.AnimationTick);
        var session = new GameplaySession(_scene, rooms, entities, _inventory, _sound, menus,
            phases, phases, () => _presentationSettings.HudBottom);
        _gameplaySession?.Dispose();
        _entities = entities;
        _gameplaySession = session;
        _canCaptureDebugState = canCapture; _debugAnimationTicks = animationTicks; _restoreDebugState = restoreDebug;
        _debugSavestateStatus = string.Empty; _debugSavestateStatusFrames = 0;
        BindGameplayMenus(session.Menus,release,restore);
        return session;
    }

    private void AdvancePregameFrame()
    {
        if (_newGameIntro is { GraphicsLoadPending: true })
        {
            _newGameIntro.CompleteGraphicsLoad();
            return;
        }
        MainThreadClock.Advance(_saveData,_runtimeState);
        Stage previous = _newGameIntro!.CurrentStage;
        _newGameIntro.Update(FixedUpdateClock.UpdateDelta);
        if (previous == Stage.PostVanish && _newGameIntro?.CurrentStage == Stage.RestartGame)
            _saveData.SetGlobalFlag(_newGameIntro.Record.LinkSummonedFlag);
        _newGameIntroScreen?.Dialogue.AdvanceApplicationUpdate();
    }
}

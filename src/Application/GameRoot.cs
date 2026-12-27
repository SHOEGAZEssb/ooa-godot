using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace Oracles;

/// <summary>
/// Schedules frontend and gameplay on one update clock with a shared input buffer, RNG and sound engine.
/// </summary>
public partial class GameRoot : Node2D
{
    private sealed record PreparedBootData(string[] Images, Action Install);
    private readonly GameplayScriptResources _gameplayScriptResources = new();
    private readonly ApplicationFixedUpdateScheduler _applicationUpdates = new();
    private readonly ApplicationInputBuffer _applicationInput = new();
    internal OracleGame _selectedGame = OracleGame.Ages;
    private string AssetRoot => OracleAssetPack.ForGame(_selectedGame);
    internal ApplicationFixedUpdateScheduler ApplicationUpdates => _applicationUpdates;
    internal ApplicationInputBuffer ApplicationInput => _applicationInput;
    private bool _debugFastForward;
    private BootLoadingScreen? _bootLoading;
    internal GameSelectScreen? _gameSelect;
    private readonly Queue<System.Func<IEnumerator<bool>?>> _bootTasks = new();
    private IEnumerator<bool>? _bootResourceSteps;
    private int _bootCompletedTasks;
    private int _bootTaskCount;
    private int _bootHostFrames;
    private bool _bootFinishing;
    private const double BootWorkBudgetMilliseconds = 10;
    private CancellationTokenSource? _bootCancellation;
    private Task<PreparedBootData>? _bootDataTask;
    internal OracleSoundEngine _sound = null!;
    internal MainMenuController? _mainMenu;
    internal MainMenuScreen? _mainMenuScreen;
    private LaunchOptions _launchOptions = null!;
    internal OracleRuntimeState _runtimeState = null!;
    internal OracleRandom _random = null!;
    private bool _persistSaveData;
    internal readonly PresentationSettings _presentationSettings = new();
    private int _activeSaveSlot;
    internal int _saveWriteRequests;

    public override void _EnterTree()
    {
        OracleGraphicsCache.ApplicationEnteredTree();
        var sound = GetNodeOrNull<OracleSoundEngine>("%SoundEngine") ?? GetNodeOrNull<OracleSoundEngine>("SoundEngine");
        sound?.SelectContent(new OracleSoundData(OracleAssetPack.ForGame(_selectedGame)));
    }

    public override void _ExitTree()
    {
        StopTasReplay();
        _gameplaySession?.Dispose();
        _preparedGameplayScene?.Free();
        _preparedGameplayScene = null;
        _preparedSeasonsGameplay?.Free();
        _preparedSeasonsGameplay = null;
        _bootCancellation?.Cancel();
        _bootCancellation?.Dispose();
        _bootResourceSteps?.Dispose();
        _gameplayPreparation?.Dispose();
        // stopping play must leave uncommitted WRAM changes off disk.
        OracleGraphicsCache.ApplicationExitedTree();
        _gameplayScriptResources.Clear();
    }

    public override void _Ready()
    {
        _launchOptions = new LaunchOptions();
        if (_launchOptions.Has("--validate") && GetType() == typeof(GameRoot))
        {
            GetTree().CallDeferred(
                SceneTree.MethodName.ChangeSceneToFile,
                "res://validation/validation.tscn");
            return;
        }
        _persistSaveData = _tasLive is null && !_launchOptions.Has("--validate") &&
            !Array.Exists(OS.GetCmdlineUserArgs(), arg => arg.StartsWith("--tas-input=", StringComparison.Ordinal));
        if (_persistSaveData)
            _presentationSettings.Load();
        _sound = GetNodeOrNull<OracleSoundEngine>("%SoundEngine") ??
            GetNodeOrNull<OracleSoundEngine>("SoundEngine") ??
            throw new InvalidOperationException(
                "The game scene is missing its required SoundEngine node.");
        _sound.ApplicationUpdateOwned = true;
        _random = new OracleRandom();
        if (TryStartTasReplay()) return;

        if (_launchOptions.ShowMainMenu)
        {
            BeginGameSelect(GetNode<GameSelectScreen>("%GameSelect"));
            return;
        }

        StartDirectGameplay(_launchOptions);
    }

    internal void StartDirectGameplay(LaunchOptions options)
    {
        _launchOptions = options;
        _selectedGame = options.DirectGame;
        _activeSaveSlot = 0;
        if (_sound.Data.Game != _selectedGame)
            _sound.SelectContent(new OracleSoundData(AssetRoot));
        OracleSaveData save = _persistSaveData
            ? OracleSaveStore.LoadOrCreate(OracleSaveStore.PathForSlot(0, _selectedGame), _selectedGame)
            : OracleSaveData.CreateStandardGame(_selectedGame);
        if (_selectedGame == OracleGame.Ages) InitializeGameplay(save);
        else StartSeasonsGameplay(save, directRoom: (options.StartingGroup, options.StartingRoom));
        if (_gameplaySession is { Active: true } session)
            GD.Print($"Gameplay session ready for {session.Rooms.RuntimeState.Game}.");
    }

    public override void _Input(InputEvent @event)
    {
        if (_tasLive is not null || _tasReplay is not null || _gameSelect is not null || _bootLoading is not null || _loadingSavedGame) return;
        if (@event is InputEventKey
            {
                PhysicalKeycode: Key.F5, Pressed: true, Echo: false,
                CtrlPressed: false, AltPressed: false, MetaPressed: false,
                ShiftPressed: false
            })
        {
            _debugFastForward = !_debugFastForward;
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_gameplayMenus?.HandleInput(@event) == true)
        {
            GetViewport().SetInputAsHandled();
            return;
        }
        HandleGameplayDebugInput(@event);
    }

    internal void BeginGameSelect(GameSelectScreen screen)
    {
        _gameSelect = screen;
        _applicationInput.Clear();
        screen.AgesSelected += StartAgesFromGameSelect;
        screen.SeasonsSelected += StartSeasonsFromGameSelect;
        screen.SoundRequested += PlayGameSelectSound;
        screen.Options.SoundRequested += PlayGameSelectSound;
        screen.Options.Configure(LoadFileSlot, StoreFileSlot);
        screen.Begin();
    }

    private void PlayGameSelectSound(int sound)
    {
        OracleGame game = _gameSelect!.SelectedGame;
        if (_sound.Data.Game != game)
            _sound.SelectContent(new OracleSoundData(OracleAssetPack.ForGame(game)));
        // bank2.s:fileSelectSetCursor / fileSelectMode1 use $84 / $56.
        _sound.PlaySound(sound);
    }


    internal void BeginBootLoading(BootLoadingScreen screen, OracleGame game)
    {
        if (_bootLoading is not null)
            throw new InvalidOperationException("Boot loading is already active.");
        _selectedGame = game;
        _bootLoading = screen;
        _bootHostFrames = 0;
        _bootCompletedTasks = 0;
        _bootFinishing = false;
        // allocate before the first loading frame to avoid a registration stall. Defer tree entry and save
        // binding until selection.
        if (game == OracleGame.Ages)
            AllocateAgesBootHierarchy();
        else
            AllocateSeasonsBootHierarchy();
        screen.Begin(game);
        _bootCancellation = new CancellationTokenSource();
        CancellationToken cancellation = _bootCancellation.Token;
        _bootDataTask = Task.Run(() =>
        {
            string[] images = OracleAssetCache.Preload(OracleAssetPack.ForGame(game), cancellation);
            cancellation.ThrowIfCancellationRequested();
            if (game == OracleGame.Seasons)
            {
                return PrepareSeasonsBootData(images);
            }
            return PrepareAgesBootData(images);
        }, cancellation);
        if (game == OracleGame.Ages) _gameplaySceneResource.BeginPreload();
        // warm retained resources only. File selection creates the live session.
        _bootTasks.Enqueue(() => _gameplayScriptResources.Prepare().GetEnumerator());
        _bootTasks.Enqueue(() => PrepareBootSources().GetEnumerator());
        if (game == OracleGame.Seasons)
            _bootTasks.Enqueue(() => _preparedSeasonsGameplay!.PrepareResources().GetEnumerator());
        else
        {
            QueueAgesBootPresentation();
        }
        QueueFrontendPresentation(game);
        _bootTasks.Enqueue(() =>
        {
            _mainMenuScreen = new MainMenuScreen
                { Name = "MainMenu", ZIndex = ScreenDrawPriority.FrontendZIndex, Visible = false, DeferPreparation = true,
                    AssetRoot = OracleAssetPack.ForGame(game) };
            AddChild(_mainMenuScreen);
            return _mainMenuScreen.PrepareResources().GetEnumerator();
        });
        if (game == OracleGame.Ages) QueueAgesNewGamePresentation();
        _bootTaskCount = _bootTasks.Count;
    }

    private IEnumerable<bool> PrepareBootSources()
    {
        Task<PreparedBootData> task = _bootDataTask!;
        while (!task.IsCompleted) yield return true;
        PreparedBootData prepared = task.GetAwaiter().GetResult();
        prepared.Install();
        string[] images = prepared.Images;
        for (int index = 0; index < images.Length; index++)
        {
            _ = OracleGraphicsCache.LoadImage(images[index]);
            _bootLoading!.SetProgress((_bootCompletedTasks + (index + 1.0f) / images.Length) / _bootTaskCount);
            yield return false;
        }
    }

    private void AdvanceBootLoading(double delta)
    {
        BootLoadingScreen screen = _bootLoading!;
        screen.AdvancePresentation(delta);
        // give the vignette a rendered frame before executing resource work.
        if (++_bootHostFrames < 2) return;
        // budget elapsed time between atomic Godot calls. Counting assets wastes frames on tiny images.
        long started = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(started).TotalMilliseconds < BootWorkBudgetMilliseconds)
        {
            if (_bootResourceSteps is not null)
            {
                if (_bootResourceSteps.MoveNext())
                {
                    // prepare scripts while the worker reads the pack, then yield if it is still busy.
                    if (_bootResourceSteps.Current) return;
                    continue;
                }
                _bootResourceSteps.Dispose();
                _bootResourceSteps = null;
                screen.SetProgress((float)++_bootCompletedTasks / _bootTaskCount);
                continue;
            }
            if (!_bootTasks.TryDequeue(out var prepare)) break;
            _bootResourceSteps = prepare();
            if (_bootResourceSteps is null)
                screen.SetProgress((float)++_bootCompletedTasks / _bootTaskCount);
        }
        if (_bootResourceSteps is not null || _bootTasks.Count != 0) return;
        if (!_bootFinishing)
        {
            _bootFinishing = true;
            screen.Finish();
        }
        if (!screen.Finished) return;
        screen.End();
        _bootLoading = null;
        _applicationInput.Clear();
        StartFrontendController(startAtTitle: false);
    }


    public override void _Process(double delta)
    {
        if (_tasLive is not null) return;
        if (_tasReplay is not null)
        {
            AdvanceTasReplay();
            return;
        }
        if (_bootLoading is not null)
        {
            _sound.AdvancePresentation(delta);
            AdvanceBootLoading(delta);
            return;
        }
        _applicationInput.CaptureHostFrame();
        // debug speed scales the update count. Each step retains its 1/60 delta, input edges and subsystem
        // order.
        double elapsed = delta * (_debugFastForward ? 4 : 1);
        _applicationUpdates.Advance(elapsed, AdvanceApplicationUpdate);
        AdvanceGameplayPreparation();
    }

    internal void AdvanceApplicationUpdate() => AdvanceApplicationUpdate(null);

    private void AdvanceApplicationUpdate(Action? observeEntry)
    {
        Input.BeginOriginalUpdate(_applicationInput.ConsumeOriginalUpdate());
        try
        {
            TryResetAtPhysicalPoll();
            // The thread entry follows physical polling and a possible reset,
            // just as bank0._mainLoop selects the new intro thread.
            observeEntry?.Invoke();
            AdvanceApplicationState();
            _sound.AdvanceApplicationUpdate();
        }
        finally
        {
            Input.EndOriginalUpdate();
        }
    }

    private void AdvanceApplicationState()
    {
        const double delta = FixedUpdateClock.UpdateDelta;
        if (_gameSelect is not null)
        {
            _gameSelect.AdvanceFrame();
            return;
        }
        if (_bootLoading is not null) return;
        if (_loadingSavedGame) return;
        if (_frontendIntro is not null) { _frontendIntro.Update(delta); return; }
        if (_mainMenu is not null) { _mainMenu.Update(delta); return; }
        if (_newGameIntro is not null) { AdvancePregameFrame(); return; }
        AdvanceDebugSavestateStatus(delta);
        _gameplaySession?.Advance();
        // This label is presentation-only and no display frame is requested.
        if (_tasReplay is not { DisplayFrames: false }) UpdateRoomDebugLabel();
    }

    // file selection and gameplay commit through the same store, including on hosts with isolated saves.
    protected virtual OracleSaveData? LoadFileSlot(int slot) => LoadFileSlot(slot, _selectedGame);
    internal virtual OracleSaveData? LoadFileSlot(int slot, OracleGame game) =>
        _tasReplay is { } replay ? replay.Load(game, slot) : OracleSaveStore.LoadSlot(slot, game);
    protected virtual SaveResult StoreFileSlot(int slot, OracleSaveData save) =>
        _tasReplay is { } replay ? replay.Store(slot, save) : OracleSaveStore.SaveSlot(slot, save);
    protected virtual void EraseFileSlot(int slot)
    {
        if (_tasReplay is { } replay) replay.Erase(_selectedGame, slot);
        else OracleSaveStore.EraseSlot(slot, _selectedGame);
    }
}

internal enum InitialRoomLoadKind
{
    Ordinary,
    LinkSummonedCutscene
}

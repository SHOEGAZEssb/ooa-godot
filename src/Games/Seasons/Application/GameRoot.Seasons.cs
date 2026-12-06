
namespace Oracles;

public partial class GameRoot
{
    internal SeasonsGameplaySession? _seasonsGameplay;
    private SeasonsGameplaySession? _preparedSeasonsGameplay;
    private void StartSeasonsFromGameSelect()
    {
        GameSelectScreen screen = _gameSelect!;
        screen.AgesSelected -= StartAgesFromGameSelect;
        screen.SeasonsSelected -= StartSeasonsFromGameSelect;
        screen.End(); _gameSelect = null; _applicationInput.Clear();
        if (_sound.Data.Game != OracleGame.Seasons)
            _sound.SelectContent(new OracleSoundData(SeasonsGameContent.AssetRoot));
        BeginBootLoading(GetNode<BootLoadingScreen>("%BootLoading"), OracleGame.Seasons);
    }

    private void StartSeasonsGameplay(OracleSaveData save, DebugSavestateData? debugSavestate = null)
    {
        if (save.Game != OracleGame.Seasons || save.IsLinkedGame)
            throw new NotSupportedException("Seasons content requires a standard Seasons file; linked-game opening content is not bound.");
        _seasonsGameplay = _preparedSeasonsGameplay ?? GD.Load<PackedScene>("res://scenes/seasons/gameplay.tscn").Instantiate<SeasonsGameplaySession>();
        _preparedSeasonsGameplay = null;
        SeasonsGameplaySession session = _seasonsGameplay;
        AddChild(session);
        _scene = session;
        if (!session.ResourcesPrepared) foreach (bool _ in session.PrepareResources()) { }
        _saveData = save;
        _runtimeState = OracleRuntimeState.CreateInitialized(save.Game);
        if (debugSavestate is null) GameplayInitialization.RestoreCheckpoint(save, _runtimeState);
        else debugSavestate.RestoreRuntimeState(_runtimeState);
        FileEntryRoute entry = debugSavestate is null ? GameplayInitialization.SelectFileEntry(save) : FileEntryRoute.Checkpoint;
        int group = debugSavestate?.Group ?? save.RespawnGroup;
        int room = debugSavestate?.Room ?? save.RespawnRoom;
        if (!session.World.HasRoom(group, room))
            throw new NotSupportedException($"bank1.initializeGame: Seasons checkpoint ${group:x2}:${room:x2} has no imported room content.");
        CreateGameplayRoom(new SeasonsRoomContent(session.World), group, room,
            () => session.AnimationTicks, () => session.AnimationTicks = 0, countAsRoomEntry: false);
        if (debugSavestate is not null)
        {
            session.AnimationTicks = checked((int)debugSavestate.AnimationTicks);
            _rooms.CurrentRoom.UpdateAnimation(session.AnimationTicks);
        }
        GameplaySession engine = CreateGameplaySession(session, owner => new SeasonsRoomEntityFactory(session, owner, _rooms),
            new GameplayMenuBindings(
                () => session.MenuOpeningAvailable, () => session.DebugOpeningAvailable,
                session.DebugTravel, SaveActiveFile, ReturnSeasonsToTitle, RestartGameplayAfterDeath,
                () => session.DebugTravel(session.Rooms.ActiveGroup, session.RoomId),
                () => session.DebugOpeningAvailable && session.MenuOpeningAvailable && session.CallsOrdinaryGameplay),
            ReleaseSeasonsGameplay, checkpoint => StartSeasonsGameplay(checkpoint),
            () => session.CanCaptureDebugState,() => session.AnimationTicks,RestoreSeasonsDebugSavestate);
        session.BindControllers(engine);
        session.EnterFile(entry, BeginPregame, debugSavestate);
    }

    private void RestoreSeasonsDebugSavestate(DebugSavestateData state)
    {
        OracleSaveData save = state.CreateSaveData();
        if (GameplayInitialization.SelectFileEntry(save) != FileEntryRoute.Checkpoint || !save.HasGlobalFlag(GlobalFlag.IntroDone) ||
            state.AnimationTicks > int.MaxValue || state.AnimationTicks != Math.Truncate(state.AnimationTicks))
            throw new ArgumentException("Seasons debug states require a completed opening and a native room-animation counter.",nameof(state));
        ReleaseSeasonsGameplay();
        _sound.RestartSound();
        _random = new OracleRandom();
        StartSeasonsGameplay(save,state);
    }

    private void ReleaseSeasonsGameplay()
    {
        _newGameIntro = null; _newGameIntroScreen = null;
        _gameplaySession = null;
        if (_seasonsGameplay is not null)
        {
            _seasonsGameplay.ReleaseRuntime();
            _seasonsGameplay.QueueFree();
        }
        _seasonsGameplay = null;
    }

    private void ReturnSeasonsToTitle()
    {
        ReleaseSeasonsGameplay();
        _sound.RestartSound();
        StartFrontend(startAtTitle: true);
    }

    private void AllocateSeasonsBootHierarchy() =>
        _preparedSeasonsGameplay = GD.Load<PackedScene>("res://scenes/seasons/gameplay.tscn").Instantiate<SeasonsGameplaySession>();

    private static PreparedBootData PrepareSeasonsBootData(string[] images) => new(images, static () => { });
}

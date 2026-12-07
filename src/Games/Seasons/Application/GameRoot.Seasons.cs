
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

    private void StartSeasonsGameplay(OracleSaveData save, DebugSavestateData? debugSavestate = null, (int Group, int Room)? directRoom = null)
    {
        if (save.Game != OracleGame.Seasons) throw new ArgumentException("Expected a Seasons file.", nameof(save));
        FileEntryRoute entry = debugSavestate is null && directRoom is null
            ? GameplayInitialization.SelectFileEntry(save) : FileEntryRoute.Checkpoint;
        if (save.IsLinkedGame && entry != FileEntryRoute.Checkpoint)
            throw new NotSupportedException("Seasons linked-game opening content is not bound.");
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
        int group = directRoom?.Group ?? debugSavestate?.Group ?? save.RespawnGroup;
        int room = directRoom?.Room ?? debugSavestate?.Room ?? save.RespawnRoom;
        if (!session.World.HasRoom(group, room))
            throw new NotSupportedException($"bank1.initializeGame: Seasons checkpoint ${group:x2}:${room:x2} has no imported room content.");
        var content = new SeasonsRoomContent(session.World);
        if (directRoom.HasValue && content.PrepareDebugDestination(group, room, save, _runtimeState).RejectionReason is { } reason)
            throw new NotSupportedException(reason);
        CreateGameplayRoom(content, group, room,
            () => session.AnimationTicks, () => session.AnimationTicks = 0, countAsRoomEntry: false);
        if (debugSavestate is not null)
        {
            session.AnimationTicks = checked((int)debugSavestate.AnimationTicks);
            _rooms.CurrentRoom.UpdateAnimation(session.AnimationTicks);
        }
        GameplaySession engine = CreateGameplaySession(session, owner => new SeasonsRoomEntityFactory(session, owner, _rooms),
            new GameplayMenuBindings(
                () => session.MenuOpeningAvailable, () => session.DebugOpeningAvailable,
                SaveActiveFile, ReturnSeasonsToTitle, RestartGameplayAfterDeath,
                () => session.CallsOrdinaryGameplay && !session.Interactions.DialogueOpen),
            ReleaseSeasonsGameplay, checkpoint => StartSeasonsGameplay(checkpoint),
            () => session.CanCaptureDebugState,() => session.AnimationTicks,RestoreSeasonsDebugSavestate);
        session.BindControllers(engine);
        session.EnterFile(entry, BeginPregame, debugSavestate, directRoom.HasValue);
    }

    private DebugCommandResult RestoreSeasonsDebugSavestate(DebugSavestateData state)
    {
        OracleSaveData save = state.CreateSaveData();
        if (!SeasonsGameplaySession.SupportsDebugCheckpoint(save, state.Group, state.Room))
            return DebugCommandResult.Rejected("Seasons debug states require a reconstructible checkpoint.");
        if (state.AnimationTicks > int.MaxValue || state.AnimationTicks != Math.Truncate(state.AnimationTicks))
            return DebugCommandResult.Rejected("Seasons debug states require a native room-animation counter.");
        var memory = new OracleRuntimeState(save.Game);
        state.RestoreRuntimeState(memory);
        int season = memory.ReadField("wRoomStateModifier");
        if (!_seasonsGameplay!.World.HasRoom(state.Group, state.Room, season))
            return DebugCommandResult.Rejected($"Seasons debug room ${state.Group:x2}:${state.Room:x2} has no imported modifier ${season:x2}.");
        ReleaseSeasonsGameplay();
        _sound.RestartSound();
        _random = new OracleRandom();
        StartSeasonsGameplay(save,state);
        return DebugCommandResult.Success;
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

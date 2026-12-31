namespace Oracles;

// bank1.linkSummonedCutscene and common specialObjects/link.s:warpTransitionB.
internal sealed class LinkSummonedArrival
{
    private readonly RoomSession _rooms;
    private readonly Player _link;
    private readonly RoomView _view;
    private readonly ColorRect _fade;
    private readonly RoomEntityManager _entities;
    private readonly Func<int> _screenY;
    private readonly Action _land;
    private readonly int _waveLength;
    internal int Tick { get; private set; }
    internal bool InitializingRoom => Tick == NewGameIntroController.ArrivalFadeWaitFrames + _waveLength;
    internal bool VisitingRoom { get; private set; }
    // Link's physical object is created at the waveform midpoint, not
    // when the host constructs the hidden Player node.
    internal bool LinkObjectAllocated => Tick >=
        NewGameIntroController.ArrivalFadeWaitFrames + _waveLength / 2;

    internal LinkSummonedArrival(RoomSession rooms, Player link, RoomView view, ColorRect fade,
        RoomEntityManager entities, Func<int> screenY, OracleSoundEngine sound, Action land)
    {
        _rooms = rooms; _link = link; _view = view; _fade = fade;
        _entities = entities; _screenY = screenY; _land = land;
        _waveLength = NewGameIntroDatabase.For(rooms.AssetRoot).Record.SummonFrames;
        // linkSummonedCutscene state zero loads the room, not host preparation.
        rooms.CurrentRoom.PublishNativeCollisionPadding(rooms.RuntimeState);
        rooms.RuntimeState.SetField("wScrollMode", 1);
        rooms.RuntimeState.SetWramByte(NativeCutsceneRequest.IndexAddress, 1);
        sound.PlaySound(SoundId.SndWarpStart);
        fade.Color = Colors.White;
        view.SetHorizontalWave(0xff, 0);
        link.StageCheckpointLinkAllocation();
        link.Hide();
        link.SetPhysicsProcess(false);
        link.SetProcess(false);
    }

    // the two room updates following the wave run the normal object dispatcher.
    internal bool Advance()
    {
        if (VisitingRoom) return false;
        if (InitializingRoom)
        {
            Tick++;
            _rooms.RuntimeState.SetWramByte(NativeCutsceneRequest.IndexAddress, 0);
            _rooms.RuntimeState.SetField("wDisabledObjects", 0);
            _rooms.SaveData.SetGlobalFlag(NewGameIntroDatabase.For(_rooms.AssetRoot).Record.PregameIntroDoneFlag);
            _entities.LoadRoom(_rooms.ActiveGroup, _rooms.CurrentRoom,
                EnemyPlacementContext.Warp(_rooms.CurrentRoom.GetPackedPosition(_link.Position)));
            VisitingRoom = true;
            return false;
        }
        Tick++;
        const int fadeTicks = NewGameIntroController.ArrivalFadeWaitFrames;
        if (Tick <= fadeTicks)
        {
            _view.SetHorizontalWave(0xff, Tick);
            _fade.Color = new(1, 1, 1, 1 - Math.Min(32, (Tick + 1) / 2) / 32f);
            if (Tick == fadeTicks)
            {
                _rooms.RuntimeState.SetField("wDisabledObjects", 0x81);
                _rooms.RuntimeState.SetWramByte(NativeCutsceneRequest.IndexAddress, 2);
            }
            return true;
        }
        int wave = Tick - fadeTicks;
        _view.SetHorizontalWave(Math.Max(0, 0xff - wave * 2), Tick);
        if (wave == _waveLength / 2)
        {
            _link.AllocateNativeCutsceneLink();
            _link.BeginNewGameSlowFall(Player.NewGameSlowFallInitialZ(_screenY()), nativeSummon: true);
        }
        else if (_link.IsNewGameSlowFalling && _link.AdvanceNewGameSlowFall())
            _land();
        // The native cutscene's updateAllObjects still runs its graphics
        // tail after Ages' landing selects WALK, including the masked wait.
        if (_link.NativeSummonedWarpRegistersRetained && !_link.IsNewGameSlowFalling)
            _link.PublishNativeWalkAnimation();
        if (wave == _waveLength)
        {
            _view.ClearHorizontalWave();
            _link.SetPhysicsProcess(true);
            _link.SetProcess(true);
        }
        return true;
    }

    internal void RecordVisit()
    {
        _rooms.MarkCurrentRoomVisited();
        _rooms.RuntimeState.SetWramByte(NativeCutsceneRequest.IndexAddress, 1);
    }
}

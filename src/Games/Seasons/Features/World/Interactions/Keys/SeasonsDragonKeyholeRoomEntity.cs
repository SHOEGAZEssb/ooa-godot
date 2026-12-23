namespace Oracles;

// miscellaneous1.s:d4KeyHole keeps its slot through the view of the entrance.
internal sealed class SeasonsDragonKeyholeRoomEntity(SeasonsGameplaySession session,
    SeasonsTalkNpcDatabase data, NativeObjectInstruction source) : SeasonsKeyholeRoomEntity(session, source),
    IScrollPersistentRoomEntity, IUpdatesDuringRoomEntityFreeze, IUpdatesDuringDialogueRoomEntity
{
    internal const int Keyhole = 0x03;
    private const int Above = 0x0d, Entrance = 0x1d;
    private const int UpperFalls = 2, WaitingForScroll = 3, LowerFalls = 4;
    private const int Reserved = 0x02, AlwaysUpdate = 0x80, Counter1 = 0x46;
    private const int RefreshShakeTicks = 60;
    private const byte ResetMusic = 0xff;
    private SimpleScriptRunner? _waterfall;

    public bool PersistsAcrossScroll => NativeObjectEnabledState.IsRetained(Slot[Enabled]);
    public void EnterRoom(OracleRoomData room) { }
    public bool UpdatesDuringRoomEntityFreeze => (Slot[Enabled] & AlwaysUpdate) != 0;
    public bool UpdatesDuringDialogue => UpdatesDuringRoomEntityFreeze;
    protected override bool InKeyholeRoom => Session.RoomId == Above;

    protected override IReadOnlyList<CutsceneCommand> InitializeClosed()
    {
        Slot[Enabled] |= Reserved;
        Session.Entities.SetScreenShakeMagnitude(1);
        return data.Program(Placement.Id, Placement.SubId, 0);
    }

    public override void RunNativeHandler(string handler)
    {
        switch (handler)
        {
            case "asm15 scriptHelp.d4Keyhole_setState0eDisableAllSorts":
                Session.Memory.SetField("wLinkForceState", Player.BackgroundScrollState);
                LockObjects();
                break;
            case "ShakeScreen255":
                Session.Entities.BeginHorizontalScreenShake(byte.MaxValue);
                break;
            default: base.RunNativeHandler(handler); break;
        }
    }

    private void LockObjects()
    {
        Input.SetMenuDisabled(1);
        Session.Memory.SetField("wcc8b", 1);
        Input.SetDisabledObjects(byte.MaxValue);
        Slot[Enabled] |= AlwaysUpdate;
    }

    public override void WriteMemory(string binding, int value)
    {
        if (binding != "$d008" || value != ObjectDirection.Down)
            throw UnsupportedCommand($"write {binding}=${value:x2}");
        Session.Link.Face(Vector2I.Down);
    }

    public override void ScriptEnded() => StartWaterfall(UpperFalls, "dragon_waterfall_above_commands");

    private void StartWaterfall(int state, string program)
    {
        State = state;
        _waterfall = new(Session.Room, program, () => Session.AnimationTicks, Session.Entities.OnRoomTileChanged,
            Session.Sound.PlayNativeSound, Session.Rooms.TrySetTile);
    }

    protected override void AdvanceOpening()
    {
        if (State == WaitingForScroll)
        {
            if ((Session.Memory.ReadField("wScrollMode") & 1) == 0) return;
            OrRoomFlag(OracleSaveData.RoomFlag80);
            StartWaterfall(LowerFalls, "dragon_waterfall_entrance_commands");
            return;
        }
        if (State == LowerFalls) Session.Entities.BeginScreenShake(RefreshShakeTicks);
        if (Slot[Counter1] != 0 && --Slot[Counter1] != 0) return;
        bool done = _waterfall!.Advance(out int delay);
        Slot[Counter1] = delay;
        if (!done) return;
        _waterfall = null;
        if (State == UpperFalls)
        {
            State = WaitingForScroll;
            Session.Transitions.BeginBackgroundScroll(Vector2I.Down, Entrance);
            LockObjects();
            return;
        }
        Session.Transitions.RequestNativeFadeOutWarp(SeasonsInteractionWarps.Create(Placement, Session.Room, Session.Link.Position));
        Session.Sound.SetNativeActiveMusic(ResetMusic);
        FinishPuzzle();
    }

    protected override void CancelOpening()
    {
        if (UpdatesDuringRoomEntityFreeze) Session.Link.CancelBackgroundScroll();
    }
}

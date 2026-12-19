namespace Oracles;

// miscellaneous1.s:masterDiverPuzzle ($6b:$0e) watches the last sword tile once per interaction visit.
internal sealed class SeasonsMasterDiverPuzzle(SeasonsGameplaySession session, NativeObjectInstruction source,
    OracleRoomData room, IReadOnlyList<CutsceneCommand> solved) : CutsceneCommandHost,
    INativeInteractionRoomEntity, IFixedRoomEntity, IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    internal const byte SubId = 0x0e;
    private const int State = 0x44, Waiting = 1, Spinning = 2, Solving = 3;
    private const int FirstHit = 0x70, HitStorage = 6, RequiredHits = 4;
    private const int PushableStatue = 0x2a, FixedStatue = 0x2b, SwordSpin = 2;
    private readonly NativeScriptInputControl _input = new(session.Memory);
    private NativeInteractionState _slot = null!;
    private CutsceneCommandRunner _script = null!;
    public bool Finished { get; private set; }
    public bool NativeInitializationPending => !Finished && _slot[State] == 0;
    public bool UpdatesDuringDialogue => NativeInitializationPending;
    public bool UpdatesDuringRoomEntityFreeze => NativeInitializationPending;
    public Node2D? PresentationNode => null;
    public void SetTransitionDrawOffset(Vector2 offset) { }

    public void BindNativeInteractionSlot(int slot)
    {
        _slot = new(session.Memory, slot);
        _slot.Clear();
        _slot[0x40] = 1;
        _slot[0x41] = source.Id;
        _slot[0x42] = source.SubId;
        _slot.Position = new(source.X, source.Y);
        _script = new(this, _slot);
    }

    public void ReleaseNativeInteractionSlot()
    {
        _input.Cancel();
        _slot.Clear();
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) ResetAttempt();
        return ScreenTransitionPresentation.Hidden;
    }

    private void ResetAttempt()
    {
        // bit 5 tracks the collected reward. The solve script sets bit 6 separately.
        if (session.Save.HasRoomFlag(room.Group, room.Id, OracleSaveData.RoomFlagItem))
        {
            Finished = true;
            return;
        }
        _slot[State] = Waiting;
        for (int i = 0; i < HitStorage; i++) _slot[FirstHit + i] = 0;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) { ResetAttempt(); return; }
        if (_slot[State] != Solving)
        {
            if ((session.Memory.ReadField("wcc63") & 0x0f) != SwordSpin)
            {
                if (_slot[State] == Spinning) ResetAttempt();
                return;
            }
            _slot[State] = Spinning;
            if (session.Memory.ReadField("wccaf") is not (PushableStatue or FixedStatue)) return;
            int position = session.Memory.ReadField("wccb0");
            int hit = FirstHit;
            while (_slot[hit] != position && _slot[hit] != 0) hit++;
            if (_slot[hit] == position) return;
            _slot[hit] = position;
            if (hit < FirstHit + RequiredHits - 1) return;
            _slot[State] = Solving;
            _script.Start(solved);
        }
        _script.AdvanceFrame();
    }

    public override bool DialogueOpen => session.Dialogue.IsOpen;
    public override void SetInputEnabled(bool enabled) => _input.SetEnabled(session.Link, enabled);
    public override void PlaySound(int sound) => session.Sound.PlayNativeSound(sound);
    public override void OrRoomFlag(int flag) => session.Save.SetRoomFlag(room.Group, room.Id, checked((byte)flag));
    public override void ScriptEnded() => Finished = true;
    public override void RunNativeHandler(string handler)
    {
        const string tileWrite = "settilehere ";
        if (handler.StartsWith(tileWrite, StringComparison.Ordinal))
            session.Rooms.TrySetTile((byte)room.GetPackedPosition(_slot.Position), Convert.ToByte(handler[tileWrite.Length..], 16));
        else if (handler == "CreatePuff") session.Entities.TryCreatePuzzlePuff(_slot.Position);
        else throw UnsupportedCommand(handler);
    }
}

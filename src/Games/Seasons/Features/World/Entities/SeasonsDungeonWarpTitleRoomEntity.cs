namespace Oracles;

// miscPuzzles.s: interactionCodedc_subidC announces D2 only on entry at this warp.
internal sealed class SeasonsDungeonWarpTitleRoomEntity(OracleRuntimeState memory, int packed,
    Func<bool> fadeActive, EntryRecord entry, Action<int,string> show)
    : RoomEntityAdapter<Node2D>(new Node2D { Name = "DungeonWarpTitle", Visible = false }, static _ => { }, NativeObjectPool.Interaction),
        IFixedRoomEntity, IRoomEntityLifetime, IUpdatesDuringRoomEntityFreeze, IUpdatesDuringDialogueRoomEntity,
        IScreenTransitionPreloadRoomEntity
{
    private bool _initialized;
    public bool Finished { get; private set; }
    public bool UpdatesDuringRoomEntityFreeze => true;
    public bool UpdatesDuringDialogue => true;
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Advance();
        return ScreenTransitionPresentation.Hidden;
    }
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Advance();
    private void Advance()
    {
        if (Finished) return;
        if (!_initialized)
        {
            if (memory.ReadField("wEnteredWarpPosition") != packed) { Finished = true; return; }
            _initialized = true;
            memory.SetField("wDisabledObjects",0x81);
            memory.SetField("wMenuDisabled",0x81);
        }
        if (fadeActive()) return;
        show(entry.TextId, entry.Message);
        memory.SetField("wDisabledObjects",0);
        memory.SetField("wMenuDisabled",0);
        Finished = true;
    }
}

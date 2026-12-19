namespace Oracles;

// specialWarp.s:$1f:$02-$04 guard the falls. $05-$07 watch the outgoing cave scroll.
internal sealed class SeasonsWaterfallWarpRoomEntity(OracleRuntimeState memory,
    NativeObjectInstruction source, Action<int> setActiveMusic) : INativeInteractionRoomEntity,
    IFixedRoomEntity, IRoomEntityLifetime, IAlwaysUpdateDuringScreenTransitionRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    private const int Armed = 1, WaitForSeparation = 2, FirstExit = 5, AlwaysUpdate = 0x80;
    private const int Group = 0x70, Room = 0x71, Position = 0x72;
    internal const byte FadeRequest = 3;
    private static readonly Dictionary<int, GeneratedTableRow> Routes = GeneratedTable.Load(
        SeasonsGameContent.AssetRoot + "objects/waterfall_warps.tsv",
        new("Seasons waterfall warps", GeneratedTableKeySemantics.Unique,
            ["subid", "dest-group", "dest-room", "position", "radius-y", "radius-x", "source"],
            ["subid"], headerRequired: true)).Rows.ToDictionary(row => row.HexByte(0));
    internal static bool Supports(int subId) => Routes.ContainsKey(subId);

    private NativeInteractionState _state = null!;
    public bool Finished { get; private set; }
    public bool NativeInitializationPending => !Finished && _state[0x44] == 0;
    public bool UpdatesDuringDialogue => (_state[0x40] & AlwaysUpdate) != 0;
    public bool UpdatesDuringRoomEntityFreeze => UpdatesDuringDialogue;
    public Node2D? PresentationNode => null;
    public void SetTransitionDrawOffset(Vector2 offset) { }
    public void BindNativeInteractionSlot(int slot)
    {
        _state = new(memory, slot);
        _state.Clear();
        _state[0x40] = 1;
        _state[0x41] = source.Id;
        _state[0x42] = source.SubId;
        _state.Position = new(source.X, source.Y);
    }
    public void ReleaseNativeInteractionSlot() => _state.Clear();

    public void UpdateDuringScreenTransition(RoomEntityFrame frame)
    {
        if (NativeInitializationPending || UpdatesDuringDialogue) Advance(frame.Player);
    }
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Advance(frame.Player);

    private void Advance(Player player)
    {
        bool exit = source.SubId >= FirstExit;
        bool Touching() => WaterfallWarpRoomEntity.TouchingLink(memory, player, _state.Position,
            new(_state[0x67], _state[0x66]));
        if (NativeInitializationPending)
        {
            var row = Routes[source.SubId];
            _state[Group] = row.HexByte(1);
            _state[Room] = row.HexByte(2);
            _state[Position] = row.HexByte(3);
            _state[0x66] = row.UnsignedDecimal(4);
            _state[0x67] = row.UnsignedDecimal(5);
            _state[0x44] = Touching() ? WaitForSeparation : Armed;
            if (exit)
            {
                setActiveMusic(0);
                _state[0x40] |= AlwaysUpdate;
            }
            return;
        }
        if (exit)
        {
            memory.SetField("wDisableScreenTransitions", _state.Page);
            if (!CompanionRuntimeState.ControlsLink(memory)) return;
            memory.SetField("wDisableScreenTransitions", 0);
            if ((memory.ReadField("wScrollMode") & 1) != 0) return;
            memory.SetField("wScrollMode", 0);
            memory.SetField("wDisabledObjects", byte.MaxValue);
            setActiveMusic(byte.MaxValue);
        }
        else
        {
            if (_state[0x44] == WaitForSeparation)
            {
                if (!Touching()) _state[0x44] = Armed;
                return;
            }
            memory.SetField("wDisableWarpTiles", _state.Page);
            if (!CompanionRuntimeState.ControlsLink(memory) || !Touching()) return;
            memory.SetField("wWarpTransition", 0);
        }
        memory.SetField("wWarpDestGroup", (byte)_state[Group]);
        memory.SetField("wWarpDestRoom", (byte)_state[Room]);
        memory.SetField("wWarpDestPos", (byte)_state[Position]);
        memory.SetField("wWarpTransition2", FadeRequest);
        memory.SetField("wScrollMode", 1);
        Finished = true;
    }
}

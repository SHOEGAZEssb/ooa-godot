namespace Oracles;

// specialWarp.s:$1f:$02-$04 guard the falls. $05-$07 watch the outgoing cave scroll.
internal sealed class SeasonsWaterfallWarpRoomEntity(OracleRuntimeState memory,
    NativeObjectInstruction source, SeasonsWaterfallRoute route, Action<int> setActiveMusic) : INativeInteractionRoomEntity,
    IFixedRoomEntity, IRoomEntityLifetime, IAlwaysUpdateDuringScreenTransitionRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    private const int Armed = 1, WaitForSeparation = 2, AlwaysUpdate = 0x80;
    private const int Group = 0x70, Room = 0x71, Position = 0x72;
    internal const byte FadeRequest = 3;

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
        bool Touching() => WaterfallWarpRoomEntity.TouchingLink(memory, player, _state.Position,
            new(_state[0x67], _state[0x66]));
        if (NativeInitializationPending)
        {
            _state[Group] = route.DestinationGroup;
            _state[Room] = route.DestinationRoom;
            _state[Position] = route.DestinationPosition;
            _state[0x66] = route.RadiusY;
            _state[0x67] = route.RadiusX;
            _state[0x44] = Touching() ? WaitForSeparation : Armed;
            if (route.IsExit)
            {
                setActiveMusic(0);
                _state[0x40] |= AlwaysUpdate;
            }
            return;
        }
        if (route.IsExit)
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

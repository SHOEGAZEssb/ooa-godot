
namespace Oracles;

/// <summary>
/// PART_DARK_ROOM_HANDLER $08. State 0 scans all 176 wRoomLayout bytes in
/// address order; state 1 reacts only when its shared lit count changes.
/// </summary>
internal sealed partial class DarkRoomHandlerRoomEntity : Node2D,
    IRoomEntity, IFixedRoomEntity, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    private readonly DarkRoomDatabaseRecord _record;
    private readonly OracleRoomData _room;
    private readonly LightableTorchDatabase _data;
    private readonly DarkRoomState _state;
    private readonly RoomEntityManager _entities;
    private bool _initialized;
    private int _lastLitCount;

    public Node2D Node => this;
    internal bool Initialized => _initialized;
    internal int NativeSubId => _record.SubId;
    public bool UpdatesDuringDialogue => !_initialized;
    public bool UpdatesDuringRoomEntityFreeze => !_initialized;
    internal DarkRoomState State => _state;

    internal DarkRoomHandlerRoomEntity(
        DarkRoomDatabaseRecord record,
        OracleRoomData room,
        LightableTorchDatabase data,
        DarkRoomState state, RoomEntityManager entities, int initialLitCount = 0)
    {
        if (record is not
            { Kind: DarkRoomDatabaseObjectKind.Handler, Id: PartId.DarkRoomHandler, SubId: 0 or 1 })
        {
            throw new ArgumentOutOfRangeException(nameof(record));
        }
        Name = $"DarkRoomHandler_{record.Order}";
        _record = record;
        _room = room;
        _data = data;
        _state = state;
        _entities = entities;
        _lastLitCount = initialLitCount;
    }

    public void SetTransitionDrawOffset(Vector2 offset) { }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (_state.FadeActive)
        {
            _state.AdvanceFade();
            return;
        }
        // partCode08 waits for the palette thread and normal scrolling mode
        // before scanning the layout or reacting to the lit count.
        if (_entities.DoorPaletteFadeActive || _entities.RuntimeState.ReadField("wPaletteThread_mode") != 0 ||
            (_entities.RuntimeState.ReadField("wScrollMode") & 1) == 0)
            return;
        if (!_initialized)
        {
            InitializeTorches(spawns);
            _initialized = true;
        }

        int lit = _state.LitCount;
        int previous = _lastLitCount;
        if (lit == previous)
            return;
        _lastLitCount = lit;
        if (lit == 0)
        {
            _state.BeginDarken(_data.FullDarkParameter);
            _state.AdvanceFade();
            return;
        }
        if (lit == _state.TotalTorches)
        {
            _state.BeginBrighten(0);
            _state.AdvanceFade();
            return;
        }
        if (_state.Parameter == _data.PartialDarkParameter)
            return;
        if (lit >= previous)
            _state.BeginBrighten(_data.PartialDarkParameter);
        else
            _state.BeginDarken(_data.PartialDarkParameter);
        // The palette thread visits after this handler starts it, before
        // the next logical Link update samples wPaletteThread_mode.
        _state.AdvanceFade();
    }

    private void InitializeTorches(ICollection<RoomEntitySpawn> spawns)
    {
        _room.RequireLargeLayout("PART_DARK_ROOM_HANDLER $08");
        // Some native births set counter1 to existing lit torches before the scan.
        int count = _state.TotalTorches;
        for (int index = 0; index < _room.Layout.Length; index++)
        {
            if (_room.Layout[index] != _data.UnlitTile)
                continue;
            spawns.Add(new LightableTorchSpawn(_state, index, _record.SubId, _record.Parameter));
            count++;
        }
        _state.SetTotalTorches(count);
    }
}

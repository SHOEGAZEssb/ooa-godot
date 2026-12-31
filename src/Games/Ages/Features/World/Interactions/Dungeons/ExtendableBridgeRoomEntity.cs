
namespace Oracles;

/// <summary>
/// INTERAC_EXTENDABLE_BRIDGE $23. A selected wSwitchState bit starts a
/// source-ordered bridge creation or removal stream at ten-update intervals.
/// </summary>
internal sealed partial class ExtendableBridgeRoomEntity :
    DungeonMechanicRoomEntity, IFixedRoomEntity, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
    IScreenTransitionPreloadRoomEntity, IAlwaysUpdateDuringScreenTransitionRoomEntity
{
    private readonly DungeonMechanicDatabaseRecord _record;
    private readonly OracleRoomData _room;
    private readonly Func<OracleRoomData> _activeRoom;
    private readonly DungeonMechanicDatabase _data;
    private readonly OracleRuntimeState _runtime;
    private readonly IReadOnlyList<DungeonTilePatternRecord> _creation;
    private readonly IReadOnlyList<DungeonTilePatternRecord> _removal;
    private readonly Func<long> _animationTick;
    private readonly Action _roomTileChanged;
    private readonly Action<int> _playSound;
    private bool _initialized;
    private bool _bridgePresent;
    private bool _updatingTiles;
    private byte _lastSwitchState;
    private int _counter;
    private int _patternIndex;

    internal int ToggleMask => 1 << (_record.SubId & 0x07);
    internal int PackedPosition => _record.PackedPosition;
    internal int PatternVariant => _record.Parameter;
    internal bool BridgePresent => _bridgePresent;
    internal bool UpdatingTiles => _updatingTiles;
    internal int Counter => _counter;
    internal int NativeSubId => _record.SubId;
    internal int NativeState => !_initialized ? 0 : _bridgePresent ? 2 : 1;
    internal int NativeSubstate => _updatingTiles ? 1 : 0;
    internal byte NativeLastSwitchState => _lastSwitchState;
    internal int NativePatternTile => (_bridgePresent ? _removal : _creation)[0].Tile;
    public bool UpdatesDuringDialogue => !_initialized;
    public bool UpdatesDuringRoomEntityFreeze => !_initialized;

    internal ExtendableBridgeRoomEntity(
        DungeonMechanicDatabaseRecord record,
        OracleRoomData room,
        Func<OracleRoomData> activeRoom,
        DungeonMechanicDatabase data,
        OracleRuntimeState runtime,
        Func<long> animationTick,
        Action roomTileChanged,
        Action<int> playSound)
        : base(record, $"ExtendableBridge_{record.Parameter}_{record.Order}", NativeObjectPool.Interaction)
    {
        if (record.Id != AgesInteractionId.ExtendableBridge || record.SubId > 0x07 || record.Parameter > 6)
            throw new ArgumentOutOfRangeException(nameof(record));
        _record = record;
        _room = room;
        _activeRoom = activeRoom;
        Visible = false;
        _data = data;
        _runtime = runtime;
        _creation = data.TilePattern(AgesInteractionId.ExtendableBridge, record.Parameter);
        _removal = data.TilePattern(AgesInteractionId.ExtendableBridge, 0x80 | record.Parameter);
        if (_creation.Count == 0 || _removal.Count != _creation.Count)
        {
            throw new InvalidOperationException(
                $"Room {record.Group:x1}:{record.Room:x2} bridge variant " +
                $"{record.Parameter} has incomplete creation/removal patterns.");
        }
        _animationTick = animationTick;
        _roomTileChanged = roomTileChanged;
        _playSound = playSound;
    }

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (Initialize()) return;

        if (!_updatingTiles)
        {
            byte current = SwitchState();
            if (((current ^ _lastSwitchState) & ToggleMask) == 0)
                return;
            _lastSwitchState = current;
            _updatingTiles = true;
            _patternIndex = 0;
            _counter = _data.BridgeStepWait;
            return;
        }

        _counter--;
        if (_counter != 0)
            return;
        _counter = _data.BridgeStepWait;

        IReadOnlyList<DungeonTilePatternRecord> pattern =
            _bridgePresent ? _removal : _creation;
        if (_patternIndex >= pattern.Count)
        {
            _bridgePresent = !_bridgePresent;
            _updatingTiles = false;
            _counter = 0;
            return;
        }

        DungeonTilePatternRecord step = pattern[_patternIndex++];
        _room.SetPositionTileAndCollision(
            Point(step.PackedPosition),
            (byte)step.Tile,
            null,
            _animationTick());
        _roomTileChanged();
        _playSound(_data.DoorSound);
    }

    // State zero is admitted during the original restricted interaction pass.
    // Once initialized, bridge tile streaming waits for ordinary gameplay.
    private bool Initialize()
    {
        if (_initialized) return false;
        _initialized = true;
        int tile = _activeRoom().ReadNativeLayoutByte((byte)PackedPosition, _runtime);
        _bridgePresent = tile >= _data.BridgeFirstTile &&
            tile < _data.BridgeFirstTile + _data.BridgeTileCount;
        _lastSwitchState = SwitchState();
        return true;
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Initialize();
        return ScreenTransitionPresentation.Hidden;
    }

    public void UpdateDuringScreenTransition(RoomEntityFrame frame) => Initialize();

    private byte SwitchState() => _runtime.ReadWramByte(
        AgesGameContent.SwitchStateAddress);

    private static Vector2 Point(int packedPosition) => new(
        (packedPosition & 0x0f) * OracleRoomData.MetatileSize + 8,
        (packedPosition >> 4) * OracleRoomData.MetatileSize + 8);
}


namespace Oracles;

/// <summary>
/// INTERAC_CREATE_OBJECT_AT_EACH_TILEINDEX $c7:$08 from
/// objectData_makeAllTorchesLightable. It scans the full 176-byte room layout
/// in address order, creates PART_LIGHTABLE_TORCH $06:$00 on every tile $08,
/// then deletes itself.
/// </summary>
internal sealed partial class LightableTorchScannerRoomEntity :
    DungeonMechanicRoomEntity, IFixedRoomEntity, IRoomEntityLifetime,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, IScreenTransitionPreloadRoomEntity
{
    private readonly DungeonMechanicDatabaseRecord _record;
    private readonly OracleRoomData _room;
    private readonly LightableTorchState _state;
    private readonly LightableTorchDatabase _data;
    private readonly Func<LightableTorchState,int,bool> _createTorch;

    public bool Finished { get; private set; }
    public bool UpdatesDuringDialogue => !Finished;
    public bool UpdatesDuringRoomEntityFreeze => !Finished;

    internal LightableTorchScannerRoomEntity(
        DungeonMechanicDatabaseRecord record,
        OracleRoomData room,
        LightableTorchState state,
        LightableTorchDatabase data,
        Func<LightableTorchState,int,bool> createTorch)
        : base(record, $"LightableTorchScanner_{record.Order}", NativeObjectPool.Interaction)
    {
        if (record is not
            { Id: InteractionId.CreateObjectAtEachTileIndex, SubId: 0x08, PackedPosition: 0x06, Parameter: 0x10 })
        {
            throw new ArgumentOutOfRangeException(nameof(record));
        }
        _record = record;
        _room = room;
        _state = state;
        _data = data;
        _createTorch = createTorch;
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Scan();
        Visible = false;
        return ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns) => Scan();

    private void Scan()
    {
        if (Finished)
            return;
        _room.RequireLargeLayout("INTERAC_CREATE_OBJECT_AT_EACH_TILEINDEX $c7:$08");

        int count = 0;
        for (int index = 0; index < _room.Layout.Length; index++)
        {
            if (_room.Layout[index] != _data.UnlitTile)
                continue;
            // interactionCodec7 continues the scan even when getFreePartSlot fails.
            _ = _createTorch(_state, index);
            count++;
        }
        _state.SetTotalTorches(count);
        Finished = true;
    }
}

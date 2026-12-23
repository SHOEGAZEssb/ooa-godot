
namespace Oracles;

/// <summary>
/// INTERAC_CREATE_OBJECT_AT_EACH_TILEINDEX $c7:$08 from
/// objectData_makeAllTorchesLightable. It scans the full 176-byte room layout
/// in address order, creates PART_LIGHTABLE_TORCH $06:$00 on every tile $08,
/// then deletes itself.
/// </summary>
internal sealed partial class LightableTorchScannerRoomEntity : TileIndexObjectScannerRoomEntity
{
    private readonly LightableTorchState _state;
    private readonly Func<LightableTorchState,int,bool> _createTorch;

    internal LightableTorchScannerRoomEntity(
        DungeonMechanicDatabaseRecord record,
        OracleRoomData room,
        LightableTorchState state,
        LightableTorchDatabase data,
        Func<LightableTorchState,int,bool> createTorch)
        : base(record, room, $"LightableTorchScanner_{record.Order}")
    {
        if (record is not
            { Id: InteractionId.CreateObjectAtEachTileIndex, SubId: 0x08, PackedPosition: 0x06, Parameter: 0x10 } ||
            data.UnlitTile != record.SubId)
        {
            throw new ArgumentOutOfRangeException(nameof(record));
        }
        _state = state;
        _createTorch = createTorch;
    }

    protected override void TryAllocate(int packedPosition) => _createTorch(_state, packedPosition);
    protected override void CompletedScan(int count) => _state.SetTotalTorches(count);
}

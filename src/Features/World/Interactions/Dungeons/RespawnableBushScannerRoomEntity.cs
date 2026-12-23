
namespace Oracles;

/// <summary>
/// INTERAC_CREATE_OBJECT_AT_EACH_TILEINDEX $c7:$04. It creates one
/// PART_RESPAWNABLE_BUSH $0f at every source tile $04, in layout order.
/// </summary>
internal sealed partial class RespawnableBushScannerRoomEntity : TileIndexObjectScannerRoomEntity
{
    private readonly int _dropSubId;
    private readonly Func<RoomEntitySpawn, bool> _createPart;
    internal int BushCount => MatchCount;

    internal RespawnableBushScannerRoomEntity(
        DungeonMechanicDatabaseRecord record,
        OracleRoomData room,
        Func<RoomEntitySpawn, bool> createPart)
        : base(record, room, $"RespawnableBushScanner_{record.Order}")
    {
        if (record is not { Id: InteractionId.CreateObjectAtEachTileIndex, SubId: 0x04, PackedPosition: 0x0f } ||
            (record.Parameter & 0xf0) != 0x10)
        {
            throw new ArgumentOutOfRangeException(nameof(record));
        }
        _dropSubId = record.Parameter & 0x0f;
        _createPart = createPart;
    }

    protected override void TryAllocate(int packedPosition) =>
        _createPart(new RespawnableBushSpawn(packedPosition, _dropSubId));
}

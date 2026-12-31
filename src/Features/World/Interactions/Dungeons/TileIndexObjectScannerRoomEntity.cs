namespace Oracles;

/// <summary>INTERAC $c7 scans every layout byte and allocates its specified object before deleting itself.</summary>
internal abstract partial class TileIndexObjectScannerRoomEntity :
    DungeonMechanicRoomEntity, IFixedRoomEntity, IRoomEntityLifetime,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, IScreenTransitionPreloadRoomEntity
{
    private readonly OracleRoomData _room;
    private readonly int _tileIndex;
    internal int NativeSubId => _tileIndex;
    protected int MatchCount { get; private set; }

    public bool Finished { get; private set; }
    public bool UpdatesDuringDialogue => !Finished;
    public bool UpdatesDuringRoomEntityFreeze => !Finished;

    protected TileIndexObjectScannerRoomEntity(DungeonMechanicDatabaseRecord record, OracleRoomData room, string name)
        : base(record, name, NativeObjectPool.Interaction)
    {
        if (record.Id != InteractionId.CreateObjectAtEachTileIndex)
            throw new ArgumentOutOfRangeException(nameof(record));
        _room = room;
        _tileIndex = record.SubId;
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Scan();
        Visible = false;
        return ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Scan();

    private void Scan()
    {
        if (Finished) return;
        _room.RequireLargeLayout("INTERAC_CREATE_OBJECT_AT_EACH_TILEINDEX");
        for (int index = 0; index < _room.Layout.Length; index++)
        {
            if (_room.Layout[index] != _tileIndex) continue;
            // interactionCodec7 continues scanning after a failed pool allocation.
            // Children belong to their own next eligible native dispatch.
            TryAllocate(index);
            MatchCount++;
        }
        CompletedScan(MatchCount);
        Finished = true;
    }

    protected abstract void TryAllocate(int packedPosition);
    protected virtual void CompletedScan(int count) { }
}

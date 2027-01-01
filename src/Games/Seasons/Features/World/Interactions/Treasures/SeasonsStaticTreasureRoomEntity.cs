namespace Oracles;

// miscellaneous1.s retires the producer after its allocation attempts, including failure.
internal sealed partial class SeasonsStaticTreasureRoomEntity : StaticTreasureProducerRoomEntity
{
    internal const byte DragonKey = 0x05;
    internal const byte HeartPiece = 0x0a;
    internal const byte GashaSeed = 0x19;
    internal const byte UnderwaterGashaSeed = 0x1a;
    internal const byte BananaTree = 0x21;
    internal const byte HardOre = 0x22;
    private const byte Spring = 0;

    private readonly RoomEntityManager _world;
    private readonly int _subId;
    private readonly GroundTreasureGrantRequest _request;
    internal SeasonsStaticTreasureRoomEntity(NativeObjectInstruction source,OracleRoomData room,RoomEntityManager world)
        : base(new(source.X, source.Y))
    {
        _world=world;
        _subId = source.SubId;
        var table = GeneratedTable.Load(world.AssetRoot+"objects/static_treasures.tsv",
            new("Seasons static treasures",GeneratedTableKeySemantics.Unique,
                ["subid", "treasure", "treasure-subid", "completion-text-id", "completion-message-base64", "source"],
                ["subid"], headerRequired: true));
        var row = table.Rows.SingleOrDefault(candidate => candidate.HexByte(0) == source.SubId)
            ?? throw new InvalidOperationException($"{table.Path}: missing INTERAC$6b:${source.SubId:x2} at {source.Source}.");
        var treasure = world.Treasures.GetObject(row.HexByte(1), row.HexByte(2));
        _request = GroundTreasureGrantRequest.FromPlacedObject(room, source, treasure) with
        {
            CompletionTextId = row.HexWord(3),
            CompletionMessage = row.Base64Utf8(4)
        };
        if (treasure.TreasureId == TreasureId.HeartPiece &&
            (_request.CompletionTextId == 0 || string.IsNullOrWhiteSpace(_request.CompletionMessage)))
            throw new InvalidOperationException($"{table.Path}: missing Heart Container text for {source.Source}.");
    }

    protected override void Produce()
    {
        if (_subId == HardOre && _world.SaveData?.HasRoomFlag(_request.Group, _request.Room, OracleSaveData.RoomFlag40) != true)
            return;
        if ((_subId != BananaTree || _world.RuntimeState.ReadField("wRoomStateModifier") == Spring) &&
            _world.SaveData?.HasRoomFlag(_request.Group, _request.Room, OracleSaveData.RoomFlagItem) != true)
        {
            if (_subId == BananaTree) SpawnBanana();
            else _world.TryCreateGroundTreasure(_request);
        }
    }

    private void SpawnBanana()
    {
        // mtCuccoBananaTree writes twice through HL after misc1_spawnTreasureBC.
        // objectCopyPosition returns at speed, failed allocation at $e040 (echo of $c040).
        const int speed = 0x50, failedAllocation = 0xc040;
        const byte value = 6;
        int? slot = null;
        if (_world.InteractionSlotAvailable)
        {
            var fruit = _world.SpawnGroundTreasure(_request);
            slot = _world.InteractionSlot(fruit);
            var bytes = new NativeInteractionState(_world.RuntimeState, slot.Value);
            bytes[speed] = value;
            bytes[speed + 1] = value;
        }
        else
        {
            _world.WriteSoundAllocationAlias(failedAllocation, value);
            _world.WriteSoundAllocationAlias(failedAllocation + 1, value);
        }
        if (_world.PartSlotAvailable)
            _world.AddEntity(new GashaTreePart(_world, slot));
    }
}

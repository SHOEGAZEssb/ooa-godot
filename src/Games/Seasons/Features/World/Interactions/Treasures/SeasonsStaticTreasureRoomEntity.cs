namespace Oracles;

// miscellaneous1.s retires the producer after its allocation attempts, including failure.
internal sealed partial class SeasonsStaticTreasureRoomEntity : Node2D,
    INativeInteractionRoomEntity, IFixedRoomEntity, IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    internal const byte DragonKey = 0x05;
    internal const byte HeartPiece = 0x0a;
    internal const byte GashaSeed = 0x19;
    internal const byte UnderwaterGashaSeed = 0x1a;
    internal const byte BananaTree = 0x21;
    private const byte Spring = 0;

    private readonly RoomEntityManager _world;
    private readonly bool _bananaTree;
    private readonly GroundTreasureGrantRequest _request;
    public Node2D Node => this;
    public bool Finished { get; private set; }
    public bool UpdatesDuringDialogue => true;
    public bool UpdatesDuringRoomEntityFreeze => true;

    internal SeasonsStaticTreasureRoomEntity(NativeObjectInstruction source,OracleRoomData room,RoomEntityManager world)
    {
        _world=world;Position=new(source.X,source.Y);Visible=false;
        _bananaTree = source.SubId == BananaTree;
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

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Initialize();
        return ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Initialize();

    private void Initialize()
    {
        if (Finished) return;
        if ((!_bananaTree || _world.RuntimeState.ReadField("wRoomStateModifier") == Spring) &&
            _world.SaveData?.HasRoomFlag(_request.Group, _request.Room, OracleSaveData.RoomFlagItem) != true)
        {
            if (_bananaTree) SpawnBanana();
            else _world.TryCreateGroundTreasure(_request);
        }
        Finished = true;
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
    public void SetTransitionDrawOffset(Vector2 offset) { }
}

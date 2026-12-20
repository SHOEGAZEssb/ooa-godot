namespace Oracles;

// miscellaneous1.s retires the static treasure producer after its checked allocation, including failure.
internal sealed partial class SeasonsStaticTreasureRoomEntity : Node2D,
    INativeInteractionRoomEntity, IFixedRoomEntity, IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    internal const byte HeartPiece = 0x0a;
    internal const byte GashaSeed = 0x19;

    private readonly RoomEntityManager _world;
    private readonly GroundTreasureGrantRequest _request;
    public Node2D Node => this;
    public bool Finished { get; private set; }
    public bool UpdatesDuringDialogue => true;
    public bool UpdatesDuringRoomEntityFreeze => true;

    internal SeasonsStaticTreasureRoomEntity(NativeObjectInstruction source,OracleRoomData room,RoomEntityManager world)
    {
        _world=world;Position=new(source.X,source.Y);Visible=false;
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
        if(Finished)return;
        if(_world.SaveData?.HasRoomFlag(_request.Group,_request.Room,OracleSaveData.RoomFlagItem)!=true)
            _world.TryCreateGroundTreasure(_request);
        Finished=true;
    }
    public void SetTransitionDrawOffset(Vector2 offset) { }
}

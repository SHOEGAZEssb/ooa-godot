namespace Oracles;

// miscellaneous1.s:greenJoyRing stays in state zero until collection or successful allocation.
internal sealed class SeasonsTriggeredRingRoomEntity : INativeInteractionRoomEntity, IFixedRoomEntity,
    IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity
{
    internal const int GreenJoy = 0x0d;
    private const int ParameterOverride = 0x78, ExplicitRing = 0x40;
    private readonly RoomEntityManager _world;
    private readonly GroundTreasureGrantRequest _reward;

    internal SeasonsTriggeredRingRoomEntity(RoomEntityManager world, OracleRoomData room, NativeObjectInstruction source)
    {
        _world = world;
        var table = GeneratedTable.Load(world.AssetRoot + "objects/triggered_rings.tsv",
            new("Seasons triggered rings", GeneratedTableKeySemantics.Unique,
                ["subid", "treasure", "treasure-subid", "ring", "delay", "bounces", "gravity", "bounce-speed", "sound", "source"],
                ["subid"], headerRequired: true));
        var row = table.Rows.SingleOrDefault(r => r.HexByte(0) == source.SubId)
            ?? throw new InvalidOperationException($"{source.Source}: missing $6b:${source.SubId:x2} ring.");
        var treasure = world.Treasures.GetObject(row.HexByte(1), row.HexByte(2));
        _reward = GroundTreasureGrantRequest.FromPlacedObject(room, source, treasure) with
        {
            InventoryWrite = GroundTreasureInventoryWrite.UnappraisedRing,
            InventoryParameter = row.HexByte(3),
            SpawnDelayFrames = row.UnsignedDecimal(4),
            InitialZAboveScreen = true,
            BounceCount = row.UnsignedDecimal(5),
            Gravity = row.UnsignedDecimal(6),
            BounceSpeed = row.Decimal(7),
            SpawnSound = row.HexByte(8)
        };
    }

    public bool Finished { get; private set; }
    public bool NativeInitializationPending => !Finished;
    public Node2D? PresentationNode => null;
    public void SetTransitionDrawOffset(Vector2 offset) { }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        TrySpawn();
        return ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => TrySpawn();

    private void TrySpawn()
    {
        if (Finished) return;
        if (_world.SaveData!.HasRoomFlag(_reward.Group, _reward.Room, OracleSaveData.RoomFlagItem))
        {
            Finished = true;
            return;
        }
        if (_world.ActiveTriggers == 0 || !_world.InteractionSlotAvailable) return;
        var ring = _world.SpawnGroundTreasure(_reward);
        var child = new NativeInteractionState(_world.RuntimeState, _world.InteractionSlot(ring));
        child[ParameterOverride] = ExplicitRing | _reward.InventoryParameter;
        Finished = true;
    }
}

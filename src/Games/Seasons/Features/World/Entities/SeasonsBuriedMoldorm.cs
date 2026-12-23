namespace Oracles;

// buriedMoldorm.s: invisible PART $2b. Only a Mystery Seed sets the script signal.
internal sealed class SeasonsBuriedMoldorm(OracleRuntimeState memory, RoomObjectRecord source, byte[] data)
    : IRoomEntity, IFixedRoomEntity, IRoomEntityLifetime, ISeedCollisionTarget, IObjectCollisionHeightRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, IScreenTransitionPreloadRoomEntity
{
    internal const int PartId = 0x2b;
    private const int Mode = 0, RadiusY = 1, RadiusX = 2, TriggerHit = 3;
    private readonly Rect2 _bounds = new(source.X - data[RadiusX], source.Y - data[RadiusY],
        2 * data[RadiusX], 2 * data[RadiusY]);
    private readonly ObjectCollisionDatabase _collisions = ObjectCollisionDatabase.For(SeasonsGameContent.AssetRoot);
    internal bool Initialized { get; private set; }
    internal int Hit { get; private set; }
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    public Node2D? PresentationNode => null;
    public int CollisionZ => 0;
    public bool Finished { get; private set; }
    public bool UpdatesDuringDialogue => !Initialized;
    public bool UpdatesDuringRoomEntityFreeze => !Initialized;
    public void SetTransitionDrawOffset(Vector2 offset) { }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Initialized = true;
        return ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        Initialized = true;
        if (Hit == data[TriggerHit])
        {
            memory.SetField("wTmpcfc0", (byte)(memory.ReadField("wTmpcfc0") | SeasonsJewelMoldorm.Signal));
            Finished = true;
        }
        Hit = 0;
    }

    public SeedHitResult ApplySeedHit(Rect2 bounds, Vector2 origin, int item, ICollection<RoomEntitySpawn> spawns) =>
        SeedHitResult.None;

    public SeedCollisionResponse ApplySeedCollision(Rect2 bounds, Vector2 origin, SeedRecord seed,
        int collisionType, ICollection<RoomEntitySpawn> spawns)
    {
        if (!Initialized || Finished || !_collisions.PartEnabled(PartId, collisionType) ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(_bounds, bounds)) return default;
        int effect = _collisions.Effect(data[Mode], collisionType);
        if (effect != CollisionEffect.Effect20)
            throw new NotSupportedException($"PART $2b seed collision ${collisionType:x2} effect ${effect:x2}.");
        // collisionEffects.s:func_07_47b7 sees var3f bit 5 and overrides the randomized seed column.
        Hit = ObjectCollisionFlags.JustHit | (seed.SeedItem == ItemId.MysterySeed ? ItemCollisionType.MysterySeed : collisionType);
        return new(true, SeedHitResult.Activate, true);
    }
}

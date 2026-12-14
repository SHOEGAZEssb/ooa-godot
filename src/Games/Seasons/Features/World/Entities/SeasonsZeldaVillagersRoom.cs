namespace Oracles;

// zeldaVillagersRoom.s holds the parent's slot until the last allocation attempt.
internal sealed class SeasonsZeldaVillagersRoom(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
    OracleRoomData room, NativeObjectInstruction source) : INativeInteractionRoomEntity, IFixedRoomEntity,
    IScreenTransitionPreloadRoomEntity, IRoomEntityLifetime
{
    private const int RowSize = 4; // id, subid, yh, xh
    public bool Finished { get; private set; }
    public bool NativeInitializationPending => !Finished;
    public Node2D? PresentationNode => null;
    public void SetTransitionDrawOffset(Vector2 offset) { }

    internal static bool VillagersSeenBeforeSeed(SeasonsGameplaySession session) =>
        session.Memory.ReadField("wIsLinkedGame") != 0 &&
        !session.Save.HasGlobalFlag(SeasonsGlobalFlag.GotMakuSeed) &&
        session.Save.HasGlobalFlag(SeasonsGlobalFlag.ZeldaVillagersSeen);

    private void Spawn()
    {
        if (VillagersSeenBeforeSeed(session)) SpawnGroup("zelda-villagers-0");
        else if (session.Memory.ReadField("wIsLinkedGame") != 0 &&
            session.Save.HasGlobalFlag(SeasonsGlobalFlag.GotMakuSeed) &&
            !session.Save.HasGlobalFlag(SeasonsGlobalFlag.ZeldaKidnappedSeen)) SpawnGroup("zelda-villagers-1");
        Finished = true;
    }

    private void SpawnGroup(string table)
    {
        var rows = data.NativeTable(table);
        for (int i = 0; i < rows.Length; i += RowSize)
        {
            var child = source with { Id = rows[i], SubId = rows[i + 1], Y = rows[i + 2], X = rows[i + 3] };
            if (session.Entities.TryAllocateInteraction(() => new SeasonsZeldaVillager(session, data, room, child)) == null)
                break;
        }
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Spawn();
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Spawn();
        return ScreenTransitionPresentation.Hidden;
    }
}

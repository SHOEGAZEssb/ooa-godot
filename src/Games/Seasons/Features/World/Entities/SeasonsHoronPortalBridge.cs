namespace Oracles;

// miscellaneous1.s: horonVillagePortalBridgeSpawner, INTERAC $6b:$17.
internal sealed class SeasonsHoronPortalBridge(SeasonsGameplaySession session, OracleRoomData room) :
    INativeInteractionRoomEntity, IFixedRoomEntity, IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity
{
    internal const int SubId = 0x17;
    private static readonly BridgeSpawnerSpawn[] Bridges = LoadBridges();
    public Node2D? PresentationNode => null;
    public bool Finished { get; private set; }
    public bool NativeInitializationPending { get; private set; } = true;
    public void SetTransitionDrawOffset(Vector2 offset) { }

    private void Initialize()
    {
        NativeInitializationPending = false;
        session.Memory.SetField("wSwitchState", 0);
        Finished = session.Save.HasRoomFlag(room.Group, room.Id, OracleSaveData.RoomFlag40);
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Initialize();
        return ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) Initialize();
        if (Finished || session.Memory.ReadField("wSwitchState") == 0) return;

        // The flag and cue precede both independent getFreePartSlot calls.
        // A full pool loses that request. Neither failure retries on a later pass.
        session.Save.SetRoomFlag(room.Group, room.Id, OracleSaveData.RoomFlag40);
        session.Entities.OnSoundRequested(SoundId.SndSolvePuzzle);
        foreach (var bridge in Bridges) session.Entities.TryCreateBridgeSpawner(bridge);
        Finished = true;
    }

    private static BridgeSpawnerSpawn[] LoadBridges()
    {
        var table = GeneratedTable.Load(SeasonsGameContent.AssetRoot + "objects/horon_portal_bridge.tsv",
            new("INTERAC $6b:$17", GeneratedTableKeySemantics.Ordered,
                ["position", "angle", "half-steps"], headerRequired: true));
        if (table.Rows.Count != 2) throw new InvalidOperationException($"{table.Path}: expected two portal bridge requests.");
        return table.Rows.Select(row => new BridgeSpawnerSpawn(row.HexByte(0),
            row.Decimal(2, 1, byte.MaxValue), row.Decimal(1, 0, 3))).ToArray();
    }
}

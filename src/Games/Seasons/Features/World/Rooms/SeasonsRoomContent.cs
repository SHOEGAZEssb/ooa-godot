
namespace Oracles;

internal sealed class SeasonsRoomContent(SeasonsWorldData data) : IRoomContent
{
    private DungeonMapDatabase? _maps;
    private ChestDatabase? _chests;
    private DungeonKeyDoorDatabase? _keyDoors;
    private RoomShopDatabase? _shops;
    private StandardTileSubstitutionDatabase? _substitutions;
    private SingleTileChangeDatabase? _singleTiles;
    private SwitchTileReplacementDatabase? _switchTiles;
    public IRoomContent CreateDebugPreview() => new SeasonsRoomContent(new SeasonsWorldData());
    // objects/seasons/mainData.s:group0Mapb6ObjectData reparses linked Impa ($9d:$04).
    internal static bool RequiresLinkedImpaScene(int group, int room, OracleSaveData save) =>
        group == 0 && room == 0xb6 && SeasonsOpeningActor.LinkedImpaRescuePending(save);

    public DebugCommandResult PrepareDebugDestination(int group, int room, OracleSaveData save, OracleRuntimeState memory)
    {
        if (group != 0) return DebugCommandResult.Success;
        if (RequiresLinkedImpaScene(group, room, save))
            return DebugCommandResult.Rejected("impa.s: linked Impa rescue $9d:$04 in $0:$b6 is not bound.");
        int previousPack = memory.ReadField("wRoomPack");
        int pack = data.RoomPack(room);
        memory.SetField("wRoomPack", (byte)pack);
        memory.SetField("wLoadingRoomPack", (byte)pack);
        if (pack == 0xff || previousPack != pack) data.ApplyWarpSeason(pack, save, memory);
        return DebugCommandResult.Success;
    }
    public string AssetRoot => SeasonsGameContent.AssetRoot;
    public BackgroundPaletteState BackgroundPalettes => data.Palettes;
    public DungeonMapDatabase DungeonMaps => _maps ??= DungeonMapDatabase.For(AssetRoot);
    public DungeonKeyDoorDatabase KeyDoors => _keyDoors ??= new(AssetRoot);
    public bool CanUnlockWithoutKey(OracleSaveData save) => save.HasGlobalFlag(SeasonsGlobalFlag.DatingRosa);
    // bank1.s:checkWarpsTopDown adds $05 before admitting the next room.
    public int RoomLoadMaturity => GashaSpotDatabase.For(AssetRoot).RoomLoadMaturity;
    public bool HasRoom(int group, int room) => data.HasRoom(group,room);
    public bool RequiresRoomPackFade(int group, int sourceRoom, int targetRoom) =>
        group == 0 && data.RoomPack(sourceRoom) != data.RoomPack(targetRoom);
    public RoomTexturePublicationScope DeferTexturePublication() => data.DeferTexturePublication();

    public OracleRoomData LoadRoom(int group, int room, OracleSaveData save,
        OracleRuntimeState memory, long animationTick, byte toggleState)
    {
        using var diagnostics = OracleRoomLoadDiagnostics.Begin("layout", group, room);
        OracleRoomData loaded = data.LoadRoom(room, memory.ReadField("wRoomStateModifier"), group, save);
        diagnostics?.Mark("data");
        loaded.ResetAndApplyRoomInitializationChanges(new Dictionary<int, byte>(), animationTick);
        SeasonsRupeeRooms.Shared.ApplyLayout(loaded,save,animationTick);
        (_singleTiles ??= new(AssetRoot)).Apply(group,loaded,save,animationTick);
        (_substitutions ??= new(AssetRoot)).Apply(loaded,save.GetRoomFlags(group,room),animationTick);
        (_chests ??= new(AssetRoot)).ApplyOpenedChest(group, loaded, save, memory, animationTick);
        (_switchTiles ??= new(AssetRoot)).Apply(group,loaded,memory.ReadField("wSwitchState"),animationTick);
        data.ApplyScenery(loaded, save, animationTick);
        if (group == 0 && room == SeasonsMoblinHouse.ExteriorRoom)
            SeasonsMoblinHouse.ApplyLayout(loaded, save, memory, animationTick);
        GashaSpotDatabase.For(AssetRoot).ApplyRoomState(group, loaded, save, animationTick);
        diagnostics?.Mark("substitutions");
        return loaded;
    }

    public void ActivateRoom(OracleRoomData room) => data.ActivateRoom(room);
    public void InitializeRoomState(int group, OracleRoomData room, OracleSaveData save, OracleRuntimeState memory)
    {
        if (group == 0 && room.Id == SeasonsWorldData.NatzuBridgeRoom)
            memory.SetField("wSwitchState", 0);
        // room previews apply the layout without committing the repair flag.
        if (group == 0 && room.Id == SeasonsMoblinHouse.ExteriorRoom && SeasonsMoblinHouse.RepairDue(save, memory))
            save.SetGlobalFlag(SeasonsGlobalFlag.MoblinHouseRepaired);
    }
    public int GetDungeonIndex(int group, int room)
    {
        return data.GetDungeonIndex(group,room);
    }

    public byte ShopFlags(int group, int room) => (_shops ??= new(AssetRoot)).InitialFlags(group,room);

}

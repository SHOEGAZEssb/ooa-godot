namespace Oracles;

internal sealed class SeasonsDungeonScriptRoomEntity(RoomEntityManager owner, RoomSession rooms,
    NativeObjectInstruction source, OracleRoomData room, SeasonsDungeonScriptDispatch scripts,
    SeasonsDungeonScriptDispatch.Entry entry, CommonRoomEntityFactory common, LightableTorchState torches)
    : DungeonScriptRoomEntity(owner, new(room.Group, room.Id, source.Address, DungeonObjectKind.SharedDungeonScript,
        source.Id, source.SubId, source.Y, source.X, DungeonObjectCondition.Always, source.Source), scripts.Commands(entry), torches)
{
    private const byte Floor = 0xa0, Upstairs = 0x44, Downstairs = 0x45, EssenceDoorPosition = 0x07;
    private const byte SouthStairs = 0x50;
    // scriptHelp.D4spawnBridgeB2 passes BC=$0601 and E=$59 to createBridgeSpawner.
    private static readonly BridgeSpawnerSpawn BasementBridge = new(0x59, 6, 1);
    public override bool MemoryEquals(string binding, int value) => binding switch
    {
        "wActiveTriggers" => Owner.ActiveTriggers == value,
        _ => base.MemoryEquals(binding, value)
    };

    public override void WriteMemory(string binding, int value)
    {
        if (binding == "PitSpreaderStart") Owner.RuntimeState.SetWramByte(HallwayFloorTrap.StartSignal, checked((byte)value));
        else base.WriteMemory(binding, value);
    }

    public override void RunNativeHandler(string handler)
    {
        switch (handler)
        {
            case "WriteFloor": SetTileHere(Floor); break;
            case "WriteUpstairs": SetTileHere(Upstairs); break;
            case "WriteDownstairs": SetTileHere(Downstairs); break;
            case "WriteSouthStairs": SetTileHere(SouthStairs); break;
            case "WriteChest": SetTileHere(ChestDatabase.ClosedTile); break;
            case "SpawnSmallKey":
                Owner.TryCreateGroundTreasure(CommonRoomEntityFactory.FallingSmallKey(Record));
                break;
            case "SpawnBossKey":
            case "SpawnSubmergedBossKey":
                Owner.TryCreateGroundTreasure(GroundTreasureGrantRequest.FromPlacedObject(room, source,
                    Owner.Treasures.GetObject(handler == "SpawnBossKey" ? "TREASURE_OBJECT_BOSS_KEY_00" : "TREASURE_OBJECT_BOSS_KEY_02")));
                break;
            case "D4spawnBridgeB2":
                OrRoomFlag(OracleSaveData.RoomFlag80);
                PlaySound(SoundId.SndSolvePuzzle);
                Owner.TryCreateBridgeSpawner(BasementBridge);
                break;
            case "D3spawnPitSpreader":
                if (Owner.PartSlotAvailable) Owner.AddEntity(new HallwayFloorTrap(Owner, rooms, room));
                break;
            case "D3StatuePuzzleCheck":
                Owner.WriteActiveTriggers(0);
                foreach (var (position, tile) in scripts.Statues)
                    if (room.GetPackedStorageMetatile(position) != tile) return;
                Owner.WriteActiveTriggers(1);
                break;
            case "D3openEssenceDoorIfBossBeat_body":
                if (rooms.SaveData.HasRoomFlag(room.Group, MothulaCharacter.BossRoom, OracleSaveData.RoomFlag80)
                    && Owner.InteractionSlotAvailable)
                {
                    var door = source with { Id = InteractionId.DoorController, SubId = 0, Y = EssenceDoorPosition, X = 0 };
                    Owner.AddEntity(common.TryCreateStreamInteraction(door, room, default, TorchState ?? throw UnsupportedCommand(handler))
                        ?? throw UnsupportedCommand(handler));
                }
                break;
            default: base.RunNativeHandler(handler); break;
        }
    }

    private void SetTileHere(byte tile) => common.SetPuzzleTile(room, (byte)room.GetPackedPosition(ScriptPosition), tile);
}

namespace Oracles;

internal sealed class SeasonsDungeonScriptRoomEntity(RoomEntityManager owner, RoomSession rooms,
    NativeObjectInstruction source, OracleRoomData room, SeasonsDungeonScriptDispatch scripts,
    SeasonsDungeonScriptDispatch.Entry entry, CommonRoomEntityFactory common, LightableTorchState torches)
    : DungeonScriptRoomEntity(owner, new(room.Group, room.Id, source.Address, DungeonObjectKind.SharedDungeonScript,
        source.Id, source.SubId, source.Y, source.X, DungeonObjectCondition.Always, source.Source), scripts.Commands(entry))
{
    private const byte Floor = 0xa0, Upstairs = 0x44, Downstairs = 0x45, EssenceDoorPosition = 0x07;
    public override bool MemoryEquals(string binding, int value) =>
        binding == "wActiveTriggers" ? Owner.ActiveTriggers == value : throw UnsupportedCommand(binding);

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
                    Owner.AddEntity(common.TryCreateStreamInteraction(door, room, default, torches)
                        ?? throw UnsupportedCommand(handler));
                }
                break;
            default: base.RunNativeHandler(handler); break;
        }
    }

    private void SetTileHere(byte tile) => common.SetPuzzleTile(room, (byte)room.GetPackedPosition(ScriptPosition), tile);
}

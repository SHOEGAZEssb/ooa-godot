namespace Oracles;

internal sealed class AgesDungeonScriptRoomEntity(RoomEntityManager owner, DungeonObjectRecord record,
    IReadOnlyList<CutsceneCommand> commands, CommonRoomEntityFactory common, OracleRoomData room)
    : DungeonScriptRoomEntity(owner, record, commands)
{
    private const byte LadderTop = 0x19;

    public override void RunNativeHandler(string handler)
    {
        switch (handler)
        {
            case "WriteWingStair":
                common.SetPuzzleTile(room, (byte)room.GetPackedPosition(ScriptPosition), LadderTop);
                break;
            case "SpawnBracelet":
                Owner.TryCreateGroundTreasure(new(Record.Group, Record.Room, Record.Order,
                    (int)ScriptPosition.Y, (int)ScriptPosition.X, "TREASURE_OBJECT_BRACELET_00", Record.Source)
                {
                    SpawnMode = TreasureSpawnMode.Instant, GrabMode = TreasureGrabMode.TwoHands
                });
                break;
            default: base.RunNativeHandler(handler); break;
        }
    }
}

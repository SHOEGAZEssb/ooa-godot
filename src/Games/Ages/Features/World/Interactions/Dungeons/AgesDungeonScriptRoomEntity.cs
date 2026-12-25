namespace Oracles;

internal sealed class AgesDungeonScriptRoomEntity(RoomEntityManager owner, DungeonObjectRecord record,
    IReadOnlyList<CutsceneCommand> commands, CommonRoomEntityFactory common, OracleRoomData room,
    RoomSession? rooms, LightableTorchState? torches)
    : DungeonScriptRoomEntity(owner, record, commands, torches)
{
    private const byte LadderTop = 0x19;
    protected override (RoomSession Rooms, RoomEntityManager Entities) ScriptTileRoom =>
        (rooms ?? throw UnsupportedCommand("set a room tile"), Owner);
    public override byte ScriptTilePosition => (byte)room.GetPackedPosition(ScriptPosition);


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

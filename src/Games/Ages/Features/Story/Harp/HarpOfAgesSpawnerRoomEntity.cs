namespace Oracles;

// $b3:$00 owns the checked treasure/sparkle allocations and the source
// pre-vision interaction visits. The shared event hosts the subsequent script.
internal sealed class HarpOfAgesSpawnerRoomEntity(
    RoomEventContext context, OracleRoomData room, NativeObjectInstruction source, HarpOfAgesEvent script)
    : NativeLogicOnlyRoomEntity(NpcCharacter.CreateLogicOnly(room, source), context.Entities.RuntimeState, context.Player)
{
    public override bool UpdatesDuringDialogue => true;
    public override bool UpdatesDuringRoomEntityFreeze => true;

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!script.Matches(room.Group, room))
        {
            Delete();
            return false;
        }
        if (!script.TryInitializePlacedSpawner())
        {
            Initialized = false;
            return false;
        }
        WriteByte(0x40, 0x81);
        return false;
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!script.AdvancePlacedSpawner())
        {
            Delete();
            return true;
        }

        // Raw state is the physical lane's projection of the source phases,
        // not an independently advancing event clock.
        int state = script.Stage switch
        {
            HarpOfAgesEventStage.AwaitingPickup or HarpOfAgesEventStage.PickupDelay => 1,
            HarpOfAgesEventStage.AwaitingTextOpen => 2,
            HarpOfAgesEventStage.AwaitingTextClose => 3,
            HarpOfAgesEventStage.FadeOut or HarpOfAgesEventStage.BlackHold => 4,
            _ => throw new InvalidOperationException($"Unexpected native Harp spawner state {script.Stage}.")
        };
        WriteByte(0x44, state);
        WriteByte(0x46, script.Stage == HarpOfAgesEventStage.BlackHold ? script.StageCounter
            : state == 4 ? script.Database.Record.BlackHold : 0);
        return true;
    }
}

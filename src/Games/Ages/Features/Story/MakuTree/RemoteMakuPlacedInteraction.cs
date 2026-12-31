namespace Oracles;

/// <summary>The placed $8a owns admission and interpreter visits in native slot order.</summary>
internal sealed class RemoteMakuPlacedInteraction(RoomEventContext context, OracleRoomData room,
    NativeObjectInstruction source, RemoteMakuEventRecord record, Func<bool> admitted,
    Action<NativeInteractionState> start, Func<bool> advance, Func<int?> waitCursor)
    : NativeLogicOnlyRoomEntity(NpcCharacter.CreateLogicOnly(room, source),
        context.Entities.RuntimeState, context.Player)
{
    internal int? NativeWaitCursor => waitCursor();

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        // remoteMakuCutscene.s checks scroll before either the essence or room flag.
        if ((context.Entities.RuntimeState.ReadField("wScrollMode") & 1) == 0)
        {
            Initialized = false;
            return false;
        }

        WriteByte(0x7d, source.SubId);
        if (!admitted())
        {
            Delete();
            return false;
        }

        WriteByte(0x7e, 0);
        WriteByte(0x7f, record.StandardTextId & 0xff);
        SetHighTextIndex(record.StandardTextId >> 8);
        start(Npc.NativeState!);
        // State zero falls through to interactionRunScript.
        return true;
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!advance()) Delete();
        return true;
    }
}

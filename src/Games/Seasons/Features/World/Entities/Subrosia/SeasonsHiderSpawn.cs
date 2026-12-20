namespace Oracles;

// subrosiansHiding.s:spawnHider is shared by Rosa and both Strange Brothers.
internal static class SeasonsHiderSpawn
{
    internal static void Create(RoomEntityManager owner, NativeObjectInstruction source,
        Func<NativeNpcRoomEntity> create, bool setPosition = false)
    {
        const int enabled = 0x40, alwaysUpdate = 0x80;
        if (owner.TryAllocateInteraction(create) is { } child)
        {
            child.WriteByte(enabled, child.ReadByte(enabled) | alwaysUpdate);
            return;
        }
        // unchecked allocation leaves HL=$e040. Only Rosa also calls func_69ac.
        const int alias = 0xc040;
        owner.WriteSoundAllocationAlias(alias - 1, (byte)(owner.NativeSoundAllocationAliasSource(alias - 1) | alwaysUpdate));
        owner.WriteSoundAllocationAlias(alias, (byte)source.Id);
        owner.WriteSoundAllocationAlias(alias + 1, (byte)source.SubId);
        owner.WriteSoundAllocationAlias(alias + 2, (byte)source.Var03);
        if (!setPosition) return;
        owner.WriteSoundAllocationAlias(alias + 11, (byte)source.Y);
        owner.WriteSoundAllocationAlias(alias + 13, (byte)source.X);
    }
}

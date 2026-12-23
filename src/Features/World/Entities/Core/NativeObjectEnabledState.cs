namespace Oracles;

// bank1.setObjectsEnabledTo2 marks non-retained objects in the outgoing room.
// The two low bits are a lifecycle state; the upper bits are independent flags.
internal static class NativeObjectEnabledState
{
    internal static bool IsRetained(int enabled) => (enabled & 3) == 3;

    internal static void MarkForRoomDeletion(OracleRuntimeState state, int address)
    {
        int enabled = state.ReadWramByte(address);
        if ((enabled & 3) == 1)
            state.SetWramByte(address, (byte)((enabled & ~3) | 2));
    }

    internal static void MarkRoomObjectsForDeletion(OracleRuntimeState state)
    {
        for (int page = 0xd0; page < 0xe0; page++)
        {
            int address = page << 8;
            MarkForRoomDeletion(state, address + 0x40); // INTERACTION
            MarkForRoomDeletion(state, address + 0x80); // ENEMY
            MarkForRoomDeletion(state, address + 0xc0); // PART
            // Link and companion, then ordinary ITEM slots. Reserved parent
            // items in $d200-$d5ff are not visited by the native routine.
            if (page < 0xd2 || page >= 0xd6)
                MarkForRoomDeletion(state, address);
        }
    }
}

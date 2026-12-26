namespace Oracles;

// Physical w1WeaponItem is shared by the item parents, independently of
// their animation claims. Late cleanup must never delete a replacement ID.
internal static class NativeWeaponSlot
{
    internal const int Address = 0xd600;
    internal static bool Active(OracleRuntimeState memory, int id) =>
        Read(memory, 0) != 0 && Read(memory, 1) == id;

    internal static void Allocate(OracleRuntimeState memory, int id, int subid, int enabled, NativeItemChildPose pose)
    {
        Write(memory, 0, enabled);
        Write(memory, 1, id);
        Write(memory, 2, subid);
        for (int offset = 3; offset <= 7; offset++) Write(memory, offset, 0);
        Write(memory, 0x1a, 0);
        pose.WriteTo(memory, Address);
    }

    internal static void Clear(OracleRuntimeState memory, int id)
    {
        if (Active(memory, id)) Write(memory, 0, 0);
    }

    internal static int Read(OracleRuntimeState memory, int offset) => memory.ReadWramByte(Address + offset);
    internal static void Write(OracleRuntimeState memory, int offset, int value) =>
        memory.SetWramByte(Address + offset, unchecked((byte)value));
}

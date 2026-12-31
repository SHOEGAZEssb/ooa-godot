namespace Oracles;

// Physical w1WeaponItem is shared by the item parents, independently of
// their animation claims. Late cleanup must never delete a replacement ID.
internal static class NativeWeaponSlot
{
    internal const int Address = 0xd600;
    internal const int ParentAddress = 0xd200;
    // itemCreateChildWithID publishes the actual reciprocal physical links.
    // These weapon parents occupy $d2 and the reserved weapon child $d6.
    internal static void PublishParentRelation(OracleRuntimeState memory)
    {
        Write(memory, 0x16, ParentAddress & 0xff);
        Write(memory, 0x17, ParentAddress >> 8);
        memory.SetWramByte(ParentAddress + 0x18, unchecked((byte)Address));
        memory.SetWramByte(ParentAddress + 0x19, (byte)(Address >> 8));
    }
    internal static int RelatedParent(OracleRuntimeState memory) =>
        Read(memory, 0x16) | Read(memory, 0x17) << 8;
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
        PublishParentRelation(memory);
    }

    internal static void Clear(OracleRuntimeState memory, int id)
    {
        if (Active(memory, id)) Write(memory, 0, 0);
    }

    internal static int Read(OracleRuntimeState memory, int offset) => memory.ReadWramByte(Address + offset);
    internal static void Write(OracleRuntimeState memory, int offset, int value) =>
        memory.SetWramByte(Address + offset, unchecked((byte)value));
}

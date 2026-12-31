
namespace Oracles;

// func_4553 scans animation claims independently of parent enabled/lifetime.
internal static class ParentItemAnimationState
{
    internal static void Begin(OracleRuntimeState memory, int slot, int id, int priority)
    {
        int address = Address(slot);
        memory.SetWramByte(address | 1, checked((byte)id));
        // clearParentItem clears the full page before allocation. These
        // specific source handlers never modify the parent's subid byte;
        // establish it at their real admission, independently of child subids.
        if (id is ItemId.Bomb or ItemId.Bracelet or ItemId.Shovel or ItemId.SwitchHook or ItemId.SeedSatchel or ItemId.Shooter or ItemId.Punch or ItemId.CaneOfSomaria or TreasureId.Slingshot)
            memory.SetWramByte(address | 2, 0);
        memory.SetWramByte(address | 0x3f, checked((byte)priority));
        // Sword, shovel and Shooter state zero use parentItemLoadAnimationAndIncState,
        // which locks turning until their own native parent retires.
        if (id is ItemId.Sword or ItemId.Shovel or ItemId.Shooter)
            SetTurningLocked(memory, slot, id, true);
    }

    // itemDisableLinkTurning/itemEnableLinkTurning update only the caller's slot bit.
    internal static void SetTurningLocked(OracleRuntimeState memory, int slot, int id, bool locked)
    {
        if (memory.ReadWramByte(Address(slot) | 1) != id) return;
        int bit = 1 << (slot - 2);
        byte value = memory.ReadField("wLinkTurningDisabled");
        memory.SetField("wLinkTurningDisabled", (byte)(locked ? value | bit : value & ~bit));
    }

    internal static void Clear(OracleRuntimeState memory, int slot, int id)
    {
        int address = Address(slot);
        // a replaced parent's later cleanup cannot retire its successor.
        if (memory.ReadWramByte(address | 1) != id) return;
        if (id is ItemId.Sword or ItemId.Punch or ItemId.Shooter)
        {
            // clearParentItem clears the outgoing reciprocal child pointer.
            memory.SetWramByte(address | 0x18, 0);
            memory.SetWramByte(address | 0x19, 0);
        }
        memory.SetWramByte(address | 1, 0);
        memory.SetWramByte(address | 0x3f, 0);
        ParentItemButtons.Set(memory, slot, 0);
        // clearParentItemH releases its slot without clearing other parents
        // or the A-sensitive interaction's separate bit7 publication.
        memory.SetField("wLinkTurningDisabled", (byte)(memory.ReadField("wLinkTurningDisabled") & ~(1 << (slot - 2))));
    }

    internal static int SelectPage(OracleRuntimeState memory)
    {
        int priority = 0, page = 0xd2;
        for (int candidate = 0xd2; candidate < 0xd6; candidate++)
        {
            int value = memory.ReadWramByte((candidate << 8) | 0x3f);
            if (value < priority) continue;
            priority = value;
            page = candidate;
        }
        return memory.ReadWramByte(0xd03f) >= priority ? 0xd0 : page;
    }

    internal static void SetPriority(OracleRuntimeState memory, int slot, int id, int priority)
    {
        int address = Address(slot);
        if (memory.ReadWramByte(address | 1) == id)
            memory.SetWramByte(address | 0x3f, checked((byte)priority));
    }

    private static int Address(int slot) => slot is >= 2 and <= 5 ? (0xd0 + slot) << 8
        : throw new ArgumentOutOfRangeException(nameof(slot), "Native parent slot must be $d2-$d5.");
}

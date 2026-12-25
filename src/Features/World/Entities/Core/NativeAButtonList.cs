namespace Oracles;

// bank0.s stores (object page, button byte) pairs. Removing an object leaves
// a hole which the next registration can reuse ahead of older registrations.
internal sealed class NativeAButtonList(OracleRuntimeState memory)
{
    private readonly int _start = memory.FieldAddress("wAButtonSensitiveObjectList");
    private readonly int _end = memory.FieldAddress("wAButtonSensitiveObjectListEnd");

    internal bool Add(int page)
    {
        for (int entry = _start; entry < _end; entry += 2)
        {
            if ((memory.ReadWramByte(entry) | memory.ReadWramByte(entry + 1)) != 0) continue;
            memory.SetWramByte(entry + 1, 0x71);
            memory.SetWramByte(entry, checked((byte)page));
            return true;
        }
        return false;
    }

    internal void Remove(int page)
    {
        for (int entry = _start; entry < _end; entry += 2)
        {
            if (memory.ReadWramByte(entry) != page || (memory.ReadWramByte(entry + 1) & 0xc0) != 0x40) continue;
            memory.SetWramByte(entry + 1, 0);
            memory.SetWramByte(entry, 0);
        }
    }

    internal IEnumerable<int> InteractionSlots()
    {
        for (int entry = _start; entry < _end; entry += 2)
            if (memory.ReadWramByte(entry + 1) == 0x71)
                yield return memory.ReadWramByte(entry) - 0xd0;
    }
}

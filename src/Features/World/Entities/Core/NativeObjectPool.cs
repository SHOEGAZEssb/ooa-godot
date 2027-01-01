namespace Oracles;

// ordinary object pools; ITEM and SPECIALOBJECT allocations have separate owners.
internal enum NativeObjectPool
{
    None,
    Enemy,
    Part,
    Interaction
}

// physical 64-byte compatibility view. Allocation, lifetime and observation
// validity belong to the owning object/pool, not to this view.
internal readonly struct NativeObjectSlotBytes
{
    private readonly OracleRuntimeState _memory;
    internal int Address { get; }

    internal NativeObjectSlotBytes(OracleRuntimeState memory, int address)
    {
        if (address is < 0xd000 or > 0xdfc0 || (address & 0x3f) != 0)
            throw new ArgumentOutOfRangeException(nameof(address));
        _memory = memory;
        Address = address;
    }

    internal static NativeObjectSlotBytes ForPool(OracleRuntimeState memory, NativeObjectPool pool, int slot) =>
        new(memory, AddressForPool(pool, slot));

    internal static int AddressForPool(NativeObjectPool pool, int slot)
    {
        if (slot is < 0 or >= ObjectSlotPool.Capacity)
            throw new ArgumentOutOfRangeException(nameof(slot));
        int offset = pool switch
        {
            NativeObjectPool.Interaction => 0x40,
            NativeObjectPool.Enemy => 0x80,
            NativeObjectPool.Part => 0xc0,
            _ => throw new ArgumentOutOfRangeException(nameof(pool))
        };
        return 0xd000 + slot * 0x100 + offset;
    }

    internal static NativeObjectSlotBytes ForParentItem(OracleRuntimeState memory, int slot) =>
        slot is >= 2 and <= 5 ? new(memory, 0xd000 + slot * 0x100) :
        throw new ArgumentOutOfRangeException(nameof(slot), "Native parent slot must be $02-$05.");

    private int ByteAddress(int offset) => (uint)offset < 0x40 ? Address + offset :
        throw new ArgumentOutOfRangeException(nameof(offset), $"Object slot ${Address:x4}: invalid byte ${offset:x2}.");
    internal int Read(int offset) => _memory.ReadWramByte(ByteAddress(offset));
    internal void Write(int offset, int value) => _memory.SetWramByte(ByteAddress(offset), unchecked((byte)value));
    internal void WriteChecked(int offset, int value) => _memory.SetWramByte(ByteAddress(offset), checked((byte)value));
    internal int Word(int offset) => Read(offset) | Read(offset + 1) << 8;
    internal void SetWord(int offset, int value)
    { _ = ByteAddress(offset + 1); Write(offset, value); Write(offset + 1, value >> 8); }
    internal Vector2 Position => new(Word(0x0c) / 256f, Word(0x0a) / 256f);
    internal void SetPosition(Vector2 position)
    {
        var fixedPosition = OracleObjectPosition.FromPixels(position);
        SetWord(0x0c, fixedPosition.XFixed);
        SetWord(0x0a, fixedPosition.YFixed);
    }
    internal void SetPositionHighBytes(Vector2 position, int? z = null)
    {
        Write(0x0b, OracleObjectPosition.HighByte(position.Y));
        Write(0x0d, OracleObjectPosition.HighByte(position.X));
        if (z is int height) Write(0x0f, height);
    }
    internal void CopyPositionHighBytesFrom(NativeObjectSlotBytes source)
    {
        for (int offset = 0x0b; offset <= 0x0f; offset += 2)
            Write(offset, source.Read(offset));
    }
    internal void Clear()
    { for (int offset = 0; offset < 0x40; offset++) Write(offset, 0); }
}

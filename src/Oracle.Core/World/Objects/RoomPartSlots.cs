namespace Oracle.Core;

/// <summary>One room visit's native 16 part slots, shared by projectiles, smoke and items.</summary>
internal sealed class RoomPartSlots
{
    internal const int Capacity = 16;
    private ushort _occupied;

    internal int Reserve()
    {
        for (var index = 0; index < Capacity; index++)
        {
            var mask = (ushort)(1 << index);
            if ((_occupied & mask) == 0)
            {
                _occupied |= mask;
                return index;
            }
        }
        return -1;
    }

    internal void Release(int slot) => _occupied &= (ushort)~(1 << slot);

    internal void Reset() => _occupied = 0;
}

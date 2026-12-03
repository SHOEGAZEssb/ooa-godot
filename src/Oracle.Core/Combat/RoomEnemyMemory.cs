namespace Oracle.Core;

/// <summary>Native eight-room circular cache of defeated enemy slots.</summary>
public sealed class RoomEnemyMemory
{
    private readonly byte[] _rooms = new byte[8];
    private readonly byte[] _slots = new byte[8];
    private int _tail;

    private int Find(byte room) => Array.IndexOf(_rooms, room);

    /// <summary>Admit a visit without refreshing the insertion age of an already remembered room.</summary>
    public byte Enter(byte room)
    {
        var index = Find(room);
        if (index >= 0)
            return _slots[index];
        _rooms[_tail] = room;
        _slots[_tail] = 0;
        _tail = (_tail + 1) & 7;
        return 0;
    }

    public byte DefeatedSlots(byte room)
    {
        var index = Find(room);
        return index >= 0 ? _slots[index] : (byte)0;
    }

    public void Defeat(byte room, byte slot)
    {
        if (slot is 0 or > 7)
            return;
        var index = Find(room);
        if (index >= 0)
            _slots[index] |= (byte)(1 << slot);
    }

    public void Clear()
    {
        Array.Clear(_rooms);
        Array.Clear(_slots);
        _tail = 0;
    }
}

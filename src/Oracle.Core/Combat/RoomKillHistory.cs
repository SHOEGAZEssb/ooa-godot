namespace Oracle.Core;

/// <summary>Recent logical room IDs and their defeated enemy placement bits.</summary>
public sealed class RoomKillHistory
{
    private readonly byte[] _rooms = new byte[8];
    private readonly byte[] _killed = new byte[8];
    private int _tail;

    public void Visit(byte room)
    {
        if (Array.IndexOf(_rooms, room) >= 0)
            return;

        _rooms[_tail] = room;
        _killed[_tail] = 0;
        _tail = (_tail + 1) % _rooms.Length;
    }

    public bool WasKilled(byte room, byte placement)
        => Array.IndexOf(_rooms, room) is var index && index >= 0 && (_killed[index] & (1 << placement)) != 0;

    public void RecordKill(byte room, byte placement)
    {
        var index = Array.IndexOf(_rooms, room);
        if (index >= 0)
            _killed[index] |= (byte)(1 << placement);
    }
}

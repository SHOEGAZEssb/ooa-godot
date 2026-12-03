namespace Oracle.Core;

/// <summary>Native two-axis shake shares the room's random stream.</summary>
internal sealed class RoomScreenShake
{
    private static readonly int[] Displacements = [-2, -1, 1, 2];
    private int _remaining;
    public (int X, int Y) Offset { get; private set; }

    public void Start(int updates) => _remaining = updates;

    public void Tick(OracleRandom random)
    {
        if (_remaining == 0)
        {
            Offset = default;
            return;
        }

        _remaining--;
        var y = Displacements[random.Next().Output & 3];
        var x = Displacements[random.Next().Output & 3];
        Offset = (x, y);
    }

    public void Clear()
    {
        _remaining = 0;
        Offset = default;
    }
}

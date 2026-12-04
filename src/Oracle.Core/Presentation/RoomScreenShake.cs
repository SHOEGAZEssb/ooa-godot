namespace Oracle.Core;

/// <summary>Native two-axis shake shares the room's random stream.</summary>
internal sealed class RoomScreenShake
{
    private static readonly int[] Displacements = [-2, -1, 1, 2];
    private int _remaining;
    private bool _horizontalOnly;
    public byte Magnitude { get; set; }
    public (int X, int Y) Offset { get; private set; }

    public void Start(int updates, bool horizontalOnly = false) => (_remaining, _horizontalOnly) = (updates, horizontalOnly);

    public void Tick(OracleRandom random)
    {
        if (_remaining == 0)
        {
            Offset = default;
            return;
        }

        _remaining--;
        var y = _horizontalOnly ? 0 : Displacement(random);
        var x = Displacement(random);
        Offset = (x, y);
    }

    private int Displacement(OracleRandom random)
    {
        var offset = random.Next().Output & 3;
        return Magnitude switch { 1 => offset < 2 ? -1 : 1, 2 => offset < 2 ? -3 : 3, _ => Displacements[offset] };
    }

    public void Clear()
    {
        _remaining = 0;
        Magnitude = 0;
        Offset = default;
    }
}

namespace Oracle.Core;

/// <summary>Original door-controller timing, rail replacements, and facing-specific hitboxes.</summary>
public sealed class RailDoorRules
{
    private readonly byte[] _values;
    private RailDoorRules(byte[] values) => _values = values;
    internal int InterleaveUpdates => _values[6];

    internal bool Find(byte closed, out ScreenEdge side, out byte open)
    {
        for (var index = 0; index < 4; index++)
            if (_values[8 + 4 * index] == closed)
            {
                (side, open) = ((ScreenEdge)index, _values[7 + 4 * index]);
                return true;
            }
        side = default;
        open = default;
        return false;
    }

    internal (byte Open, byte Closed, int RadiusY, int RadiusX) Facing(ScreenEdge side)
    {
        var index = 7 + 4 * (int)side;
        return (_values[index], _values[index + 1], _values[index + 2], _values[index + 3]);
    }

    public static RailDoorRules Read(Stream source, Game game)
    {
        var data = new byte[7 + 16];
        source.ReadExactly(data);
        if (!data.AsSpan(0, 5).SequenceEqual("ORRD\x01"u8) || data[5] != (byte)game || data[6] == 0 ||
            Enumerable.Range(0, 4).Any(index => data[9 + 4 * index] == 0 || data[10 + 4 * index] == 0) ||
            source.ReadByte() != -1)
            throw new InvalidDataException("Invalid rail door controller rules.");
        return new(data);
    }
}

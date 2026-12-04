namespace Oracle.Core;

/// <summary>Original sinking, hidden, and recovery clocks for an ordinary lava fall.</summary>
public sealed class LavaFallTiming
{
    private readonly byte[] _values;
    private LavaFallTiming(byte[] values) => _values = values;

    public int SinkUpdates => _values[6];
    internal LavaFall CreateFall() => new(SinkUpdates, _values[7], _values[8], _values[9]);

    public static LavaFallTiming Read(Stream source, Game game)
    {
        var data = new byte[10];
        source.ReadExactly(data);
        if (!data.AsSpan(0, 5).SequenceEqual("ORLA\x01"u8) || data[5] != (byte)game ||
            data.AsSpan(6).Contains((byte)0) || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid lava fall timing.");
        return new(data);
    }
}

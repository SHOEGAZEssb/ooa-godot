namespace Oracle.Core;

/// <summary>Native Level 1 boomerang flight speed, timing, and catch radii.</summary>
public sealed class BoomerangRules
{
    private const int VelocityStart = 10;
    private readonly byte[] _values;
    internal int OutboundUpdates => _values[6];
    internal int HomingRadius => _values[7];
    internal int CatchRadius => _values[8];
    internal int CatchUpdates => _values[9];

    private BoomerangRules(byte[] values) => _values = values;

    public static BoomerangRules Read(Stream source, Game game)
    {
        var data = new byte[VelocityStart + 32 * 4];
        source.ReadExactly(data);
        if (!data.AsSpan(0, 5).SequenceEqual("ORBM\x01"u8) || data[5] != (byte)game ||
            data[6] == 0 || data[7] <= data[8] || data[8] == 0 || data[9] == 0 || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid Level 1 boomerang rules.");
        return new(data);
    }

    internal WalkingPosition Step(WalkingPosition position, int angle)
        => ActorMotion.AddVelocity(position, _values.AsSpan(VelocityStart + angle * 4, 4));
}

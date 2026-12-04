namespace Oracle.Core;

/// <summary>Original spinner state seeds, contact geometry, turn animation, and cardinal placement offsets.</summary>
public sealed class DungeonSpinnerRules
{
    private const int SeedCount = 16;
    private const int AnimationOffset = SeedCount + 4;
    private const int TurnOffset = AnimationOffset + 24;
    private const int PathOffset = TurnOffset + 32;
    private readonly byte[] _values;

    private DungeonSpinnerRules(byte[] values) => _values = values;
    internal int RadiusY => _values[SeedCount];
    internal int RadiusX => _values[SeedCount + 1];
    internal int Cooldown => _values[SeedCount + 2];
    internal int ForcedExitUpdates => _values[SeedCount + 3];

    public static DungeonSpinnerRules Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[6];
        source.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORSU\x01"u8) || header[5] != (byte)game)
            throw new InvalidDataException("Invalid native dungeon spinner rules.");
        var data = new byte[PathOffset + 32];
        source.ReadExactly(data);
        if (source.ReadByte() != -1 || data[SeedCount] == 0 || data[SeedCount + 1] == 0 ||
            data[SeedCount + 2] == 0 || data[SeedCount + 3] < 2)
            throw new InvalidDataException("Invalid dungeon spinner geometry or timing.");
        for (var color = 0; color < 2; color++)
        {
            for (var facing = 0; facing < 4; facing++)
            {
                var direction = TurnOffset + (color * 4 + facing) * 4;
                if (data[direction + 2] >= 4 || data[direction + 3] >= 16)
                    throw new InvalidDataException("Invalid dungeon spinner direction.");
            }
            for (var frame = 0; frame < 5; frame++)
                if (data[AnimationOffset + (color * 6 + frame) * 2] == 0)
                    throw new InvalidDataException("Invalid dungeon spinner animation.");
            if (data[AnimationOffset + (color * 6 + 5) * 2 + 1] != byte.MaxValue)
                throw new InvalidDataException("Dungeon spinner animation has no completion marker.");
        }
        return new(data);
    }

    internal byte InitialMask(byte dungeon) => dungeon < SeedCount ? _values[dungeon] : (byte)0;

    internal (int Y, int X, byte Facing, int Arc) Start(bool red, int from)
    {
        var offset = TurnOffset + ((red ? 4 : 0) + from) * 4;
        return (unchecked((sbyte)_values[offset]), unchecked((sbyte)_values[offset + 1]), _values[offset + 2], _values[offset + 3]);
    }

    internal (int Updates, byte Step) Pose(bool red, int frame)
    {
        var offset = AnimationOffset + ((red ? 6 : 0) + frame) * 2;
        return (_values[offset], _values[offset + 1]);
    }

    internal (int Y, int X) Arc(int index)
    {
        var offset = PathOffset + (index & 15) * 2;
        return (unchecked((sbyte)_values[offset]), unchecked((sbyte)_values[offset + 1]));
    }
}

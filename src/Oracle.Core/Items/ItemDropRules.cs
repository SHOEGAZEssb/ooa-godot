using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Original enemy and terrain drop descriptors, probability masks, and item sets.</summary>
public sealed class ItemDropRules
{
    internal const int DescriptorCount = 0x90;
    internal const int MaskCount = 8;
    internal const int SetCount = 16;
    internal const int SetLength = 32;
    internal const int ItemCount = 16;
    private readonly byte[] _descriptors;
    private readonly ulong[] _probabilities;
    private readonly byte[] _sets;
    private readonly byte[] _subrosia;

    public ItemDropRules(Game game, ReadOnlySpan<byte> descriptors, ReadOnlySpan<ulong> probabilities,
        ReadOnlySpan<byte> sets, ReadOnlySpan<byte> subrosia)
    {
        if (descriptors.Length != DescriptorCount || probabilities.Length != MaskCount || sets.Length != SetCount * SetLength ||
            subrosia.Length != (game == Game.Seasons ? ItemCount : 0) ||
            descriptors.ToArray().Any(value => value != 0xff && (value & 31) >= SetCount) ||
            sets.ContainsAnyExceptInRange((byte)0, (byte)(ItemCount - 1)) ||
            subrosia.ContainsAnyExceptInRange((byte)0, (byte)(ItemCount - 1)))
            throw new InvalidDataException("Invalid item drop table.");
        (Game, _descriptors, _probabilities, _sets, _subrosia) =
            (game, descriptors.ToArray(), probabilities.ToArray(), sets.ToArray(), subrosia.ToArray());
    }

    public Game Game { get; }

    /// <summary>Roll for an enemy defeat using the enemy's native object ID.</summary>
    public byte? RollEnemy(byte enemy, OracleRandom random, Func<byte, bool> available, bool subrosia = false)
        => enemy < 0x80 ? Roll(enemy, random, available, subrosia) : null;

    /// <summary>Roll for a native terrain selector. Zero means the tile itself has no drop roll.</summary>
    public byte? RollTerrain(byte selector, OracleRandom random, Func<byte, bool> available, bool subrosia = false)
        => selector is > 0 and < 16 ? Roll(0x80 | selector, random, available, subrosia) : null;

    internal ulong? EnemyProbability(byte enemy)
        => enemy < 0x80 && _descriptors[enemy] != 0xff
            ? _probabilities[_descriptors[enemy] >> 5] : null;

    private byte? Roll(int ordinal, OracleRandom random, Func<byte, bool> available, bool subrosia)
    {
        var descriptor = _descriptors[ordinal];
        if (descriptor == 0xff || (_probabilities[descriptor >> 5] & (1ul << (random.Next().Output & 63))) == 0)
            return null;

        var item = _sets[(descriptor & 31) * SetLength + (random.Next().Output & 31)];
        if (subrosia && _subrosia.Length != 0)
            item = _subrosia[item];
        return available(item) ? item : null;
    }

    public void Write(Stream destination)
    {
        destination.Write("ORIR"u8);
        destination.WriteByte(1);
        destination.WriteByte((byte)Game);
        destination.Write(_descriptors);
        Span<byte> mask = stackalloc byte[8];
        foreach (var probability in _probabilities)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(mask, probability);
            destination.Write(mask);
        }
        destination.Write(_sets);
        destination.Write(_subrosia);
    }

    public static ItemDropRules Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[6];
        Span<byte> mask = stackalloc byte[8];
        var descriptors = new byte[DescriptorCount];
        var probabilities = new ulong[MaskCount];
        var sets = new byte[SetCount * SetLength];
        var subrosia = game == Game.Seasons ? new byte[ItemCount] : [];
        try
        {
            source.ReadExactly(header);
            if (!header[..4].SequenceEqual("ORIR"u8) || header[4] != 1 || header[5] != (byte)game)
                throw new InvalidDataException("Invalid item drop table header.");
            source.ReadExactly(descriptors);
            for (var index = 0; index < probabilities.Length; index++)
            {
                source.ReadExactly(mask);
                probabilities[index] = BinaryPrimitives.ReadUInt64LittleEndian(mask);
            }
            source.ReadExactly(sets);
            source.ReadExactly(subrosia);
            if (source.ReadByte() != -1)
                throw new InvalidDataException("Trailing data in item drop table.");
            return new(game, descriptors, probabilities, sets, subrosia);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated item drop table.", error);
        }
    }
}

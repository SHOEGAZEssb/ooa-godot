using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Raw native rule for a metatile: allowed sources, drop table, effect and explicit replacement.</summary>
public readonly record struct TileBreakRule(uint Sources, byte DropTable, byte Effect, byte Replacement, byte GashaMaturity = 0);

/// <summary>Breakable metatiles selected by their original collision profile, then by operation.</summary>
public sealed class BreakableTiles
{
    private const int MapSize = 6 * 256;
    private const int RowSize = 5;
    private readonly byte[] _map;
    private readonly byte[] _rules;
    private readonly byte[] _gashaMaturity;

    public BreakableTiles(Game game, ReadOnlySpan<byte> map, ReadOnlySpan<byte> rules, ReadOnlySpan<byte> gashaMaturity = default)
    {
        if (map.Length != MapSize || gashaMaturity.Length is not (0 or MapSize) ||
            gashaMaturity.ContainsAnyExceptInRange((byte)0, (byte)100) || rules.Length is 0 or > 255 * RowSize || rules.Length % RowSize != 0 ||
            map.ContainsAnyExceptInRange((byte)0, (byte)(rules.Length / RowSize)))
            throw new InvalidDataException("Invalid breakable metatile data.");
        Game = game;
        _map = map.ToArray();
        _rules = rules.ToArray();
        _gashaMaturity = gashaMaturity.ToArray();
    }

    public Game Game { get; }

    /// <summary>Resolve the native rule without applying tile, item, interaction or room-flag side effects.</summary>
    public TileBreakRule? Find(byte collisionProfile, byte metatile, byte source)
    {
        if (collisionProfile >= 6 || source >= 20)
            return null;
        var index = collisionProfile * 256 + metatile;
        var mode = _map[index];
        if (mode == 0)
            return null;
        var row = _rules.AsSpan((mode - 1) * RowSize, RowSize);
        var allowed = (uint)(BinaryPrimitives.ReadUInt16LittleEndian(row) | ((row[2] & 15) << 16));
        return (allowed & (1u << source)) == 0 ? null : new(allowed, (byte)(row[2] >> 4), row[3], row[4], _gashaMaturity.Length == 0 ? (byte)0 : _gashaMaturity[index]);
    }

    public void Write(Stream destination)
    {
        destination.Write("ORBK"u8);
        destination.WriteByte(_gashaMaturity.Length == 0 ? (byte)1 : (byte)2);
        destination.WriteByte((byte)Game);
        destination.WriteByte((byte)(_rules.Length / RowSize));
        destination.Write(_map);
        destination.Write(_rules);
        destination.Write(_gashaMaturity);
    }

    public static BreakableTiles Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[7];
        var map = new byte[MapSize];
        try
        {
            source.ReadExactly(header);
            if (!header[..4].SequenceEqual("ORBK"u8) || header[4] is not (1 or 2) || header[5] != (byte)game)
                throw new InvalidDataException("Invalid breakable metatile header.");
            var rules = new byte[header[6] * RowSize];
            source.ReadExactly(map);
            source.ReadExactly(rules);
            var maturity = header[4] == 2 ? new byte[MapSize] : [];
            source.ReadExactly(maturity);
            if (source.ReadByte() != -1)
                throw new InvalidDataException("Trailing data in breakable metatile pack.");
            return new(game, map, rules, maturity);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated breakable metatile pack.", error);
        }
    }
}

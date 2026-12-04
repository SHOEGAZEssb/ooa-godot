namespace Oracle.Core;

/// <summary>Original seed positions, satchel caps, and seasonal admission for ordinary seed trees.</summary>
public sealed class SeedTreeRules
{
    private readonly byte[] _rules;
    private readonly Game _game;
    private SeedTreeRules(byte[] rules, Game game) => (_rules, _game) = (rules, game);
    internal int Capacity(int level)
    {
        var bcd = _rules[5 + Math.Clamp(level, 1, 3)];
        return (bcd >> 4) * 10 + (bcd & 15);
    }

    internal WalkingPosition FruitPosition(WalkingPosition center, int index) => new(
        unchecked((ushort)(center.X + 256 * (sbyte)_rules[2 * index + 1])),
        unchecked((ushort)(center.Y + 256 * (sbyte)_rules[2 * index])));

    internal (byte RefillIndex, WalkingPosition Center)? AdmitEmber(RoomObjectRecord record, byte mode, RoomLayout layout)
    {
        var subtype = record.Subtype;
        if (_game == Game.Ages)
        {
            if (subtype >> 4 != 0)
                return null;
            // Ages finds the local top-left tree tile rather than having absolute actor coordinates.
            for (var y = 0; y < layout.Height; y++)
            for (var x = 0; x < layout.Width; x++)
                if (layout.TileAt(x, y) == 0x6e)
                    return ((byte)(subtype & 15), new((ushort)((x + 1) << 12), (ushort)((y + 1) << 12)));
            return null;
        }
        if (subtype >= 6 || _rules[9 + subtype * 3] != 0 || _rules[10 + subtype * 3] != mode)
            return null;
        return ((byte)System.Numerics.BitOperations.TrailingZeroCount(_rules[11 + subtype * 3]),
            new((ushort)(record.X << 8), (ushort)(record.Y << 8)));
    }

    public static SeedTreeRules Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[6];
        source.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORUT\x01"u8) || header[5] != (byte)game)
            throw new InvalidDataException("Invalid seed tree rules header.");
        var rules = new byte[game == Game.Ages ? 9 : 27];
        source.ReadExactly(rules);
        if (source.ReadByte() != -1 || !rules.AsSpan(6, 3).SequenceEqual(new byte[] { 0x20, 0x50, 0x99 }))
            throw new InvalidDataException("Unexpected seed tree rules.");
        for (var index = 9; index < rules.Length; index += 3)
            if (rules[index] > 4 || rules[index + 1] > 3 || !System.Numerics.BitOperations.IsPow2(rules[index + 2]))
                throw new InvalidDataException("Invalid seasonal seed tree.");
        return new(rules, game);
    }
}

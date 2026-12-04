namespace Oracle.Core;

internal enum GashaPrizeKind : byte
{
    HeartPiece, RingTier0, RingTier1, RingTier2, RingTier3, RingTier4, Potion, Rupees, Fairy, Hearts,
}

internal readonly record struct GashaPrize(GashaPrizeKind Kind, byte Treasure, byte Parameter, ushort Text)
{
    internal bool IsRing => Kind is >= GashaPrizeKind.RingTier0 and <= GashaPrizeKind.RingTier4;
}

/// <summary>Native game-specific spot ranks, prize odds, and payout metadata.</summary>
internal sealed class GashaPrizeTable
{
    private const int Levels = 5;
    private const int Kinds = 10;
    private readonly byte[] _levels;
    private readonly byte[] _ranks;
    private readonly byte[] _weights;
    private readonly byte[] _treasures;
    private readonly byte[] _text;
    private readonly byte[] _rings;

    private GashaPrizeTable(byte[] levels, byte[] ranks, byte[] weights, byte[] treasures, byte[] text, byte[] rings)
        => (_levels, _ranks, _weights, _treasures, _text, _rings) = (levels, ranks, weights, treasures, text, rings);

    internal static GashaPrizeTable Read(Stream source)
    {
        var levels = Read(Levels);
        var ranks = Read(GashaGrowth.SpotCount);
        var weights = Read(Levels * Levels * Kinds);
        var treasures = Read(Kinds * 2);
        var text = Read(Kinds);
        var rings = Read(34);
        if (levels[^1] != 0 || levels.Where((value, i) => i > 0 && value >= levels[i - 1]).Any() ||
            ranks.Any(rank => rank >= Levels) || text.Any(id => id is < 3 or > 8) ||
            weights.Chunk(Kinds).Any(row => row.Sum(weight => (int)weight) != 256) ||
            rings.Any(ring => ring >= UnappraisedRings.Capacity))
            throw new InvalidDataException("Invalid Gasha prize distribution.");
        return new(levels, ranks, weights, treasures, text, rings);

        byte[] Read(int count)
        {
            var bytes = new byte[count];
            source.ReadExactly(bytes);
            return bytes;
        }
    }

    internal GashaPrize Roll(byte plot, ushort maturity, bool first, bool heartAlreadyAwarded, OracleRandom rng)
    {
        var kind = GashaPrizeKind.RingTier3;
        if (!first)
        {
            var level = 0;
            while (maturity / 2 < _levels[level])
                level++;
            var offset = (_ranks[plot] * Levels + level) * Kinds;
            var draw = rng.Next().Output;
            var type = 0;
            while (draw >= _weights[offset + type])
                draw -= _weights[offset + type++];
            kind = (GashaPrizeKind)type;
            if (kind == GashaPrizeKind.HeartPiece && heartAlreadyAwarded)
                kind = GashaPrizeKind.RingTier0;
        }
        var index = (byte)kind;
        var parameter = _treasures[index * 2 + 1];
        if (kind is >= GashaPrizeKind.RingTier0 and <= GashaPrizeKind.RingTier4)
        {
            var tier = index - (byte)GashaPrizeKind.RingTier0;
            parameter = _rings[tier * 8 + (rng.Next().Output & (tier == 4 ? 1 : 7))];
        }
        return new(kind, _treasures[index * 2], parameter, (ushort)(0x3900 | _text[index]));
    }
}

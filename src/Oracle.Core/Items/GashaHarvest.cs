namespace Oracle.Core;

/// <summary>Source-backed first harvest prize choices, independent of plot growth.</summary>
public sealed class GashaHarvestRules
{
    private readonly byte[] _firstRing;

    private readonly byte[] _variants;
    private readonly byte[]? _finalSoil;

    private GashaHarvestRules(byte[] firstRing, byte[] variants, byte[]? finalSoil, GashaPrizeTable? prizes)
        => (_firstRing, _variants, _finalSoil, Prizes) = (firstRing, variants, finalSoil, prizes);

    internal GashaPrizeTable? Prizes { get; }

    internal byte DrawFirstRing(OracleRandom rng) => _firstRing[rng.Next().Output & 7];
    internal byte ShrinkVariant(byte plot) => _variants[plot];
    internal byte? FinalSoil(byte plot) => _finalSoil?[plot];

    public static GashaHarvestRules Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[6];
        source.ReadExactly(header);
        if (!header[..4].SequenceEqual("ORGH"u8) || header[4] is not (1 or 2) || header[5] != (byte)game)
            throw new InvalidDataException("Invalid Gasha harvest rules.");
        var rings = new byte[8];
        source.ReadExactly(rings);
        var variants = new byte[GashaGrowth.SpotCount];
        source.ReadExactly(variants);
        var finalSoil = game == Game.Ages ? new byte[GashaGrowth.SpotCount] : null;
        if (finalSoil is not null)
            source.ReadExactly(finalSoil);
        var prizes = header[4] == 2 ? GashaPrizeTable.Read(source) : null;
        if (rings.Any(id => id >= UnappraisedRings.Capacity) || variants.Any(id => id is < 0x3d or > 0x3f) ||
            source.ReadByte() != -1)
            throw new InvalidDataException("Invalid Gasha harvest data.");
        return new(rings, variants, finalSoil, prizes);
    }
}

/// <summary>The native flight of one cut Gasha nut, separate from the reward scene.</summary>
internal sealed class GashaNutFlight(GashaNut nut)
{
    private const byte Radius = 6;
    // The part sees the hit next update and publishes it for the following interaction update.
    private int _beforeLaunch = 2;
    private byte _angle;
    private short _verticalSpeed;
    internal GashaNut Nut { get; } = nut;
    internal WalkingPosition Position { get; private set; } = nut.Position;
    internal short Z { get; private set; }
    internal bool Launched { get; private set; }

    internal bool Tick(ActorMotion motion, WalkingPosition link)
    {
        if (!Launched)
        {
            if (--_beforeLaunch == 0)
            {
                Launched = true;
                _verticalSpeed = -0x140;
                _angle = ContactGeometry.AngleToward(Position, link, motion.ContactAngles);
            }
            return false;
        }
        if (ContactGeometry.OverlapsHeight(0, Z >> 8) &&
            ContactGeometry.Overlaps(Position, link, Radius + 6, Radius + 6))
            return true;
        Position = motion.Step(Position, _angle, speed: 5);
        (Z, _verticalSpeed) = ObjectElevation.Advance(Z, _verticalSpeed, 0x20);
        return false;
    }
}


namespace Oracles;

internal sealed record WaterTektiteBehaviorProfile(
    int SwimUpdates, int RestUpdates, int AngleMask, int AngleOffset, int FirstWaterTile,
    int WaterTileCount, int KnockbackSpeed, IReadOnlyList<byte> Speeds)
{
    internal static WaterTektiteBehaviorProfile For(string root)
    {
        var row = GeneratedTable.Load(root + "metadata/water_tektite.tsv", new("Water Tektite swim",
            GeneratedTableKeySemantics.Unique, ["swim", "rest", "angle-mask", "angle-offset", "first-water-tile",
                "water-tile-count", "recoil-speed", "source"], ["source"], headerRequired: true)).SingleRow();
        var speeds = OracleGraphicsData.ReadBytes(root + "metadata/water_tektite_speeds.bin", 16);
        return new(row.UnsignedDecimal(0), row.UnsignedDecimal(1), row.UnsignedDecimal(2), row.UnsignedDecimal(3),
            row.UnsignedDecimal(4), row.UnsignedDecimal(5), row.UnsignedDecimal(6), speeds);
    }
}

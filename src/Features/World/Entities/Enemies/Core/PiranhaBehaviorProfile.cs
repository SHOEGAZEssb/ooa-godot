namespace Oracles;

internal sealed record PiranhaBehaviorProfile(int[] SwimUpdates, int AirMode, int LeapSpeedZ, int Gravity,
    int FirstWaterTile, int WaterTileCount, int SwimRight, int SwimLeft)
{
    internal static PiranhaBehaviorProfile For(string root)
    {
        var row = GeneratedTable.Load(root + "metadata/piranha.tsv", new("Piranha swim and leap",
            GeneratedTableKeySemantics.Unique, ["wait0", "wait1", "wait2", "wait3", "air-mode", "speed-z",
                "gravity", "first-water-tile", "water-tile-count", "right", "left", "source"],
            ["source"], headerRequired: true)).SingleRow();
        return new([row.UnsignedDecimal(0), row.UnsignedDecimal(1), row.UnsignedDecimal(2), row.UnsignedDecimal(3)],
            row.UnsignedDecimal(4), row.Decimal(5), row.UnsignedDecimal(6), row.UnsignedDecimal(7),
            row.UnsignedDecimal(8), row.UnsignedDecimal(9), row.UnsignedDecimal(10));
    }
}

namespace Oracles;

internal sealed record PincerBehaviorProfile(int Slots, int ApproachDistance, int ExtendStep, int ExtendLimit,
    int HoldUpdates, int CooldownUpdates, int BodyAnimation, int SplashYOffset)
{
    internal static PincerBehaviorProfile For(string root)
    {
        var row = GeneratedTable.Load(root + "metadata/pincer.tsv", new("Pincer attack",
            GeneratedTableKeySemantics.Unique, ["slots", "approach-distance", "extend-step", "extend-limit",
                "hold-updates", "cooldown-updates", "body-animation", "splash-y-offset", "source"],
            ["source"], headerRequired: true)).SingleRow();
        return new(row.UnsignedDecimal(0), row.UnsignedDecimal(1), row.UnsignedDecimal(2), row.UnsignedDecimal(3),
            row.UnsignedDecimal(4), row.UnsignedDecimal(5), row.UnsignedDecimal(6), row.Decimal(7));
    }
}

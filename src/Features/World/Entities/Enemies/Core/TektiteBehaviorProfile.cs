namespace Oracles;

internal readonly record struct TektiteBehaviorProfile(
    int EvenSubIdWait, int OddSubIdWait, int WaitMask, int CrouchFrames,
    int SpeedRaw, int BigLeapMask, int JumpSound,
    int SmallLeapSpeedZ, int SmallLeapGravity, int BigLeapSpeedZ, int BigLeapGravity)
{
    internal static TektiteBehaviorProfile For(string root)
    {
        var row = GeneratedTable.Load(root + "metadata/tektite.tsv", new("Tektite leap",
            GeneratedTableKeySemantics.Unique, ["even-wait", "odd-wait", "wait-mask", "crouch", "speed",
                "big-leap-mask", "jump-sound", "small-speed-z", "small-gravity", "big-speed-z", "big-gravity", "source"],
            ["source"], headerRequired: true)).SingleRow();
        return new(row.UnsignedDecimal(0), row.UnsignedDecimal(1), row.UnsignedDecimal(2), row.UnsignedDecimal(3),
            row.UnsignedDecimal(4), row.UnsignedDecimal(5), row.UnsignedDecimal(6), row.Decimal(7), row.UnsignedDecimal(8),
            row.Decimal(9), row.UnsignedDecimal(10));
    }
}

namespace Oracles;

internal readonly record struct ArmosBehaviorProfile(
    int OamPalette, int SpeedRaw, int ActivationCounter, int ActivationYOffset,
    int ActiveCollisionMode, int ActiveCollisionRadius, int MovementCounter, int SpawnYOffset, int SpawnXOffset,
    int BluePalette, int BlueSpeed, int BlueMode, byte[] BlueWaits)
{
    internal static ArmosBehaviorProfile For(string root)
    {
        var row = GeneratedTable.Load(root + "metadata/armos.tsv", new("Armos statue operands",
            GeneratedTableKeySemantics.Unique,
            ["palette", "speed", "activation-counter", "activation-y-offset", "active-collision-mode",
                "active-radius", "movement-counter", "spawn-y-offset", "spawn-x-offset",
                "blue-palette", "blue-speed", "blue-mode", "blue-waits", "source"],
            ["source"], headerRequired: true)).SingleRow();
        return new(row.UnsignedDecimal(0), row.UnsignedDecimal(1), row.UnsignedDecimal(2),
            row.UnsignedDecimal(3), row.UnsignedDecimal(4), row.UnsignedDecimal(5),
            row.UnsignedDecimal(6), row.UnsignedDecimal(7), row.UnsignedDecimal(8), row.UnsignedDecimal(9),
            row.UnsignedDecimal(10), row.UnsignedDecimal(11), row.SplitRequired(12, ',').Select(byte.Parse).ToArray());
    }
}

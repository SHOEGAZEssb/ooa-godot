using System.Collections.Concurrent;

namespace Oracles;

internal sealed record SpikedBeetleBehaviorProfile(
    int WanderSpeedRaw,
    int ApproachAxisRadius,
    int ChargeInitialSpeedRaw,
    int ChargeAccelerationMask,
    int ChargeSpeedStepRaw,
    int ChargeMaximumSpeedRaw,
    int ChargeCounter,
    int WallRestFrames,
    int FlippedWaitFrames,
    int ShakeThreshold,
    int Gravity,
    int InitialSpeedZ,
    int FlippedRecoilSpeedRaw,
    int FlipBackSpeedRaw,
    int LandingApproachAxisRadius,
    int ArmoredInvincibilityFrames,
    IReadOnlyList<EnemyBehaviorValue> Sources,
    int FlippedMode,
    IReadOnlyList<EnemyBehaviorValue> ShakeXOffsets)
{
    private static readonly ConcurrentDictionary<string, SpikedBeetleBehaviorProfile> Packs = new(StringComparer.Ordinal);

    internal static SpikedBeetleBehaviorProfile For(string root) => Packs.GetOrAdd(root, Load);

    private static SpikedBeetleBehaviorProfile Load(string root)
    {
        var table = GeneratedTable.Load(root + "metadata/spiked_beetle.tsv", new("Spiked Beetle behavior",
            GeneratedTableKeySemantics.Unique, ["field", "value", "source"], ["field"], headerRequired: true));
        var fields = table.Rows.ToDictionary(row => row.RequiredString(0), StringComparer.Ordinal);
        EnemyBehaviorValue Read(string key)
        {
            if (!fields.Remove(key, out var row))
                throw new InvalidOperationException($"{table.Path}: missing Spiked Beetle field '{key}'.");
            return new(row.Decimal(1), row.RequiredString(2));
        }

        int flippedMode = Read("flipped-mode").Value;
        if ((uint)flippedMode >= ObjectCollisionDatabase.For(root).ModeCount)
            throw new InvalidOperationException($"{table.Path}: flipped collision mode ${flippedMode:x2} is outside objectCollisionTable.");
        var shake = Enumerable.Range(0, 4).Select(index => Read($"shake-{index}")).ToArray();
        var sources = new List<EnemyBehaviorValue>();
        int Operand(string key)
        {
            var value = Read(key);
            sources.Add(value);
            return value.Value;
        }

        var profile = new SpikedBeetleBehaviorProfile(
            Operand("wander-speed"), Operand("approach-radius"), Operand("charge-speed"),
            Operand("acceleration-mask"), Operand("speed-step"), Operand("maximum-speed"),
            Operand("charge-counter"), Operand("wall-rest"), Operand("flipped-wait"),
            Operand("shake-threshold"), Operand("gravity"), Operand("initial-speed-z"),
            Operand("recoil-speed"), Operand("flip-back-speed"), Operand("landing-radius"),
            Operand("armored-invincibility"), sources, flippedMode, shake);
        if (fields.Count != 0)
            throw new InvalidOperationException($"{table.Path}: unknown Spiked Beetle fields {string.Join(", ", fields.Keys)}.");
        return profile;
    }
}


namespace Oracles;

internal static class ValidationCaseRanges
{
    internal static IReadOnlyList<(int First, int Count)> Create(int domain, int size)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(domain);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
        var ranges = new List<(int, int)>();
        for (int first = 0; first < domain; first += Math.Min(size, domain - first))
            ranges.Add((first, Math.Min(size, domain - first)));
        return ranges;
    }

    internal static void SeedTimingWeights(IEnumerable<ValidationScenario> scenarios, Dictionary<string, double> weights)
    {
        // an existing complete profile names the former unsplit scenario.
        // Distribute that cost across its new ranges until measured individual
        // costs exist. Explicit range measurements always take precedence.
        foreach (var family in scenarios.Where(scenario => scenario.TimingFamily is not null)
                     .GroupBy(scenario => scenario.TimingFamily!))
        {
            var missing = family.Where(scenario => !weights.ContainsKey(scenario.Name)).ToArray();
            if (missing.Length == 0) continue;
            if (!weights.TryGetValue(family.Key, out double total))
            {
                // A timing profile may predate new ranges. Estimate a missing
                // range from the measured sibling cost per domain fraction,
                // rather than the much smaller global median scenario.
                double measuredFraction = 0;
                foreach (var scenario in family)
                    if (weights.TryGetValue(scenario.Name, out double elapsed))
                    {
                        total += elapsed;
                        measuredFraction += scenario.TimingFraction;
                    }
                if (measuredFraction <= 0) continue;
                total /= measuredFraction;
            }
            foreach (var scenario in missing)
                weights.Add(scenario.Name, total * scenario.TimingFraction);
        }
    }
}

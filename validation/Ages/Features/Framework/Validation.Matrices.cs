using System.Threading.Tasks;

namespace Oracles;

public sealed partial class ValidationRoot
{
    private string _executingValidationName = "";

    private void RegisterValidationMatrix(Action<int, int> run, int domain, int rangeSize,
        bool usesAgesFixture = true) => RegisterValidationMatrixCore(run.Method.Name, domain, rangeSize,
            (first, count) => (Action)(() => run(first, count)), usesAgesFixture);

    private void RegisterValidationMatrix(Func<int, int, Task> run, int domain, int rangeSize,
        bool usesAgesFixture = true) => RegisterValidationMatrixCore(run.Method.Name, domain, rangeSize,
            (first, count) => (Func<Task>)(() => run(first, count)), usesAgesFixture);

    private void RegisterValidationMatrixCore(string family, int domain, int rangeSize,
        Func<int, int, Delegate> makeRange, bool usesAgesFixture)
    {
        // preserve the original exact focused command as one complete-family
        // execution. Full runs register disjoint ranges instead of a duplicate.
        var ranges = ValidationCaseRanges.Create(domain, rangeSize);
        if (_validationFilters?.Contains(family) == true)
        {
            _registeredValidations.Add(new(family, makeRange(0, domain), true, UsesAgesFixture: usesAgesFixture));
            return;
        }
        foreach (var (first, count) in ranges)
        {
            string name = $"{family}Range{first:D2}To{first + count - 1:D2}";
            _registeredValidations.Add(new(name, makeRange(first, count), true, family, (double)count / domain,
                UsesAgesFixture: usesAgesFixture));
        }
    }

    private void VerifyValidationMatrixCases(string family, int first, int count, int domain, int cases, int expected)
    {
        FailIf(first < 0 || count < 1 || first + count > domain || cases != expected,
            $"{family} range {first}/{count} of {domain}: executed {cases} cases, expected {expected}.");
        GD.Print($"VALIDATION_CASES name={_executingValidationName} family={family} first={first} count={count} domain={domain} cases={cases}");
    }

    [Godot.IgnoreMember]
    private static void ValidateMatrixRangePlanning()
    {
        foreach (var (domain, size) in new[] { (32, 4), (4, 1), (7, 2), (1, 8) })
        {
            var ranges = ValidationCaseRanges.Create(domain, size);
            int[] coverage = ranges.SelectMany(range => Enumerable.Range(range.First, range.Count)).ToArray();
            FailIf(!coverage.SequenceEqual(Enumerable.Range(0, domain)) ||
                coverage.Distinct().Count() != domain || ranges.Any(range => range.Count < 1 || range.Count > size),
                "Matrix ranges must cover each original domain value once, including a short final range.");
        }
        foreach (var (domain, size) in new[] { (0, 4), (4, 0), (-1, 1) })
        {
            bool rejected = false;
            try { ValidationCaseRanges.Create(domain, size); }
            catch (ArgumentOutOfRangeException) { rejected = true; }
            FailIf(!rejected, "Empty or negative matrix domains/ranges must fail before registration.");
        }
        Action body = static () => { };
        ValidationScenario[] scenarios = [new("ValidateRangeA", body, true, "ValidateFamily", .25),
            new("ValidateRangeB", body, true, "ValidateFamily", .75), new("ValidateOther", body, false)];
        var weights = new Dictionary<string, double> { ["ValidateFamily"] = 400, ["ValidateRangeA"] = 50 };
        ValidationCaseRanges.SeedTimingWeights(scenarios, weights);
        FailIf(weights["ValidateRangeA"] != 50 || weights["ValidateRangeB"] != 300 || weights.ContainsKey("ValidateOther"),
            "Historical family cost must seed only missing range weights without overwriting measurements.");

        var partial = new Dictionary<string, double> { ["ValidateRangeA"] = 50 };
        ValidationCaseRanges.SeedTimingWeights(scenarios, partial);
        FailIf(partial["ValidateRangeA"] != 50 || partial["ValidateRangeB"] != 150 ||
            partial.ContainsKey("ValidateOther"),
            "A partial matrix timing profile must estimate missing sibling ranges without overwriting observations.");
        var empty = new Dictionary<string, double>();
        ValidationCaseRanges.SeedTimingWeights(scenarios, empty);
        FailIf(empty.Count != 0, "A family without any timing evidence must use the ordinary scheduler fallback.");

        string[] names = ["ValidateA", "ValidateB"];
        ValidateRequestedScenarios(names, null);
        ValidateRequestedScenarios(names, new(["ValidateB", "ValidateA", "ValidateA"], StringComparer.Ordinal));
        foreach (string missing in new[] { "ValidateMissing", "validateA", "" })
        {
            bool rejected = false;
            try { ValidateRequestedScenarios(names, new(["ValidateA", missing], StringComparer.Ordinal)); }
            catch (InvalidOperationException exception) { rejected = exception.Message.Contains($"'{missing}'"); }
            FailIf(!rejected, "Every focused name must resolve exactly before any selected scenario executes.");
        }
        var selection = new ValidationRoot();
        try
        {
            Action<int, int> run = selection.ValidateFloormasterPlacementPublicationRom;
            string family = run.Method.Name;
            selection._validationFilters = new([family, "ValidateOther"], StringComparer.Ordinal);
            selection.RegisterValidationMatrix(run, 8, 4);
            FailIf(selection._registeredValidations.Count != 1 || selection._registeredValidations[0].Name != family,
                "A matrix family in a batch must register one complete-family execution.");
            selection._registeredValidations.Clear();
            selection._validationFilters = new([$"{family}Range00To03", "ValidateOther"], StringComparer.Ordinal);
            selection.RegisterValidationMatrix(run, 8, 4);
            FailIf(!selection._registeredValidations.Select(scenario => scenario.Name)
                .SequenceEqual(new[] { $"{family}Range00To03", $"{family}Range04To07" }),
                "Selecting a matrix range must preserve its ordered, disjoint registrations.");
            selection._registeredValidations.Clear();
            selection._validationFilters = null;
            Func<int, int, Task> asyncRun = selection.ValidateSeasonsOldManPaymentRom;
            selection.RegisterValidationMatrix(asyncRun, 7, 1, usesAgesFixture: false);
            FailIf(selection._registeredValidations.Count != 7 ||
                selection._registeredValidations.Any(scenario => scenario.Run is not Func<Task> ||
                    scenario.UsesAgesFixture || !scenario.RequiresRom ||
                    scenario.TimingFamily != asyncRun.Method.Name || scenario.TimingFraction != 1.0 / 7),
                "Async ranges must preserve their host fixture and ROM/weight requirements.");
        }
        finally { selection.Free(); }
    }
}

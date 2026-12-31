
namespace Oracles;

/// <summary>Typed runtime view of parentItemCode_feather and the top-down linkUpdateInAir branch.</summary>
internal sealed class TopDownAirDatabase
{
    public string AssetRoot { get; }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<TopDownAirDatabase>> Packs = new(StringComparer.Ordinal);
    internal static TopDownAirDatabase For(string assetRoot) => Packs.GetOrAdd(assetRoot,
        static root => new Lazy<TopDownAirDatabase>(() => new TopDownAirDatabase(root))).Value;

    private readonly Dictionary<string, int> _constants = new();

    internal TopDownAirParameters Parameters => new(
        Gravity: Constant("gravity"),
        ReducedGravity: Constant("reduced-gravity"),
        MaximumFallSpeed: Constant("maximum-fall-speed"),
        JumpSpeedZ: Constant("jump-speed-z"),
        HoleStandingCounter: Constant("hole-standing-counter"),
        IceVelocityInterval: Constant("ice-velocity-interval"),
        JumpSound: Constant("jump-sound"),
        LandSound: Constant("land-sound"),
        AnimationPhaseDurations:
        [
            Constant("animation-phase-0"),
            Constant("animation-phase-1"),
            Constant("animation-phase-2")
        ],
        CompanionMountAngle: Constant("companion-mount-angle"),
        CompanionJumpSpeedRaw: Constant("companion-jump-speed-raw"),
        CompanionJumpSpeedZ: Constant("companion-jump-speed-z"),
        CompanionDismountZ: Constant("companion-dismount-z"),
        CompanionDismountAngle: Constant("companion-dismount-angle"),
        CapeLevel: Constant("cape-level"),
        CapeSpeedZ: Constant("cape-speed-z"),
        CapeMinimumSpeedZ: Constant("cape-minimum-speed-z"),
        CapeAnimationDurations: [Constant("cape-phase-0"),Constant("cape-phase-1")],
        CapeSound: Constant("cape-sound"));

    private TopDownAirDatabase(string assetRoot)
    {
        AssetRoot = assetRoot;

        GeneratedTable table = GeneratedTable.Load(
            AssetRoot + "metadata/top_down_air_constants.tsv",
            new GeneratedTableSchema(
                "top-down Link air constants",
                GeneratedTableKeySemantics.Unique,
                ["key", "value", "source"],
                ["key"],
                headerRequired: true));
        foreach (GeneratedTableRow row in table.Rows)
            _constants.Add(row.RequiredString(0), row.Decimal(1));

        TopDownAirParameters parameters = Parameters;
        bool seasons = OracleAssetPack.GameFor(assetRoot) == OracleGame.Seasons;
        if (_constants.Count != 22 ||
            parameters.Gravity != 0x20 ||
            parameters.ReducedGravity != 0x0a ||
            parameters.MaximumFallSpeed != 0x0300 ||
            parameters.JumpSpeedZ != -0x01e0 ||
            parameters.HoleStandingCounter != 4 ||
            parameters.IceVelocityInterval != 6 ||
            parameters.JumpSound != SoundId.SndJump ||
            parameters.LandSound != SoundId.SndLand ||
            parameters.CompanionMountAngle != 0x81 ||
            parameters.CompanionJumpSpeedRaw != 0x14 ||
            parameters.CompanionJumpSpeedZ != -0x01c0 ||
            parameters.CompanionDismountZ != -8 ||
            parameters.CompanionDismountAngle != 0xff ||
            !parameters.AnimationPhaseDurations.AsSpan().SequenceEqual(
                [9, 9, 6]) ||
            parameters.CapeLevel != (seasons ? 2 : 0) || parameters.CapeSpeedZ != (seasons ? -128 : 0) ||
            parameters.CapeMinimumSpeedZ != (seasons ? 256 : 0) || parameters.CapeSound != (seasons ? SoundId.SndThrow : 0) ||
            !parameters.CapeAnimationDurations.AsSpan().SequenceEqual(seasons ? [6,40] : [0,0]))
        {
            throw new InvalidOperationException(
                $"{AssetRoot}: imported native Link air/Cape data is incomplete.");
        }
    }

    private int Constant(string key) =>
        _constants.TryGetValue(key, out int value)
            ? value
            : throw new KeyNotFoundException(
                $"Top-down Link air constant '{key}' was not imported.");
}

internal readonly record struct TopDownAirParameters(
    int Gravity,
    int ReducedGravity,
    int MaximumFallSpeed,
    int JumpSpeedZ,
    int HoleStandingCounter,
    int IceVelocityInterval,
    int JumpSound,
    int LandSound,
    int[] AnimationPhaseDurations,
    int CompanionMountAngle,
    int CompanionJumpSpeedRaw,
    int CompanionJumpSpeedZ,
    int CompanionDismountZ,
    int CompanionDismountAngle,
    int CapeLevel,
    int CapeSpeedZ,
    int CapeMinimumSpeedZ,
    int[] CapeAnimationDurations,
    int CapeSound);

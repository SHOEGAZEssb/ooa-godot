using static Oracles.EnemyBehaviorTables;

namespace Oracles;

internal sealed class EnemyWeaponTables
{
    private static readonly Lazy<EnemyWeaponTables> Seasons = new(() =>
    {
        var groups = ReadGroups(SeasonsGameContent.AssetRoot + "metadata/enemy_weapon_tables.tsv", out var table);
        var result = new EnemyWeaponTables(groups, OracleGame.Seasons);
        if (groups.Count != 0) throw new InvalidOperationException($"{table.Rows.Count} Seasons enemy rows include unclaimed groups.");
        return result;
    });

    internal static EnemyWeaponTables For(string assetRoot) =>
        OracleAssetPack.GameFor(assetRoot) == OracleGame.Seasons ? Seasons.Value : EnemyBehaviorTables.For(assetRoot).Weapons;

    internal IReadOnlyList<EnemyBehaviorValue> Gibdo { get; }
    internal IReadOnlyList<EnemyBehaviorValue> GibdoCollisionEffects { get; }
    internal IReadOnlyList<EnemyBehaviorValue> GibdoActiveCollisions { get; }
    internal ArmoredSwordAttackerKnockbackProfile
        ArmoredSwordAttackerKnockback { get; }
    internal IReadOnlyList<EnemyBehaviorValue> ArrowDarknutDirectionMask { get; }
    internal IReadOnlyList<EnemyBehaviorValue> ArrowDarknutCollisionEffects { get; }
    internal IReadOnlyList<EnemyBehaviorValue> IronMaskState { get; }
    internal IReadOnlyList<EnemyBehaviorValue> IronMaskWalkCounters { get; }
    internal IReadOnlyList<EnemyBehaviorValue> IronMaskStandCounters { get; }
    internal IReadOnlyList<EnemyBehaviorValue> IronMaskCollisionMask { get; }
    internal IReadOnlyList<EnemyBehaviorValue> IronMaskMaskedEffects { get; }
    internal IReadOnlyList<EnemyBehaviorValue> IronMaskUnmaskedEffects { get; }
    internal BubbleBehaviorProfile Bubble { get; }
    internal EnemyProjectileVisualRecord WizzrobeProjectile { get; }
    internal EnemyProjectileVisualRecord LynelBeam { get; }
    internal int DarknutMode { get; }
    internal int BlockedStalfosMode { get; }
    internal int BlockedDarknutMode { get; }
    internal IReadOnlyList<EnemyBehaviorValue> LynelState { get; }
    internal IReadOnlyList<EnemyBehaviorValue> LynelTurnMasks { get; }
    internal IReadOnlyList<EnemyBehaviorValue> LynelActiveCollisions { get; }
    internal IReadOnlyList<EnemyBehaviorValue> LynelEffects { get; }
    internal IReadOnlyList<EnemyBehaviorValue> LynelBeamData { get; }
    internal IReadOnlyList<EnemyBehaviorValue> LynelBeamState { get; }
    internal IReadOnlyList<EnemyBehaviorValue> LynelBeamOffsets { get; }
    internal IReadOnlyList<EnemyBehaviorValue> LynelBeamActiveCollisions { get; }
    internal IReadOnlyList<EnemyBehaviorValue> LynelBeamEffects { get; }
    internal WizzrobeBehaviorProfile Wizzrobe { get; }
    internal SwordEnemyBehaviorProfile SwordEnemy { get; }
    internal IReadOnlyList<EnemyBehaviorValue> SwordDarknutChase { get; }
    internal IReadOnlyList<EnemyBehaviorValue> SwordEnemyActiveCollisions { get; }
    internal IReadOnlyList<EnemyBehaviorValue> SwordEnemyAngleAnimations { get; }
    internal IReadOnlyList<EnemyBehaviorValue> SwordEnemyBlockingBits { get; }
    internal IReadOnlyList<EnemyBehaviorValue> EnemySwordOffsets { get; }
    internal IReadOnlyList<EnemyBehaviorValue> EnemySwordRadii { get; }
    internal IReadOnlyList<EnemyBehaviorValue> EnemySwordPartData { get; }
    internal IReadOnlyList<EnemyBehaviorValue> EnemySwordCollisionEffects { get; }

    internal EnemyWeaponTables(Dictionary<(string Owner, string Table), List<EnemyBehaviorPair>> groups, OracleGame game)
    {
        EnemyBehaviorValue[] armoredAttackerKnockbackValues = TakeValues(
            groups,
            "common-enemy",
            "armored-sword-attacker-knockback-frames",
            3);
        ArmoredSwordAttackerKnockback = new(
            armoredAttackerKnockbackValues[0].Value,
            armoredAttackerKnockbackValues[1].Value,
            armoredAttackerKnockbackValues[2].Value,
            armoredAttackerKnockbackValues);
        ArrowDarknutDirectionMask = TakeValues(groups, "arrow-darknut", "direction-mask", 1);
        ArrowDarknutCollisionEffects = TakeValues(groups, "arrow-darknut", "collision-effects", 32);
        IronMaskState = TakeValues(groups,"iron-mask","state",game == OracleGame.Ages ? 9 : 4);
        IronMaskWalkCounters = TakeValues(groups,"iron-mask","walk-counters",8);
        IronMaskStandCounters = TakeValues(groups,"iron-mask","stand-counters",4);
        IronMaskCollisionMask = TakeValues(groups,"iron-mask","collision-mask",32);
        IronMaskMaskedEffects = TakeValues(groups,"iron-mask",game == OracleGame.Ages ? "effects-1d" : "effects-1c",32);
        IronMaskUnmaskedEffects = TakeValues(groups,"iron-mask",game == OracleGame.Ages ? "effects-53" : "effects-50",32);
        Gibdo = TakeValues(groups, "gibdo", "state-profile", 7);
        GibdoCollisionEffects = TakeValues(groups, "gibdo", "collision-effects", 32);
        GibdoActiveCollisions = TakeValues(groups, "gibdo", "active-collisions", 32);
        Bubble = new(TakeValues(groups, "bubble", "state-profile", 7),
            TakeValues(groups, "bubble", "collision-effects", 32),
            TakeValues(groups, "bubble", "active-collisions", 32));
        const int seasonsDarknut = 0x1f, seasonsBlockedStalfos = 0x52, seasonsBlockedDarknut = 0x53;
        DarknutMode = game == OracleGame.Seasons ? seasonsDarknut : EnemyCollisionMode.Darknut;
        BlockedStalfosMode = game == OracleGame.Seasons ? seasonsBlockedStalfos : EnemyCollisionMode.StalfosBlockedWithSword;
        BlockedDarknutMode = game == OracleGame.Seasons ? seasonsBlockedDarknut : EnemyCollisionMode.DarknutBlockedWithSword;
        LynelState = TakeValues(groups,"lynel","state",7);
        LynelTurnMasks = TakeValues(groups,"lynel","turn-masks",3);
        LynelActiveCollisions = TakeValues(groups,"lynel","active-collisions",32);
        LynelEffects = TakeValues(groups,"lynel","effects",32);
        LynelBeamData = TakeValues(groups,"lynel-beam","part-data",8);
        LynelBeamState = TakeValues(groups,"lynel-beam","state",4);
        LynelBeamOffsets = TakeValues(groups,"lynel-beam","offsets",16);
        LynelBeamActiveCollisions = TakeValues(groups,"lynel-beam","active-collisions",32);
        LynelBeamEffects = TakeValues(groups,"lynel-beam","effects",32);
        SwordEnemyAngleAnimations = TakeValues(groups, "sword-enemy", "angle-to-animation", 32);
        SwordEnemyBlockingBits = TakeValues(groups, "sword-enemy", "blocking-angle-bits", 16);
        SwordDarknutChase = TakeValues(groups, "sword-enemy", "darknut-chase", 2);
        SwordEnemyActiveCollisions = TakeValues(groups, "sword-enemy", "active-collisions", 32);
        int[] modes = [EnemyCollisionMode.BurnableEnemy, DarknutMode, BlockedStalfosMode, BlockedDarknutMode];
        foreach (int mode in modes)
            _ = TakeValues(groups, "sword-enemy", $"collision-{mode:x2}", 32); // validate source rows; collision lookup belongs to ObjectCollisionDatabase.
        EnemySwordOffsets = TakeValues(groups, "enemy-sword", "offsets", 16);
        EnemySwordRadii = TakeValues(groups, "enemy-sword", "radii", 4);
        EnemySwordPartData = TakeValues(groups, "enemy-sword", "part-data", 8);
        EnemySwordCollisionEffects = TakeValues(groups, "enemy-sword", "collision-effects", 32);
        var values = TakeValues(groups, "sword-enemy", "state-profile", 12);
        SwordEnemy = new(
            values[0].Value,
            values[1].Value,
            values[2].Value,
            values[3].Value,
            values[4].Value,
            values[5].Value,
            values[6].Value,
            values[7].Value,
            values[8].Value,
            Array.ConvertAll(
                values[9..],
                static value => value.Value),
            values);
        Wizzrobe = new(TakeValues(groups, "wizzrobe", "state-profile", 30),
            TakeValues(groups, "wizzrobe", "hook-recovery", 6),
            TakeValues(groups, "wizzrobe", "collision-effects", 32), TakeValues(groups, "wizzrobe", "active-collisions", 32),
            TakeValues(groups, "wizzrobe-projectile", "part-data", 8), TakeValues(groups, "wizzrobe-projectile", "state-profile", 2),
            TakeValues(groups, "wizzrobe-projectile", "collision-effects", 32), TakeValues(groups, "wizzrobe-projectile", "active-collisions", 32));

        string assetRoot = OracleAssetPack.ForGame(game);
        var beamPoses = GeneratedTable.Load(assetRoot + "effects/lynel_beam.tsv",
            new GeneratedTableSchema("PART_LYNEL_BEAM $1b", GeneratedTableKeySemantics.Unique,
                ["animation-index", "sprite", "tile-base", "palette", "source-grayscale-inverted", "animation", "source"],
                ["animation-index"], headerRequired: true));
        if (beamPoses.Rows.Count != 4) throw new InvalidOperationException("PART$1b requires four directional poses.");
        var firstBeam = beamPoses.Rows[0];
        string[] beamAnimations = new string[4];
        for (int i = 0; i < 4; i++)
        {
            var row = beamPoses.Rows[i];
            if (row.UnsignedDecimal(0) != i || row.RequiredString(1) != firstBeam.RequiredString(1) ||
                row.UnsignedDecimal(2) != 26 || row.UnsignedDecimal(3) != 5 || row.Boolean01(4) != firstBeam.Boolean01(4))
                throw row.Invalid(0, "ordered PART$1b directional pose with source graphics");
            beamAnimations[i] = row.RequiredString(5);
        }
        LynelBeam = new(assetRoot, [firstBeam.RequiredString(1)], 26, 5, firstBeam.Boolean01(4), beamAnimations);
        var wizzrobePoses = GeneratedTable.Load(assetRoot + "effects/wizzrobe_projectile.tsv",
            new GeneratedTableSchema("PART_WIZZROBE_PROJECTILE $1f", GeneratedTableKeySemantics.Unique,
                ["animation-index", "sprite", "tile-base", "palette", "source-grayscale-inverted", "animation", "source"],
                ["animation-index"], headerRequired: true));
        if (wizzrobePoses.Rows.Count != 4) throw new InvalidOperationException("PART$1f requires four directional poses.");
        var firstPose = wizzrobePoses.Rows[0];
        string[] poses = new string[4];
        for (int i = 0; i < poses.Length; i++)
        {
            var pose = wizzrobePoses.Rows[i];
            if (pose.UnsignedDecimal(0) != i || pose.RequiredString(1) != firstPose.RequiredString(1) ||
                pose.UnsignedDecimal(2) != firstPose.UnsignedDecimal(2) || pose.UnsignedDecimal(3) != firstPose.UnsignedDecimal(3) ||
                pose.Boolean01(4) != firstPose.Boolean01(4)) throw pose.Invalid(0, "ordered PART$1f directional pose with matching graphics");
            poses[i] = pose.RequiredString(5);
        }
        WizzrobeProjectile = new(assetRoot, [firstPose.RequiredString(1)], firstPose.UnsignedDecimal(2),
            firstPose.UnsignedDecimal(3), firstPose.Boolean01(4), poses);
    }
}

internal readonly record struct EnemyProjectileVisualRecord(string AssetRoot, string[] Sprites, int TileBase, int Palette, bool SourceGrayscaleInverted, string[] Animations);

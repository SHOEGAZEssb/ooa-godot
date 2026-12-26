namespace Oracles;

internal sealed class CommonEnemyMotion
{
    internal static CommonEnemyMotion Shared { get; } = LoadShared();
    internal ArmMimicBehaviorProfile ArmMimic { get; }
    internal CheepCheepBehaviorProfile CheepCheep { get; }
    internal CrowBehaviorProfile Crow { get; }
    internal OffscreenCrowProfile OffscreenCrow { get; }
    internal LeeverBehaviorProfile Leever { get; }
    internal MoldormBehaviorProfile Moldorm { get; }
    internal WhispBehaviorProfile Whisp { get; }
    internal PeahatBehaviorProfile Peahat { get; }
    internal SpinyBeetleBehaviorProfile SpinyBeetle { get; }
    internal BabyCuccoBehaviorProfile BabyCucco { get; }

    private static CommonEnemyMotion LoadShared()
    {
        var groups = EnemyBehaviorTables.ReadGroups(OracleAssetPack.CommonRoot + "metadata/enemy_motion.tsv", out _);
        var motion = new CommonEnemyMotion(groups, loadSharedBabyCucco: true);
        if (groups.Count != 0) throw new InvalidOperationException("Unclaimed common enemy movement tables.");
        return motion;
    }

    internal CommonEnemyMotion(Dictionary<(string Owner, string Table), List<EnemyBehaviorPair>> groups, bool loadSharedBabyCucco = false)
    {
        var values = EnemyBehaviorTables.TakeValues(groups, "arm-mimic", "state-profile", 5);
        ArmMimic = new(
            values[0].Value,
            values[1].Value,
            values[2].Value,
            values[3].Value,
            values[4].Value,
            values);
        values = EnemyBehaviorTables.TakeValues(groups, "cheep-cheep", "state-profile", 2);
        CheepCheep = new(values[0].Value, values[1].Value, values);
        values = EnemyBehaviorTables.TakeValues(groups, "crow", "state-profile", 6);
        Crow = new(
            values[0].Value,
            values[1].Value,
            values[2].Value,
            values[3].Value,
            values[4].Value,
            values[5].Value,
            values);

        values = EnemyBehaviorTables.TakeValues(groups, "crow", "offscreen-state", 11);
        OffscreenCrow = new(
            values[0].Value, values[1].Value, values[2].Value, values[3].Value, values[4].Value,
            values[5].Value, values[6].Value, values[7].Value, values[8].Value, values[9].Value, values[10].Value,
            EnemyBehaviorTables.TakeValues(groups, "crow", "offscreen-spawns", 16),
            EnemyBehaviorTables.TakeValues(groups, "crow", "offscreen-speeds", 8));
        values = EnemyBehaviorTables.TakeValues(groups, "leever", "state-profile", 6);
        Leever = new(
            values[0].Value, values[1].Value, values[2].Value,
            values[3].Value, values[4].Value, values[5].Value,
            EnemyBehaviorTables.TakeValues(groups, "leever", "underground-counters", 4),
            EnemyBehaviorTables.TakeValues(groups, "leever", "link-relative-offsets", 16),
            values);
        values = EnemyBehaviorTables.TakeValues(groups, "moldorm", "state-profile", 10);
        Moldorm = new(
            values[0].Value,
            values[1].Value,
            values[2].Value,
            values[3].Value,
            values[4].Value,
            values[5].Value,
            values[6].Value,
            values[7].Value,
            values[8].Value,
            values[9].Value,
            values);
        values = EnemyBehaviorTables.TakeValues(groups, "whisp", "state-profile", 1);
        Whisp = new(values[0].Value, values);
        values = EnemyBehaviorTables.TakeValues(groups, "peahat", "state-profile", 12);
        Peahat = new(
            values[0].Value,
            values[1].Value,
            values[2].Value,
            values[3].Value,
            Array.ConvertAll(
                values[4..],
                static value => value.Value),
            values,
            EnemyBehaviorTables.TakeValues(groups, "peahat", "speeds", 9),
            EnemyBehaviorTables.TakeValues(groups, "peahat", "animation-frequencies", 8));
        if (loadSharedBabyCucco)
        {
            values = EnemyBehaviorTables.TakeValues(groups, "baby-cucco", "state-profile", 6);
            BabyCucco = new(values[0].Value, values[1].Value, values[2].Value,
                values[3].Value, values[4].Value, values[5].Value, values);
        }
        else BabyCucco = Shared.BabyCucco; // the legacy Ages catalog has no duplicate Baby Cucco rows.
        values = EnemyBehaviorTables.TakeValues(groups, "spiny-beetle", "state-profile", 10);
        SpinyBeetle = new(
            values[0].Value,
            values[1].Value,
            values[2].Value,
            values[3].Value,
            values[4].Value,
            values[5].Value,
            values[6].Value,
            values[7].Value,
            values[8].Value,
            values[9].Value,
            values);
    }
}

internal readonly record struct OffscreenCrowProfile(
    int AttackLimit, int FirstDelayFrames, int SecondDelayFrames, int HoverFrames, int RetargetFrames,
    int EntrySpeedRaw, int InitialChargeSpeedRaw, int FlightZ, int QuadrantY, int QuadrantX, int AccelerationLimit,
    IReadOnlyList<EnemyBehaviorValue> Spawns, IReadOnlyList<EnemyBehaviorValue> Speeds);

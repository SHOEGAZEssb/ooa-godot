using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadBossProfiles()
    {
        if (_ages) return;
        Profile("aquamentus",
            ("falling-speeds", "aquamentus_fallingSpeeds", 16),
            ("fire-delays", "aquamentus_projectileFireDelayCounters", 5),
            ("charge-probabilities", "aquamentus_chargeProbabilities", 4),
            ("collision-boxes", "aquamentus_collisionBoxSizes", 12),
            ("body-animations", "aquamentus_animations", 6),
            ("horn-animations", "aquamentus_horn_updateAnimation@animations", 10),
            ("horn-offsets", "aquamentus_hornXYOffsets", 18),
            ("palette", "paletteData4890", 4),
            ("attacker-recoil", "applyDamageToLink@damageTypeTable", 3));
        Profile("dodongo",
            ("walk-waits", "dodongo_state9@counter1Vals", 8),
            ("radii", "dodongo_state9@collisionRadii", 4),
            ("walk-probes", "dodongo_checkTileInFront@positionOffsets", 8),
            ("mouth", "dodongo_checkEatBomb@positionOffsets", 8),
            ("attacks", "dodongo_initiateNextAttack@attackPattern", 2),
            ("slimming", "dodongo_updateAnimationWhileSlimmingDown@counter2Vals", 7),
            ("projectile-offsets", "table_70f3", 4),
            ("palette", "paletteData4898", 4));
        Profile("poison_moth",
            ("turns", "mothula_updateCounter1ForCirclingRoom@counterVals", 16),
            ("durations", "mothula_initializeStateB@var34Vals", 4),
            ("heights", "mothula_updateZPosAndOamFlagsForStateE@zPositions", 8),
            ("flags", "mothula_updateZPosAndOamFlagsForStateE@oamFlags", 4),
            ("children", "enemyCode47@seasonsTable_0d_7017", 10),
            ("flames", "table_71fc", 8),
            ("palette", "paletteData48a0", 8),
            ("hops", "enemyCode72@table_4c09", 8),
            ("edges", "table_4d0c", 4));

        void Profile(string actor, params (string Name, string Label, int Count)[] ranges)
        {
            bool source = actor == "aquamentus";
            var rows = new StringBuilder(source ? "# profile\tindex\tvalue\tsource\n" : "# profile\tindex\tvalue\n");
            foreach (var (name, label, count) in ranges)
            {
                int start = _symbols[label];
                for (int i = 0; i < count; i++)
                {
                    int value = name switch
                    {
                        "palette" when actor != "poison_moth" => Word(start + i * sizeof(ushort)),
                        "attacker-recoil" => _rom[start + 18 + i * 4],
                        _ => _rom[start + i]
                    };
                    rows.Append($"{name}\t{i}\t{value}");
                    if (source) rows.Append($"\tobject_code/seasons/enemies/aquamentus.s:{name}");
                    rows.Append('\n');
                }
            }
            Table($"metadata/{actor}", rows.ToString());
        }
    }
}

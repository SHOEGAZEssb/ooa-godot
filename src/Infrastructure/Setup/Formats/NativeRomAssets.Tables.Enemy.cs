using System;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private const string EnemySource = "object_code/common/enemies/";
    private const string PartSource = "object_code/common/parts/";
    private const string DamageSource = "code/collisionEffects.s:";
    private const string DamageTable = "applyDamageToEnemyOrPart@damageTypeTable";
    private const string AngleAnimations = "ecom_updateAnimationFromAngle@angleToAnimIndex";
    private const string EnemyHeader = "# owner\ttable\tindex\tvalue-a\tvalue-b\tsource\n";

    private int Operand(string label, int offset) => _rom[_symbols[label] + offset];
    private int[] PolsVoiceProfile()
    {
        const string jump = "polsVoice_state8";
        int speeds = _symbols[jump + "@jumpSpeeds1"];
        // inc a makes the random wait nonzero.
        if (Operand("polsVoice_state_uninitialized", 10) != 0x3c)
            throw new System.IO.InvalidDataException($"Missing {_game} Pols Voice wait increment.");
        return [Operand("polsVoice_state_uninitialized", 9), 1, Operand(jump, 8), Operand(jump, 7),
            (short)Word(speeds), _rom[speeds + 2], _rom[speeds + 3], (short)Word(speeds + 4),
            _rom[speeds + 6], _rom[speeds + 7], Operand(jump, 44), Operand(jump, 46), Operand("polsVoice_state9", 18)];
    }

    private void ReadEnemyCommon()
    {
        var rows = new StringBuilder("# profile\tindex\tvalue-a\tvalue-b\tsource\n");
        void Row(string profile, int index, int a, string source, int b = 0) =>
            rows.Append($"{profile}\t{index}\t{a}\t{b}\t{source}\n");
        void Values(string profile, string source, params int[] values)
        {
            for (int i = 0; i < values.Length; i++) Row(profile, i, values[i], EnemySource + source);
        }
        const string linkDamage = "applyDamageToLink@damageTypeTable";
        for (int i = 0; i < 4; i++)
        {
            int offset = i * 4; // collisionEffect01..04 select LINKDMG_00/04/08/0c.
            Row("link-contact-damage-profiles", i, Operand(linkDamage, offset + 1),
                $"{DamageSource}{linkDamage}+{offset:x2}", Operand(linkDamage, offset + 2));
        }
        for (int i = 0; i < 3; i++)
        {
            int offset = 0x10 + i * 4;
            Row("armored-sword-recoil", i, Operand(linkDamage, offset + 2), $"{DamageSource}{linkDamage}+{offset:x2}");
        }
        for (int i = 0; i < 32; i++)
            Row("angle-animation", i, Operand(AngleAnimations, i), EnemySource + "commonCode.s:" + AngleAnimations);
        for (int i = 0; i < 4; i++)
            Row("sword-damage-profiles", i, Operand(DamageTable, i * 4 + 1), $"{DamageSource}{DamageTable}+{i * 4:x2}",
                Operand(DamageTable, i * 4 + 2));

        void CommonOperand(string name, int i, string symbol, int offset, bool signed = false, bool word = false)
        {
            int value = word ? (short)Word(_symbols[symbol] + offset) : Operand(symbol, offset);
            string source = symbol.StartsWith("ecom_", StringComparison.Ordinal) ? EnemySource : PartSource;
            Row(name, i, signed ? (sbyte)value : value, $"{source}commonCode.s:{symbol}+${offset:x2}");
        }
        CommonOperand("knockback-speeds", 0, "ecom_updateKnockback_common", 7);
        CommonOperand("knockback-speeds", 1, "ecom_updateKnockback_common", 11);
        const string hazard = "ecom_checkHazardsCommon", hole = "ecom_fallingInHole";
        CommonOperand("hazard-profile", 0, hazard, 0x0f);
        CommonOperand("hazard-profile", 1, hazard, 0x0e, signed: true);
        CommonOperand("hazard-profile", 2, hazard, 0x1e);
        CommonOperand("hazard-profile", 3, hazard, 0x49);
        CommonOperand("hazard-profile", 4, hole, 7);
        CommonOperand("hazard-profile", 5, hole, 0x14);
        CommonOperand("hazard-profile", 6, hole, 0x22);
        CommonOperand("scent-attraction-profile", 0, "ecom_checkScentSeedActive", 0x12);
        CommonOperand("scent-attraction-profile", 1, "ecom_updateAngleToScentSeed", 6);
        CommonOperand("scent-attraction-profile", 2, "ecom_updateCardinalAngleTowardTarget", 4);
        CommonOperand("scent-attraction-profile", 3, "ecom_updateCardinalAngleTowardTarget", 6);
        const string bounce = "partCommon_bounceWhenCollisionsEnabled";
        CommonOperand("projectile-bounce-profile", 0, bounce, 0x14);
        CommonOperand("projectile-bounce-profile", 1, "partCommon_updateSpeedAndDeleteWhenCounter1Is0", 6);
        CommonOperand("projectile-bounce-profile", 2, bounce, 0x18);
        CommonOperand("projectile-bounce-profile", 3, bounce, 0x0c, word: true);
        const string boundary = "partCommon_anglePositionOffsets";
        for (int i = 0; i < 8; i++)
            Row("projectile-boundary-offsets", i, (sbyte)Operand(boundary, i * 2),
                $"{PartSource}commonCode.s:{boundary}+{i * 2}", (sbyte)Operand(boundary, i * 2 + 1));
        const string firing = "fireballShooter_state9", scan = "fireballShooter_state1";
        Values("fireball-shooter", "fireballShooter.s:enemyCode50", Operand(firing, 4), Operand(firing, 22),
            Operand(firing, 24), Operand(scan, 44), Operand(scan, 54), Operand("fireballShooter_checkAllEnemiesKilled", 4));
        for (int i = 0; i < 4; i++)
            Row("fireball-timings", i, Operand("fireballShooter_timingOffsets", i),
                EnemySource + "fireballShooter.s:fireballShooter_timingOffsets");
        Values("hardhat-speed", "hardhatBeetle.s:state-entry-operands", _ages ?
            Operand("enemyCode5f@state_uninitialized", 11) : Operand("enemyCode4d@state_uninitialized", 1));
        Values("spark-speed", "spark.s:spark_state_uninitialized", Operand("spark_state_uninitialized", 7));
        const string walk = "enemyCode1a@state8";
        Values("sand-crab", "sandCrab.s:" + walk, Operand(walk, 5), Operand(walk, 4),
            Operand(walk, 12), Operand(walk, 18), Operand(walk, 22));
        Values("pols-voice", "polsVoice.s:state-entry-operands", PolsVoiceProfile());
        for (int i = 0; i < 4; i++)
            Row("dragonfly-angles", i, Operand("dragonfly_state1@angleVals", i), EnemySource + "dragonfly.s:dragonfly_state1@angleVals");
        // The two wall-arrow handlers share these operands and offsets.
        // CommonTable verifies both clean ROM extractions are identical.
        const string arrowSource = "object_code/ages/parts/wallArrowShooter.s+object_code/seasons/parts/arrowShooter.s";
        int[] timingOffsets = [0x2b, 0x29, 0x30];
        for (int i = 0; i < timingOffsets.Length; i++)
            Row("wall-arrow-timing", i, Operand("partCode25", timingOffsets[i]), arrowSource + ":partCode25");
        string arrowOffsets = _ages ? "table_6080" : "table_6661";
        for (int i = 0; i < 4; i++)
            Row("wall-arrow-offsets", i, (sbyte)Operand(arrowOffsets, i * 2),
                arrowSource + ":direction-offsets", (sbyte)Operand(arrowOffsets, i * 2 + 1));
        CommonTable("enemy_common_behavior", rows.ToString());

        rows.Clear().Append(EnemyHeader);
        const string init = "enemyCode17@state_uninitialized", baseState = "ghini_subid00@state8",
            spawn = "ghini_subid01@state9", target = "ghini_chooseTargetPosition",
            update = "ghini_updateMovementAndSetSpeedFromCounter1";
        void Ghini(string owner, string profile, string origin, params int[] values)
        {
            const string path = EnemySource + "ghini.s:";
            for (int i = 0; i < values.Length; i++)
                rows.Append($"{owner}\t{profile}\t{i}\t{values[i]}\t0\t{path}{origin}+{i:x2}\n");
        }
        Ghini("ghini", "state-profile", "ghini_subid00", Operand(init, 1), Operand(baseState, 10), Operand(baseState, 1));
        Ghini("ghini", "spawn-state-profile", "ghini_subid01", Operand(init, 16), Operand(init, 20),
            Operand("ghini_subid01@gotoStateC", 7), Operand("ghini_subid01@stateA", 6), Operand(spawn, 18),
            Operand(spawn, 22), Operand(update, 9), Operand(update, 14));
        Ghini("target-ghini", "state-profile", "state_uninitialized/ghini_subid02/ghini_chooseTargetPosition",
            Operand(init, 1), Operand("ghini_subid02@state8", 6), Operand("ghini_subid02@state9", 18),
            Operand("ghini_subid02@state8", 10), Operand("ghini_subid02@stateA", 27), Operand("ghini_subid02@state9", 11),
            Operand(target, 1), Operand(target, 8), Operand(target, 21), Operand(target, 28), (sbyte)Operand(init, 8) << 8,
            Operand("ghini_subid02@stateA", 9));
        Ghini("ghini", "spawn-speeds", update + "@speeds", Array.ConvertAll(Bytes(update + "@speeds", 3), x => (int)x));
        CommonTable("ghini_behavior", rows.ToString());
    }
}

using System;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    // these profiles mix arrays with state-handler operands. offsets refer to
    // the actor entry point in each clean US ROM.
    private void ReadBehaviorTables()
    {
        const int floorBytes = 6 * 2;
        var rows = new StringBuilder(EnemyHeader);
        int start = 0;
        int B(int offset) => _rom[start + offset];
        int S(int offset) => (sbyte)B(offset);
        int SplitWord(int low, int high) => (short)(B(high) << 8 | B(low));
        int Part(int id, int field) => Operand("partData", id * 8 + field);

        void Row(string actor, string profile, int index, int a, int b, string source) =>
            rows.Append($"{actor}\t{profile}\t{index}\t{a}\t{b}\t{source}\n");

        void Profile(string actor, string name, string source, params int[] values)
        {
            for (int i = 0; i < values.Length; i++)
                Row(actor, name, i, values[i], 0, $"{source}+{i:x2}");
        }

        void Stream(string actor, string name, string source, string symbol, int count,
            bool signed = false, int skip = 0, bool pairs = false, int[]? order = null, bool fixedSource = false)
        {
            int Read(int offset) => signed ? (sbyte)Operand(symbol, skip + offset) : Operand(symbol, skip + offset);
            for (int i = 0; i < count; i++)
            {
                int offset = (order?[i] ?? i) * (pairs ? 2 : 1);
                Row(actor, name, i, Read(offset), pairs ? Read(offset + 1) : 0,
                    fixedSource ? source : $"{source}+{offset:x2}");
            }
        }

        void Effects(string actor, string name, int mode, string? provenance = null)
        {
            int offset = mode * CollisionTypeCount;
            provenance ??= _ages ? $"objectCollisionTable+${offset:x4}" : $"mode${mode:x2}";
            Stream(actor, name, $"data/{_game}/objectCollisionTable.s:{provenance}",
                "objectCollisionTable", CollisionTypeCount, skip: offset);
        }

        void Active(string actor, string name, int id, string label, bool part = false)
        {
            string table = part ? "partActiveCollisions" : "enemyActiveCollisions";
            string source = $"data/{_game}/{table}.s{label}";
            for (int i = 0; i < CollisionTypeCount; i++)
                Row(actor, name, i, CollisionBit(table, id, i), 0, $"{source}+{i:x2}");
        }

        void PartRecord(string actor, string name, int id, string origin) =>
            Stream(actor, name, $"data/{_game}/partData.s:{origin}", "partData", 8, skip: id * 8);

        void ArmMimic()
        {
            start = _symbols["enemyCode4e"];
            Profile("arm-mimic", "state-profile", EnemySource + "armMimic.s:state-entry-operands",
                B(0x34), B(0x4b) + 1, B(0x4d), B(0x5b), B(0x5d));
        }

        void Crow()
        {
            start = _symbols["enemyCode41"];
            Profile("crow", "state-profile", EnemySource + "crows.s:crow_subid0",
                B(0x50), B(0x5a), B(0x64), B(0x81), B(0x1b3), B(0x1b9));
            Stream("crow", "offscreen-spawns", EnemySource + "crows.s:crow_offScreenSpawnData",
                "crow_offScreenSpawnData", 16);
            Stream("crow", "offscreen-speeds", EnemySource + "crows.s:crow_speeds",
                "crow_speeds", 8);
            Profile("crow", "offscreen-state", EnemySource + "crows.s:crow_subid1",
                B(0xe7), B(0xf0), B(0xf4), B(0x14d), B(0x15d), B(0x138), B(0x16e), S(0x13c),
                B(0x104), B(0x10c), B(0x1da));
        }

        void CheepCheep()
        {
            start = _symbols["enemyCode2c"];
            Profile("cheep-cheep", "state-profile", EnemySource + "cheepCheep.s:state-entry-operands",
                B(0x29), B(0x51));
        }

        void Moldorm()
        {
            start = _symbols["moldorm_state1"];
            Profile("moldorm", "state-profile", EnemySource + "moldorm.s:state-entry-operands",
                B(0x1), B(0x40), B(0x44), B(0x48), B(0x5d), B(0x66), B(0xfa), B(0xfc), B(0xdb), B(0x10e));
        }

        void SpinyBeetle()
        {
            start = _symbols["enemyCode1b"];
            Profile("spiny-beetle", "state-profile", EnemySource + "spinyBeetle.s:state-entry-operands",
                B(0x57), B(0x5e), B(0x85), B(0x9b), B(0xb5), B(0xf2), B(0xfa), B(0xd4), Operand("enemyCode58", 0x7f),
                (sbyte)Operand("enemyCode58", 0xda));
        }

        void Whisp()
        {
            start = _symbols["enemyCode19"];
            Profile("whisp", "state-profile", EnemySource + "whisp.s:state-entry-operands",
                B(0x3f));
        }

        void Peahat()
        {
            start = _symbols["enemyCode3e"];
            Profile("peahat", "state-profile", EnemySource + "peahat.s:state-entry-operands",
                B(0x3f), B(0x89), B(0x43), B(0xfa), B(0x103), B(0x104), B(0x105), B(0x106), B(0x107), B(0x108), B(0x109),
                B(0x10a));
            Stream("peahat", "animation-frequencies", EnemySource + "peahat.s:peahat_updatePosition@animFrequencies",
                "peahat_updatePosition@animFrequencies", 8);
            Stream("peahat", "speeds", EnemySource + "peahat.s:peahat_updatePosition@speedVals",
                "peahat_updatePosition@speedVals", 9);
        }

        void Sword()
        {
            start = _symbols["enemyCode3d"];
            Profile("sword-enemy", "state-profile", EnemySource + "swordEnemies.s:state-entry-operands",
                B(0x4a), B(0xaa), B(0x6c), B(0xa4), B(0x1a4), B(0x189), B(0x182), B(0x181), B(0xb4), B(0x1d8), B(0x1d9),
                B(0x1da));
            start = _symbols["enemyCode3d"];
            Profile("sword-enemy", "darknut-chase", EnemySource + "swordEnemies.s:swordDarknut_state9/stateA",
                B(0x155), B(0x15f));
            if (_ages)
            {
                Effects("sword-enemy", "collision-11", 0x11);
                Effects("sword-enemy", "collision-20", 0x20);
                Effects("sword-enemy", "collision-55", 0x55);
                Effects("sword-enemy", "collision-56", 0x56);
                Active("sword-enemy", "active-collisions", 0x48, ":enemyActiveCollisions/$3d/$48/$49/$4a");
            }
            else
            {
                Effects("sword-enemy", "collision-11", 0x11);
                Effects("sword-enemy", "collision-1f", 0x1f);
                Effects("sword-enemy", "collision-52", 0x52);
                Effects("sword-enemy", "collision-53", 0x53);
                Active("sword-enemy", "active-collisions", 0x48, ":$48");
            }
        }

        void Wizzrobe()
        {
            start = _symbols["enemyCode40"];
            Profile("wizzrobe", "state-profile", EnemySource + "wizzrobe.s:state-entry-operands",
                B(0x55), B(0xb0), B(0xbd), B(0xd1), B(0x207), B(0xe8), B(0xed), B(0x115), B(0x13c), B(0x14b), B(0x69),
                B(0x6d), B(0x1e5), B(0x1dd), B(0x1ea), B(0x181), B(0x183), B(0x1dc), B(0x254), B(0x231), B(0x23f),
                B(0x241), B(0x239), B(0x249), B(0x25e), B(0x25e) * 2, 1, B(0x215), Operand("ecom_fallToGroundAndSetState",
                1), B(0x47));
            Stream("wizzrobe", "hook-recovery", EnemySource + "wizzrobe.s:@stateAndCounter1",
                "wizzrobe_state_switchHook@stateAndCounter1", 6);
            if (_ages) Effects("wizzrobe", "collision-effects", 0x30);
            else Effects("wizzrobe", "collision-effects", 0x2f);
            if (_ages) Active("wizzrobe", "active-collisions", 0x40, ":enemyActiveCollisions+$0100");
            else Active("wizzrobe", "active-collisions", 0x40, ":$40");
            if (_ages) PartRecord("wizzrobe-projectile", "part-data", 0x1f, "partData+$00f8");
            else PartRecord("wizzrobe-projectile", "part-data", 0x1f, "PART$1f");
            start = _symbols["partCode1f"];
            Profile("wizzrobe-projectile", "state-profile", PartSource + "wizzrobeProjectile.s:func_5369",
                B(0x1c), Operand("objectSetVisible81", 6));
            Effects("wizzrobe-projectile", "collision-effects", 0x6);
            if (_ages) Active("wizzrobe-projectile", "active-collisions", 0x1f, ":partActiveCollisions+$007c", part: true);
            else Active("wizzrobe-projectile", "active-collisions", 0x1f, ":$1f", part: true);
        }

        void Weapons()
        {
            Stream("sword-enemy", "angle-to-animation", EnemySource + "commonCode.s:ecom_updateAnimationFromAngle@angleToAnimIndex",
                "ecom_updateAnimationFromAngle@angleToAnimIndex", 32);
            Stream("sword-enemy", "blocking-angle-bits", EnemySource + "swordEnemies.s:@angleBits",
                "swordEnemy_checkIgnoreCollision@angleBits", 16);
            Stream("enemy-sword", "offsets", PartSource + "enemySword.s:@table_524d",
                "partCode1d@table_524d", 16, signed: true);
            Stream("enemy-sword", "radii", PartSource + "enemySword.s:@table_525d",
                "partCode1d@table_525d", 4);
            PartRecord("enemy-sword", "part-data", 0x1d, "partData+$00e8");
            Effects("enemy-sword", "collision-effects", PartMode(0x1d));
        }

        void Leever()
        {
            Stream("leever", "underground-counters", EnemySource + "leever.s:@counter1Vals",
                "enemyCode0b@counter1Vals", 4);
            Stream("leever", "link-relative-offsets", EnemySource + "leever.s:@@linkRelativeOffsets",
                "enemyCode0b@chooseSpawnPosition@linkRelativeOffsets", 16, signed: true);
            start = _symbols["enemyCode0b"];
            Profile("leever", "state-profile", EnemySource + "leever.s:state-entry-operands",
                B(0x9b), B(0xb5), B(0x1ce), B(0x1d0), Operand("ecom_updateCardinalAngleTowardTarget", 4),
                Operand("ecom_updateCardinalAngleTowardTarget", 6));
        }

        void Lynel()
        {
            Stream("lynel", "turn-masks", EnemySource + "lynel.s:@var30Vals",
                "enemyCode0d@var30Vals", 3);
            start = _symbols["enemyCode0d"];
            Profile("lynel", "state", EnemySource + "lynel.s:state-operands",
                B(0x95), B(0xa4), B(0xae), B(0xdc), B(0x100), B(0xee), B(0xf8));
            if (_ages) Active("lynel", "active-collisions", 0xd, ":enemy$0d");
            else Active("lynel", "active-collisions", 0xd, ":$0d");
            if (_ages) Effects("lynel", "effects", 0x12, "mode$12");
            else Effects("lynel", "effects", 0x12);
            PartRecord("lynel-beam", "part-data", 0x1b, "PART$1b");
            start = _symbols["partCode1b"];
            Profile("lynel-beam", "state", PartSource + "lynelBeam.s:operands",
                B(0x2e), B(0x1f), B(0x25), Operand("objectSetVisible81", 6));
            Stream("lynel-beam", "offsets", PartSource + "commonCode.s:partCommon_setPositionOffsetAndRadiusFromAngle@data",
                "partCommon_setPositionOffsetAndRadiusFromAngle@data", 16, signed: true);
            if (_ages) Active("lynel-beam", "active-collisions", 0x1b, ":PART$1b", part: true);
            else Active("lynel-beam", "active-collisions", 0x1b, ":$1b", part: true);
            if (_ages) Effects("lynel-beam", "effects", 0x6f, "mode$6f");
            else Effects("lynel-beam", "effects", 0x66);
        }

        PartRecord("vire-projectile", "part-data", 0x3a, "partData+$01d0");
        start = _symbols["partCode3a"];
        Profile("vire-projectile", "state-profile", PartSource + "vireProjectile.s:state-entry-operands",
            B(0x155), B(0x158), B(0x15c), B(0xcb), B(0xcd), B(0x122), B(0x16e), B(0x174));
        start = _symbols["partCode3a"];
        Profile("vire-projectile", "speeds", PartSource + "vireProjectile.s:func_6e5d/func_6e2f/@fimc_6d5e",
            B(0x19a), B(0x1a0), B(0x1a6), B(0x16c), B(0x172), B(0x178), B(0xa6), B(0xac), B(0xb2));
        Stream("vire-projectile", "split-angles", PartSource + "vireProjectile.s:@table_6df8",
            "partCode3a@table_6df8", 5);
        Effects("vire-projectile", "collision-effects", _ages ? 0x76 : 0x71);
        Active("vire-projectile", "active-collisions", 0x3a, ":partActiveCollisions+$00e8", part: true);
        Stream("vire-projectile", "boundary-offsets", PartSource + "commonCode.s:partCommon_anglePositionOffsets",
            "partCommon_anglePositionOffsets", 8, pairs: true);

        Stream("vire", "behaviors", EnemySource + "vire.s:@behaviourTable",
            "vire_mainForm_state9@behaviourTable", 16);
        Stream("vire", "spawn-positions", EnemySource + "vire.s:@spawnPositions",
            "vire_spawnOutsideCamera@spawnPositions", 24);
        Stream("vire", "bat-z", EnemySource + "vire.s:@zVals",
            "vire_batForm_updateZPos@zVals", 8);
        start = _symbols["enemyCode75"];
        int V(int offset) => B(offset + (_ages ? 0 : (offset >= 0x125 ? 1 : 0) + (offset >= 0x468 ? 1 : 0)));
        Profile("vire", "state-profile", EnemySource + "vire.s:state-entry-operands",
            V(0x78), V(0x125), V(0x96), V(0xfd), V(0x179), V(0x1bf), V(0x233), V(0x240), V(0x2f8), V(0x349), V(0x38c),
            V(0x399), V(0x3ae), V(0x3da), V(0x416), V(0x453), V(0x468), V(0x5e4), V(0x4ba), V(0x5aa), V(0x562),
            V(0x577), V(0x579), V(0x540), V(0x546), V(0x54b), V(0x550), V(0x316), V(0x31b), V(0x431), V(0x4a0),
            V(0x4b2), V(0x4c1), V(0x17d), V(0x18a), V(0x2ac), V(0x2db), V(0x59b), V(0x589), V(0x442));
        start = _symbols["enemyCode75"];
        Profile("vire", "bat-offsets", EnemySource + "vire.s:vire_mainForm_stateF@initBat",
            V(0x372), V(0x1c4));
        Effects("vire", "collision-effects", _ages ? 0x46 : 0x45);
        Active("vire", "active-collisions", 0x75, ":enemy$75");

        Table("metadata/vire_behavior_tables", rows.ToString());
        rows.Clear().Append(EnemyHeader);

        start = _symbols["enemyCode4b"];
        Profile("ball-chain", "state-profile", EnemySource + "ballAndChainSoldier.s;object_code/common/parts/spikedBall.s",
            B(0x2c), B(0x4a), B(0x59), B(0xa2), -Operand("partCode2a", 0xfe), Operand("partCode2a", 0x6f),
            Operand("partCode2a", 0xaa), Operand("partCode2a", 0xc0),
            Operand("partCode2a", 0xc4) | Operand("partCode2a", 0xc7) << 8,
            Operand("partCode2a", 0x12d), 1, Operand("partCode2a", 0x68), Operand("partCode2a", 0x6a),
            Operand("partCode2a", 0x17));

        PartRecord("spiked-ball", "part-data", 0x2a, "partData+$0150");

        Effects("ball-chain", "collision-effects", _ages ? 0x37 : 0x35);
        Active("ball-chain", "active-collisions", 0x4b, "");

        Effects("spiked-ball", "collision-effects", PartMode(0x2a));
        Active("spiked-ball", "active-collisions", 0x2a, "", part: true);

        Table("metadata/ball_chain_behavior", rows.ToString());
        rows.Clear().Append(EnemyHeader);

        const string scrub = EnemySource + "dekuScrub.s:";
        const string shot = PartSource + "dekuScrubProjectile.s:";
        Stream("deku-scrub", "aim", scrub + "dekuScrub_targetAngles", "dekuScrub_targetAngles", 32);
        Stream("deku-scrub", "fire", scrub + "dekuScrub_fireAnimations", "dekuScrub_fireAnimations", 5);
        Stream("deku-scrub", "height", EnemySource + "bushOrRock.s:enemyCode58@zVals", "enemyCode58@zVals", 4, signed: true);
        Stream("deku-scrub", "diagonal", shot + "table_5322", "table_5322", 8);
        Stream("deku-scrub", "cardinal", shot + "table_532a", "table_532a", 12);
        Profile("deku-scrub", "emerge", scrub + "dekuScrub_state8", Operand("dekuScrub_state8", 1), Operand("dekuScrub_state8", 11));
        Profile("deku-scrub", "hide", scrub + "dekuScrub_hideInBush", Operand("dekuScrub_hideInBush", 8));
        Profile("deku-scrub", "shot", shot + "partCode1e@state0",
            Operand("partCode1e@state0", 6), Operand("partCode1e@state0", 10), Operand("partCode1e@state0", 12));
        CommonTable("deku_scrub", rows.ToString());
        rows.Clear().Append(EnemyHeader);

        ArmMimic();
        CheepCheep();
        Crow();
        Moldorm();
        SpinyBeetle();
        Whisp();
        Peahat();
        Leever();
        start = _symbols["enemyCode33"];
        Profile("baby-cucco", "state-profile", EnemySource + "babyCucco.s:state-entry-operands",
            B(0x19), B(0x84), B(0x8e), SplitWord(0x96, 0x99), B(0xa2), B(0xb0));

        CommonTable("enemy_motion", rows.ToString());
        // rst_jumpTable passes the low byte of the target address as A.
        Add("metadata/peahat_entry_speed.bin", [(byte)(_symbols["peahat_state_uninitialized"] & 0xff)]);
        rows.Clear().Append(EnemyHeader);

        void ArrowDarknut()
        {
            start = _symbols["enemyCode21"];
            Profile("arrow-darknut", "direction-mask", EnemySource + "arrowDarknut.s:arrowDarknut_chooseAngle",
                B(0x6e));
            Effects("arrow-darknut", "collision-effects", _ages ? 0x20 : 0x1f);
        }

        void Gibdo()
        {
            start = _symbols["enemyCode12"];
            Profile("gibdo", "state-profile", EnemySource + "gibdo.s:enemyCode12",
                B(0x3d), B(0x53), B(0x52), B(0x5e), B(0x1c), B(0x76), B(0x75));
            Effects("gibdo", "collision-effects", _ages ? 0x16 : 0x15);
            Active("gibdo", "active-collisions", 0x12, ":enemyActiveCollisions+0048");
        }

        void ArmoredKnockback()
        {
            for (int i = 0; i < 3; i++)
            {
                int offset = 0x10 + i * 4;
                Row("common-enemy", "armored-sword-attacker-knockback-frames", i,
                    Operand("applyDamageToLink@damageTypeTable", offset + 2), 0,
                    $"{DamageSource}applyDamageToLink@damageTypeTable+{offset:x2}");
            }
        }

        void Bubble()
        {
            start = _symbols["enemyCode15"];
            Profile("bubble", "state-profile", EnemySource + "bubble.s:state-entry-operands;code/collisionEffects.s:LINKDMG_00",
                B(0x37), B(0x32), B(0x50), B(0x64), B(0x14), Operand("applyDamageToLink@damageTypeTable", 1),
                Operand("applyDamageToLink@damageTypeTable", 2));
            Effects("bubble", "collision-effects", _ages ? 0x19 : 0x18, _ages ? "ENEMYCOLLISION_BUBBLE/$19" : "ENEMYCOLLISION_BUBBLE/$18");
            Active("bubble", "active-collisions", 0x15, ":enemyActiveCollisions/$15");
        }

        void IronMaskCounters()
        {
            Stream("iron-mask", "walk-counters", $"object_code/{_game}/enemies/ironMask.s:ironMask_chooseRandomAngleAndCounter1@counter1Vals",
                "ironMask_chooseRandomAngleAndCounter1@counter1Vals", 8);
            Stream("iron-mask", "stand-counters", $"object_code/{_game}/enemies/ironMask.s:ironMask_chooseAmountOfTimeToStand@counter1Vals",
                "ironMask_chooseAmountOfTimeToStand@counter1Vals", 4);
            Active("iron-mask", "collision-mask", 0x1c, ":enemy$1c");
        }

        if (!_ages)
        {
            ArrowDarknut();
            Gibdo();
            ArmoredKnockback();
            Bubble();
            IronMaskCounters();
            start = _symbols["ironMask_updateCollisionsFromLinkRelativeAngle"];
            Profile("iron-mask", "state", "object_code/seasons/enemies/ironMask.s:state-operands",
                Operand("ironMask_state_uninitialized", 6), 1, B(18), B(21));
            Effects("iron-mask", "effects-1c", 0x1c);
            Effects("iron-mask", "effects-50", 0x50);
            Sword();
            Wizzrobe();
            Weapons();
            Lynel();
            Table("metadata/enemy_weapon_tables", rows.ToString());
            return;
        }

        Leever();

        Stream("boomerang-moblin", "route-counters", EnemySource + "boomerangMoblin.s:@counterVals",
            "enemyCode0a@counterVals", 4);

        PartRecord("wall-arrow-shooter", "part-data", 0x25, "partData+$0128");
        start = _symbols["partCode25"];
        Profile("wall-arrow-shooter", "state-profile", "object_code/ages/parts/wallArrowShooter.s:partCode25",
            B(0x2b), B(0x29), B(0x30));
        Stream("wall-arrow-shooter", "spawn-offsets", "object_code/ages/parts/wallArrowShooter.s:table_6080",
            "table_6080", 4, signed: true, pairs: true, fixedSource: true);

        Stream("giant-ghini-child", "spawn-offsets", "object_code/ages/enemies/giantGhiniChild.s:giantGhiniChild_spawnOffsets",
            "giantGhiniChild_spawnOffsets", 3, signed: true, pairs: true, order: [2, 1, 0]);

        Stream("pumpkin-head", "walk-durations", "object_code/ages/enemies/pumpkinHead.s:pumpkinHead_body_walkDurations",
            "pumpkinHead_body_walkDurations", 16);
        Stream("pumpkin-head", "stomp-timers", "object_code/ages/enemies/pumpkinHead.s:pumpkinHead_body_chooseRandomStompTimerAndCount@counter2Vals",
            "pumpkinHead_body_chooseRandomStompTimerAndCount@counter2Vals", 8);
        Stream("pumpkin-head", "head-offsets", "object_code/ages/enemies/pumpkinHead.s:pumpkinHead_head_state0a@headZOffsets",
            "pumpkinHead_head_state0a@headZOffsets", 3, signed: true, pairs: true);
        Stream("pumpkin-head", "projectile-angle-offsets", "object_code/ages/parts/pumpkinHeadProjectile.s:@table_7421",
            "partCode42@table_7421", 3, signed: true, order: [0, 2, 1]);
        Stream("pumpkin-head", "projectile-origin-offsets", "object_code/ages/parts/pumpkinHeadProjectile.s:@table_7424",
            "partCode42@table_7424", 4, signed: true, pairs: true);

        ArrowDarknut();

        start = _symbols["enemyCode36"];
        Profile("cucco", "state-profile", EnemySource + "cucco.s:state-operands",
            B(0x30), B(0x99), B(0xa6), B(0xb6), B(0xa9), B(0xa8), Operand("enemyCode3b", 0xaa), Operand("enemyCode3b",
            0x100), Operand("enemyCode3b", 0xfc));
        Stream("cucco", "hop-z-values", EnemySource + "giantCucco.s:cucco_zVals",
            "cucco_zVals", 16, signed: true);
        Stream("cucco", "revenge-delays", EnemySource + "giantCucco.s:@var33Vals",
            "cucco_checkSpawnCuccoAttacker@var33Vals", 9);

        start = _symbols["enemyCode3b"];
        Profile("giant-cucco", "state-profile", EnemySource + "giantCucco.s:state-operands",
            B(0x40), B(0x45), B(0x15));

        start = _symbols["partCode22"];
        Profile("cucco-attacker", "state-profile", PartSource + "cuccoAttacker.s:state-operands",
            B(0x10), S(0x14), B(0x30), B(0x35), B(0x3c), B(0x5a), Operand("partAnimation5b98c", 0));
        Stream("cucco-attacker", "screen-edge-positions", PartSource + "cuccoAttacker.s:@screenEdgePositions",
            "partCode22@screenEdgePositions", 4);
        Stream("cucco-attacker", "edge-axis-values", PartSource + "cuccoAttacker.s:@xOrYVals",
            "partCode22@xOrYVals", 32);
        Stream("cucco-attacker", "speeds", PartSource + "cuccoAttacker.s:@speedVals",
            "partCode22@speedVals", 9);

        Crow();

        start = _symbols["enemyCode0a"];
        Profile("boomerang-moblin", "state-profile", EnemySource + "boomerangMoblin.s:@state_uninitialized",
            B(0x3b));

        Effects("keese-fire", "collision-effects", 0x71);

        Gibdo();

        start = _symbols["enemyCode0e"];
        Profile("blade-trap", "state-profile", EnemySource + "bladeAndFlameTrap.s:subid01-state-operands",
            B(0xa2), B(0xbf), B(0xb6), B(0x100), B(0xed), B(0xe7), B(0xf3), B(0x113));
        start = _symbols["enemyCode0e"];
        Profile("blade-trap", "red-state-profile", EnemySource + "bladeAndFlameTrap.s:subid00-state-operands",
            B(0x5b), B(0x62), B(0x73));
        start = _symbols["enemyCode0e"];
        Profile("blade-trap", "green-state-profile", EnemySource + "bladeAndFlameTrap.s:bladeTrap_subid05",
            B(0x14f), B(0x14d), B(0x17d), B(0x18d));
        Effects("blade-trap", "collision-effects", 0x13);

        Profile("pols-voice", "state-profile", EnemySource + "polsVoice.s:state-entry-operands", PolsVoiceProfile());
        Effects("pols-voice", "collision-effects", 0x21);

        ArmMimic();
        Effects("arm-mimic", "collision-effects", 0x39);

        Moldorm();
        Effects("moldorm", "collision-effects", 0x3a);

        start = _symbols["enemyCode31"];
        Profile("stalfos", "state-profile", EnemySource + "stalfos.s:stalfos_moveInRandomAngle+subid02",
            B(0xf8), B(0xe7), B(0x52), (short)Word(start + 0x7a), B(0x90), B(0x88), B(0x146));

        ArmoredKnockback();

        SpinyBeetle();

        start = _symbols["enemyCode28"];
        Profile("wallmaster", "state-profile", EnemySource + "wallmaster.s:state-entry-operands",
            B(0x6a), B(0x80), S(0xc6), B(0xdb), B(0xf3), B(0x102), B(0x156), B(0x144), S(0x161), S(0x166));

        start = _symbols["partCode21"];
        Profile("moblin-boomerang-projectile", "state-profile", PartSource + "moblinBoomerang.s:state-operands",
            B(0x28), B(0x2b), B(0x2f), B(0x8f), B(0x91) - B(0x8f), B(0x89), Part(0x21, 2) & 15, B(0x76),
            -((sbyte)Part(0x21, 3)) / 2);

        start = _symbols["partCode42"];
        Profile("pumpkin-head-projectile", "state-profile", "object_code/ages/parts/pumpkinHeadProjectile.s:state0",
            B(0x13), B(0x17), Part(0x42, 2) >> 4, Part(0x42, 2) & 15, B(0x48));

        start = _symbols["enemyCode13"];
        Profile("spark", "state-profile", EnemySource + "spark.s:state-entry-operands",
            B(0x3e));
        Effects("spark", "collision-effects", 0x17, "ENEMYCOLLISION_SPARK/$17");
        Active("spark", "active-collisions", 0x13, ":enemyActiveCollisions/$13");

        Whisp();
        Effects("whisp", "collision-effects", 0x1c, "ENEMYCOLLISION_WHISP/$1c");
        Active("whisp", "active-collisions", 0x19, ":enemyActiveCollisions/$19");

        start = _symbols["enemyCode2f"];
        Profile("thwomp", "state-profile", EnemySource + "thwomp.s:state-entry-operands",
            B(0x45), B(0x6c), B(0x7f), B(0x9a), B(0xa7), B(0xc7), B(0xdd));

        CheepCheep();

        Peahat();

        Sword();

        Wizzrobe();

        start = _symbols["enemyCode55"];
        Profile("candle", "state-profile", "object_code/ages/enemies/candle.s:states8-E;constants/common/objectSpeed.s:SPEED_40/100/200",
            B(0x3e), B(0x4f), B(0x7d), B(0xa8), B(0x41), B(0x81), B(0x93), B(0x54), B(0x56), B(0xc7), B(0xdb),
            (sbyte)Operand("partCode36", 0x3c));
        Effects("candle", "collision-effects", 0x3e);
        Effects("candle", "explosion-collision-effects", 0x4);
        Active("candle", "active-collisions", 0x55, ":enemyActiveCollisions+$0154");
        PartRecord("candle", "flame-part-data", 0x36, "partData+$01b0");

        start = _symbols["enemyCode3c"];
        Profile("bari", "state-profile", "object_code/ages/enemies/bari.s:state-entry-operands;constants/common/enemyCollisionModes.s;constants/common/itemCollisionTypes.s",
            B(0x56), B(0x7c), B(0x5d), B(0x94), B(0x128), B(0xa9), B(0xab), B(0x144), B(0x9c), B(0x156), 4, B(0xcb),
            B(0x9a), B(0x29) & 0x7f, B(0xf4), Operand("collisionEffect36", 7) & 0x7f);
        Stream("bari", "shock-counters", "object_code/ages/enemies/bari.s:bari_setRandomAngleAndCounter2@counter2Vals",
            "bari_setRandomAngleAndCounter2@counter2Vals", 4);
        Stream("bari", "z-values", "object_code/ages/enemies/bari.s:bari_updateZPosition@zVals",
            "bari_updateZPosition@zVals", 4, signed: true);
        Effects("bari", "collision-effects-2d", 0x2d, "ENEMYCOLLISION_BARI/$2d");
        Effects("bari", "collision-effects-59", 0x59, "ENEMYCOLLISION_BARI/$59");
        Active("bari", "active-collisions", 0x3c, ":enemyActiveCollisions/$3c");

        Bubble();

        Weapons();

        start = _symbols["enemyCode47"];
        Profile("color-changing-gel", "state-profile", "object_code/ages/enemies/colorChangingGel.s:state-entry-operands",
            B(0x58), B(0x9e), B(0x51), SplitWord(0xa2, 0xa5), B(0xd4), B(0x120));
        Stream("color-changing-gel", "hop-offsets", "object_code/ages/enemies/colorChangingGel.s:@directionsToJump",
            "colorChangingGel_state8@directionsToJump", 16, signed: true);
        Stream("color-changing-gel", "random-colors", "object_code/ages/enemies/colorChangingGel.s:@oamFlagMap",
            "colorChangingGel_chooseRandomColor@oamFlagMap", 8);
        Stream("color-changing-gel", "floor-colors", "object_code/ages/enemies/colorChangingGel.s:@floorColors",
            "colorChangingGel_updateColor@floorColors", floorBytes);
        start = _symbols["enemyCode47"];
        Profile("color-changing-gel", "color-rules", "object_code/ages/enemies/colorChangingGel.s:color-and-collision-operands",
            B(0x5f), B(0x134), B(0x129), floorBytes, B(0x145));

        start = _symbols["enemyCode74"];
        Profile("smasher", "state-profile", "object_code/ages/enemies/smasher.s",
            B(0x3cf), B(0x197), S(0x1a4), B(0x1d2), B(0x2dc), B(0x300), SplitWord(0x308, 0x30b), SplitWord(0x33b,
            0x338), B(0x252), B(0x25b), B(0x25d), B(0x292), B(0x294), S(0x11c), B(0x121), B(0x86), B(0xcc), B(0xd0),
            B(0xc1), B(0xc3));
        start = _symbols["enemyBoss_dead"];
        Profile("smasher", "death-profile", EnemySource + "commonBossCode.s:enemyBoss_dead",
            B(0x0c));
        Profile("smasher", "drop-wall-probes", "clean-US-ROM:0f:4356/ecom_sideviewAdjacentWallOffsetTable+$f8;0f:441e/442e",
            [.. Array.ConvertAll(_rom.AsSpan(0x3c356, 8).ToArray(), value => (int)value), _rom[0x3c41e], _rom[0x3c42e]]);
        Profile("smasher", "unlinked-object", "clean-US-ROM:00:002b/008b/008d/008f/00a6/00a7;smasher_state_grabbed@released",
            _rom[0x2b], _rom[0x8b], _rom[0x8d], _rom[0x8f], _rom[0xa6], _rom[0xa7]);
        Stream("smasher", "respawn-positions", "object_code/ages/enemies/smasher.s:@spawnPositions",
            "smasher_ball_stateE@spawnPositions", 16);
        Stream("smasher", "wander-angles", "object_code/ages/enemies/smasher.s:@randomAngles",
            "smasher_parent_state9@randomAngles", 4);
        Effects("smasher", "parent-collision-effects", 0x45);
        Effects("smasher", "ball-collision-effects", 0x63);
        Active("smasher", "active-collisions", 0x74, ":enemyActiveCollisions+$01d0");

        start = _symbols["enemyCode1c"];
        Profile("iron-mask", "state", "object_code/ages/enemies/ironMask.s:state-operands",
            B(0x2e), 1, B(0xf5), B(0xf8), B(0x80), B(0x84), B(0x3f), B(0x43), Operand("ecom_fallToGroundAndSetState", 1));
        IronMaskCounters();
        Effects("iron-mask", "effects-1d", 0x1d, "mode$1d");
        Effects("iron-mask", "effects-53", 0x53, "mode$53");

        Lynel();
        Table("metadata/enemy_behavior_tables", rows.ToString());
    }
}

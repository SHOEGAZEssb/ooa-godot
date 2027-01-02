using System;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadBossTables()
    {
        const string profileHeader = "# profile\tvalues\tsource\n";
        var rows = new StringBuilder();
        void Row(string profile, string source, int[] values) =>
            rows.Append($"{profile}\t{string.Join(',', values.Select(x => x.ToString("x2")))}\t{source}\n");
        void Values(string profile, string source, string symbol, int count, int offset = 0) =>
            Row(profile, source, Array.ConvertAll(Bytes(symbol, count, offset), x => (int)x));
        void ArrayData(string profile, string path, string symbol, int count) =>
            Values(profile, path + ":" + symbol, symbol, count);
        void Collision(int mode) =>
            Values($"collision-{mode:x2}", "data/ages/objectCollisionTable.s", "objectCollisionTable",
                CollisionTypeCount, mode * CollisionTypeCount);
        void Mask(string profile, string source, int id, bool part = false) =>
            Row(profile, source, Enumerable.Range(0, CollisionTypeCount)
                .Select(i => CollisionBit(part ? "partActiveCollisions" : "enemyActiveCollisions", id, i)).ToArray());
        if (!_ages)
        {
            rows.Append(profileHeader);
            foreach (int id in new[] { 0x23, 0x24, 0x26, 0x28 })
            {
                Mask($"active-{id:x2}", $"data/seasons/partActiveCollisions.s:part{id:x2}", id, part: true);
                int mode = Operand("partData", id * 8 + 1) & 0x7f;
                Values($"collision-{mode:x2}", "data/seasons/objectCollisionTable.s", "objectCollisionTable",
                    CollisionTypeCount, mode * CollisionTypeCount);
            }
            ArrayData("fire-intervals", "object_code/common/parts/fallingFire.s", "table_554f", 4);
            Values("fairy-speeds", "object_code/common/parts/smallFairy.s:@table_5666", "partCode28@table_5666", 4);
            ArrayData("fairy-offsets", "object_code/common/parts/smallFairy.s", "table_56f5", 16);
            ArrayData("flame-radii", "object_code/seasons/parts/wallFlameShooterFlames.s", "partCode26@table_66d2", 3);
            const string cannon = "object_code/seasons/parts/arrowShooter.s";
            ArrayData("cannon-arrow-offsets", cannon, "table_6669", 8);
            Row("cannon-arrow-rules", cannon + ":partCode2c+label_10_270;code/bank0.s:objectMakeTileSolid",
                [Operand("partCode2c", 0x1b), Operand("label_10_270", 0x03), Operand("label_10_270", 0x0d),
                 Operand("label_10_270", 0x1c), Operand("label_10_270", 0x1e), Operand("objectMakeTileSolid", 4)]);
            Table("objects/placed_part_tables", rows.ToString());
            return;
        }

        void Active(int id, bool part = false)
        {
            string type = part ? "part" : "enemy";
            Mask($"active-{type}-{id:x2}", $"data/ages/{type}ActiveCollisions.s", id, part);
        }
        void Part(int id) => Values($"part-{id:x2}", "data/ages/partData.s", "partData", 8, id * 8);
        void Flag(string name)
        {
            int id = _symbols.Flags.IndexOf(name);
            if (id < 0) throw new System.IO.InvalidDataException($"Missing {name}.");
            Row(name, "constants/common/globalFlags.s:" + name, [id]);
        }
        void Ledge()
        {
            int p = _symbols["roomTileChangesAfterLoad05"];
            int count = 0;
            while (_rom[p + 5 + count] == 0x22) count++; // ldi (hl),a
            Row("ledge", "code/ages/roomGfxChanges.s:roomTileChangesAfterLoad05",
                [2, Operand("applyRoomSpecificTileChangesAfterGfxLoad@group2", 4), _rom[p + 1], count, _rom[p + 4]]);
        }

        rows.Clear().Append(profileHeader);
        const string swoop = "object_code/ages/enemies/swoop.s";
        int Op(string label, int offset, int opcode)
        {
            int at = _symbols[label] + offset;
            if (_rom[at] != opcode)
                throw new System.IO.InvalidDataException($"Unexpected Swoop operand in {label}+{offset:x2}.");
            return _rom[at + 1];
        }
        const string intro0 = "swoop_state8@substate0", intro1 = "swoop_state8@substate1", fly = "swoop_state9";
        Row("intro", swoop + ":" + intro0 + "+" + intro1,
            [Op(intro0, 0x10, 0x0e), Op(intro0, 0x17, 0x3e), Op(intro0, 0x1b, 0x3e),
            Op(intro1, 0, 0x0e), Op(intro1, 0x17, 0x01), _rom[_symbols[intro1] + 0x19],
            Op(intro1, 0x1d, 0x3e)]);
        Row("flight", swoop + ":" + fly + "+swoop_beginFlyingUp+swoop_flyFurtherUp",
            [Op("swoop_beginFlyingUp", 2, 0x36), Op("swoop_flyFurtherUp", 2, 0x36),
            Op(fly, 5, 0x01), _rom[_symbols[fly] + 7], Op(fly, 0x0b, 0x0e), Op(fly, 0x1a, 0x36),
            Op("swoop_stateA@updatePosition", 0x0d, 0x3e)]);
        ArrayData("attack-speeds", swoop, "swoop_speedVals", 3);
        ArrayData("attack-delays", swoop, "swoop_framesBeforeAttacking", 3);
        Table("objects/swoop_tables", rows.ToString());

        rows.Clear().Append(profileHeader);
        ArrayData("shield-offsets", "object_code/ages/enemies/armosWarrior.s", "armosWarrior_shield_YXOffsets", 4);
        ArrayData("sword-boxes", "object_code/ages/enemies/armosWarrior.s", "armosWarrior_sword_collisionBoxes", 32);
        ArrayData("sword-speeds", "object_code/ages/enemies/armosWarrior.s", "armosWarrior_sword_speedVals", 4);
        ArrayData("parent-speeds", "object_code/ages/enemies/armosWarrior.s", "armosWarrior_parent_speedVals", 3);
        ArrayData("sword-boundaries", "object_code/ages/enemies/armosWarrior.s", "armosWarrior_sword_angleBoundaries", 16);
        Values("collision-44", "data/ages/objectCollisionTable.s:objectCollisionTable+0880", "objectCollisionTable", CollisionTypeCount, 0x44 * CollisionTypeCount);
        Values("collision-60", "data/ages/objectCollisionTable.s:objectCollisionTable+0c00", "objectCollisionTable", CollisionTypeCount, 0x60 * CollisionTypeCount);
        Values("collision-61", "data/ages/objectCollisionTable.s:objectCollisionTable+0c20", "objectCollisionTable", CollisionTypeCount, 0x61 * CollisionTypeCount);
        Values("collision-62", "data/ages/objectCollisionTable.s:objectCollisionTable+0c40", "objectCollisionTable", CollisionTypeCount, 0x62 * CollisionTypeCount);
        Mask("active-collisions", "data/ages/enemyActiveCollisions.s:enemyActiveCollisions+01cc", 0x73);
        Table("objects/armos_warrior_tables", rows.ToString());

        rows.Clear().Append(profileHeader);
        ArrayData("formation-distances", "object_code/ages/enemies/eyesoar.s", "distancesFromEyesoar", 8);
        Values("center-angles", "object_code/ages/enemies/eyesoar.s:@angleVals", "eyesoar_chooseNewAngle@angleVals", 4);
        Values("child-angles", "object_code/ages/enemies/eyesoarChild.s:@initialAnglesForSubids", "eyesoarChild_state_uninitialized@initialAnglesForSubids", 4);
        Values("child-ready-flags", "object_code/ages/enemies/eyesoarChild.s:@data", "eyesoarChild_stateC@data", 4);
        Values("collision-15", "data/ages/objectCollisionTable.s:objectCollisionTable+02a0", "objectCollisionTable", CollisionTypeCount, 0x15 * CollisionTypeCount);
        Values("collision-4c", "data/ages/objectCollisionTable.s:objectCollisionTable+0980", "objectCollisionTable", CollisionTypeCount, 0x4c * CollisionTypeCount);
        Values("collision-6d", "data/ages/objectCollisionTable.s:objectCollisionTable+0da0", "objectCollisionTable", CollisionTypeCount, 0x6d * CollisionTypeCount);
        Mask("active-11", "data/ages/enemyActiveCollisions.s:enemyActiveCollisions+0044", 0x11);
        Mask("active-7b", "data/ages/enemyActiveCollisions.s:enemyActiveCollisions+01ec", 0x7b);
        Table("objects/eyesoar_tables", rows.ToString());

        rows.Clear().Append(profileHeader);
        Values("rock-positions-0", "object_code/ages/interactions/fallingRock.s:@positionList1", "fallingRock_chooseRandomPosition@positionList1", 32);
        Values("rock-positions-1", "object_code/ages/interactions/fallingRock.s:@positionList2", "fallingRock_chooseRandomPosition@positionList2", 32);
        ArrayData("rock-angles", "object_code/ages/interactions/fallingRock.s", "fallingRock_subid02@angles", 24);
        Values("diagonal-angles", "object_code/ages/interactions/fallingRock.s:@diagonalAngles", "fallingRock_initDiagonalAngle@diagonalAngles", 4);
        Table("objects/falling_rock_tables", rows.ToString());

        rows.Clear().Append(profileHeader);
        ArrayData("attack-0", "object_code/common/enemies/ganon.s", "ganon_decideNextMove@choice0", 4);
        ArrayData("attack-1", "object_code/common/enemies/ganon.s", "ganon_decideNextMove@choice1", 2);
        ArrayData("attack-2", "object_code/common/enemies/ganon.s", "ganon_decideNextMove@choice2", 5);
        ArrayData("attack-3", "object_code/common/enemies/ganon.s", "ganon_decideNextMove@choice3", 3);
        ArrayData("attack-4", "object_code/common/enemies/ganon.s", "ganon_decideNextMove@choice4", 2);
        ArrayData("attack-5", "object_code/common/enemies/ganon.s", "ganon_decideNextMove@choice5", 5);
        ArrayData("attack-6", "object_code/common/enemies/ganon.s", "ganon_decideNextMove@choice6", 5);
        ArrayData("attack-7", "object_code/common/enemies/ganon.s", "ganon_decideNextMove@choice7", 2);
        ArrayData("teleport-positions", "object_code/common/enemies/ganon.s", "ganon_decideTeleportLocationAndCounter@teleportTargetTable", 16);
        ArrayData("teleport-delays", "object_code/common/enemies/ganon.s", "ganon_decideTeleportLocationAndCounter@counter1Vals", 16);
        ArrayData("reverse-delays", "object_code/common/enemies/ganon.s", "ganon_stateC_substate6@counter2Vals", 8);
        Values("shadows", "ganonRevivalCutscene.s:@shadowVariables", "ganonRevivalCutscene_spawnShadow@shadowVariables", 24);
        Row("null-related-state", "code/bank0.s:rst_jumpTable+4 (JR NC)", [_rom[4]]);
        Collision(0xb);
        Collision(0x7b);
        Collision(0x6);
        ArrayData("part-boundaries", "common/parts/commonCode.s", "partCommon_anglePositionOffsets", 16);
        ArrayData("trident", "ganonTrident.s", "table_5b5b", 12);
        Active(0x50, part: true);
        Active(0x51, part: true);
        Active(0x52, part: true);
        Mask("active-04", "data/ages/enemyActiveCollisions.s", 0x4);
        Part(0x50);
        Part(0x51);
        Part(0x52);
        Table("objects/ganon_tables", rows.ToString());

        rows.Clear().Append(profileHeader);
        ArrayData("speeds", "object_code/ages/enemies/kingMoblin.s", "enemyCode7f@speeds", 6);
        ArrayData("pickup", "object_code/ages/enemies/kingMoblin.s", "kingMoblin_initBombPickupAnimation@counter2Vals", 6);
        ArrayData("raise", "object_code/ages/enemies/kingMoblin.s", "kingMoblin_stateC@counter2Vals", 6);
        ArrayData("explosions", "object_code/ages/enemies/kingMoblin.s", "kingMoblin_state15@explosionPositions", 4);
        ArrayData("minions", "object_code/ages/enemies/kingMoblinMinionMain.s", "kingMoblinMinion_state0@data", 8);
        ArrayData("escape-angles", "object_code/ages/enemies/kingMoblinMinionMain.s", "kingMoblinMinion_state7@subidBombThrowAngles", 2);
        ArrayData("fuses", "object_code/ages/parts/kingMoblinBomb.s", "kingMoblinBomb_state0@counter1Values", 4);
        ArrayData("flashes", "object_code/ages/parts/kingMoblinBomb.s", "kingMoblinBomb_state0@numRedFlashes", 6);
        Flag("GLOBALFLAG_MOBLINS_KEEP_DESTROYED");
        Flag("GLOBALFLAG_16");
        Ledge();
        Values("collision", "data/ages/objectCollisionTable.s:objectCollisionTable+0a00", "objectCollisionTable", CollisionTypeCount, 0x50 * CollisionTypeCount);
        ArrayData("defeat-warp", "object_code/ages/enemies/kingMoblin.s", "kingMoblin_state15@warpDest", 5);
        Part(0x47); // small bomb contact descriptor
        Table("objects/king_moblin_tables", rows.ToString());

        rows.Clear().Append(profileHeader);
        Values("pillars", "object_code/ages/enemies/veranPossessionBoss.s:@pillarList", "veranPossessionBoss_nayruAmbi_state9@pillarList", 12);
        Values("pillar-offsets", "object_code/ages/enemies/veranPossessionBoss.s:@pillarOffsets", "veranPossessionBoss_nayruAmbi_state9@pillarOffsets", 8);
        Values("attack-probabilities", "object_code/ages/enemies/veranPossessionBoss.s:@attackProbabilities", "veranPossessionBoss_nayruAmbi_stateB@attackProbabilities", 10);
        Values("spider-probabilities", "object_code/ages/enemies/veranPossessionBoss.s:@spiderSpawnProbabilities", "veranPossessionBoss_ambi_stateC@spiderSpawnProbabilities", 5);
        ArrayData("presets", "scripts/ages/scriptHelper.s", "nayruSavedCutscene_angleAndAnimationPresets", 10);
        Values("guard-motion", "scripts/ages/scriptHelper.s:@guardAnglesAndAnimations", "nayruSavedCutscene_loadGuardAngleToMoveTowardCenter@guardAnglesAndAnimations", 12);
        Values("guard-animations", "scripts/ages/scriptHelper.s:@guardAnimations", "nayruSavedCutscene_loadGuardAnimation@guardAnimations", 6);
        Values("collision-06", "data/ages/objectCollisionTable.s:objectCollisionTable", "objectCollisionTable", CollisionTypeCount, 0x6 * CollisionTypeCount);
        Values("collision-10", "data/ages/objectCollisionTable.s:objectCollisionTable", "objectCollisionTable", CollisionTypeCount, 0x10 * CollisionTypeCount);
        Values("collision-43", "data/ages/objectCollisionTable.s:objectCollisionTable", "objectCollisionTable", CollisionTypeCount, 0x43 * CollisionTypeCount);
        Values("collision-5b", "data/ages/objectCollisionTable.s:objectCollisionTable", "objectCollisionTable", CollisionTypeCount, 0x5b * CollisionTypeCount);
        Values("collision-5c", "data/ages/objectCollisionTable.s:objectCollisionTable", "objectCollisionTable", CollisionTypeCount, 0x5c * CollisionTypeCount);
        Mask("active-61", "data/ages/enemyActiveCollisions.s:ENEMY_VERAN_POSSESSION_BOSS", 0x61);
        Mask("active-0f", "data/ages/enemyActiveCollisions.s:ENEMY_VERAN_SPIDER", 0xf);
        Mask("active-37", "data/ages/partActiveCollisions.s:PART_VERAN_PROJECTILE", 0x37, part: true);
        Table("objects/palace_possession_tables", rows.ToString());

        rows.Clear().Append(profileHeader);
        Mask("active-23", "data/ages/partActiveCollisions.s:part23", 0x23, part: true);
        Mask("active-28", "data/ages/partActiveCollisions.s:part28", 0x28, part: true);
        Collision(0x1);
        Collision(0x72);
        Values("fairy-speeds", "object_code/common/parts/smallFairy.s:@table_5666", "partCode28@table_5666", 4);
        ArrayData("fairy-offsets", "object_code/common/parts/smallFairy.s", "table_56f5", 16);
        ArrayData("fire-intervals", "object_code/common/parts/fallingFire.s", "table_554f", 4);
        Table("objects/placed_part_tables", rows.ToString());

        rows.Clear().Append(profileHeader);
        ArrayData("targets-0-0", "object_code/common/enemies/twinrova.s", "twinrova_subid0_targetPositions@pattern0", 23);
        ArrayData("targets-0-1", "object_code/common/enemies/twinrova.s", "twinrova_subid0_targetPositions@pattern1", 27);
        ArrayData("targets-0-2", "object_code/common/enemies/twinrova.s", "twinrova_subid0_targetPositions@pattern2", 17);
        ArrayData("targets-0-3", "object_code/common/enemies/twinrova.s", "twinrova_subid0_targetPositions@pattern3", 25);
        ArrayData("targets-1-0", "object_code/common/enemies/twinrova.s", "twinrova_subid1_targetPositions@pattern0", 23);
        ArrayData("targets-1-1", "object_code/common/enemies/twinrova.s", "twinrova_subid1_targetPositions@pattern1", 27);
        ArrayData("targets-1-2", "object_code/common/enemies/twinrova.s", "twinrova_subid1_targetPositions@pattern2", 17);
        ArrayData("targets-1-3", "object_code/common/enemies/twinrova.s", "twinrova_subid1_targetPositions@pattern3", 25);
        ArrayData("entrance", "object_code/common/enemies/twinrova.s", "twinrova_state8@data", 8);
        ArrayData("levitation", "object_code/common/enemies/twinrova.s", "twinrova_updateZPosition@levitationZPositions", 4);
        ArrayData("attack-pattern", "object_code/common/enemies/twinrova.s", "twinrova_subid0_stateB@attackPattern", 1);
        ArrayData("merged-targets", "object_code/common/enemies/mergedTwinrova.s", "mergedTwinrova_chooseTargetPosition@targetPositions", 16);
        ArrayData("merged-attacks", "object_code/common/enemies/mergedTwinrova.s", "mergedTwinrova_lavaRoom_stateD@var03Vals", 8);
        ArrayData("merged-bats", "object_code/common/enemies/mergedTwinrova.s", "mergedTwinrova_lavaRoom_stateE@keesePositions", 8);
        ArrayData("merged-ice-low", "object_code/common/enemies/mergedTwinrova.s", "mergedTwinrova_iceRoom_stateD@positionData0", 12);
        ArrayData("merged-ice-high", "object_code/common/enemies/mergedTwinrova.s", "mergedTwinrova_iceRoom_stateD@positionData1", 8);
        ArrayData("merged-explosions", "object_code/common/enemies/mergedTwinrova.s", "mergedTwinrova_deathCutscene@explosionPositions", 12);
        Collision(0xa);
        Collision(0x8);
        Collision(0x9);
        Collision(0x7a);
        Collision(0x6);
        Collision(0xe);
        Collision(0x41);
        ArrayData("part-boundaries", "object_code/common/parts/commonCode.s", "partCommon_anglePositionOffsets", 16);
        Active(0x1);
        Active(0x3);
        Active(0x16);
        Active(0x5d);
        Active(0x5e);
        Active(0x7f);
        Active(0x4b, part: true);
        Active(0x4c, part: true);
        Active(0x4d, part: true);
        Active(0x4e, part: true);
        Part(0x4b);
        Part(0x4c);
        Part(0x4d);
        Part(0x4e);
        Table("objects/twinrova_tables", rows.ToString());

        rows.Clear().Append(profileHeader);
        Values("pillars", "object_code/ages/enemies/veranFairy.s:@pillarPositions", "veranFairy_state1@pillarPositions", 12);
        Values("mimics", "object_code/ages/enemies/veranFairy.s:@mimicPositions", "veranFairy_state1@mimicPositions", 4);
        Values("explosions", "object_code/ages/enemies/veranFairy.s:@explosionPositions", "veranFairy_state5@explosionPositions", 8);
        Values("pattern-0", "object_code/ages/enemies/veranFairy.s:@pattern0", "veranFairy_movementPatternTable@pattern0", 9);
        Values("pattern-1", "object_code/ages/enemies/veranFairy.s:@pattern1", "veranFairy_movementPatternTable@pattern1", 11);
        Values("pattern-2", "object_code/ages/enemies/veranFairy.s:@pattern2", "veranFairy_movementPatternTable@pattern2", 11);
        Values("pattern-3", "object_code/ages/enemies/veranFairy.s:@pattern3", "veranFairy_movementPatternTable@pattern3", 11);
        ArrayData("attacks", "object_code/ages/enemies/veranFairy.s", "veranFairy_attackTable", 24);
        ArrayData("speeds", "object_code/ages/enemies/veranFairy.s", "veranFairy_speedTable", 3);
        Values("wrap-keys", "object_code/ages/enemies/veranFairy.s:@data1", "veranFairy_checkLoopAroundScreen@data1", 21);
        Values("wrap-positions", "object_code/ages/enemies/veranFairy.s:@data2", "veranFairy_checkLoopAroundScreen@data2", 16);
        ArrayData("part-boundaries", "object_code/common/parts/commonCode.s", "partCommon_anglePositionOffsets", 16);
        Collision(0x6);
        Collision(0xd);
        Collision(0x39);
        Collision(0x77);
        Active(0x6);
        Active(0x64);
        Active(0x2d, part: true);
        Active(0x2f, part: true);
        Part(0x2d);
        Part(0x2f);
        Table("objects/veran_fairy_tables", rows.ToString());

        rows.Clear().Append(profileHeader);
        ArrayData("transform-probability", "object_code/ages/enemies/veranFinalForm.s", "veranFinal_turtleForm_state5@transformProbabilities", 5);
        ArrayData("spider-counters", "object_code/ages/enemies/veranFinalForm.s", "veranFinal_spiderForm_initState2@counter1Vals", 4);
        ArrayData("spider-angles", "object_code/ages/enemies/veranFinalForm.s", "veranFinal_spiderForm_decideAngle@angles", 32);
        ArrayData("bee-corners", "object_code/ages/enemies/veranFinalForm.s", "veranFinal_beeForm_screenCornerEntrances", 16);
        ArrayData("bee-counters", "object_code/ages/enemies/veranFinalForm.s", "veranFinal_beeForm_counter2Vals", 2);
        ArrayData("bee-targets", "object_code/ages/enemies/veranFinalForm.s", "veranFinal_beeForm_targetPositions", 32);
        Values("transform-sequence", "object_code/ages/enemies/veranFinalForm.s:@transformSequence", "veranFinal_transformToBeeOrSpider@transformSequence", 4);
        Collision(0x6);
        Collision(0x9);
        Collision(0x1f);
        Collision(0x6a);
        Collision(0x6b);
        Collision(0x6c);
        Collision(0x7c);
        Active(0x2);
        Active(0x16);
        Active(0x1f);
        Active(0x56, part: true);
        Active(0x58, part: true);
        Part(0x56);
        Part(0x57);
        Part(0x58);
        Values("acid-cardinals", "object_code/ages/parts/veranAcidPool.s:@table_7d98", "partCode57@table_7d98", 4);
        Values("acid-diagonals", "object_code/ages/parts/veranAcidPool.s:@table_7da9", "partCode57@table_7da9", 4);
        Values("child-angles", "object_code/ages/enemies/veranChildBee.s:@angleVals", "enemyCode1f@angleVals", 3);
        ArrayData("death-explosions", "object_code/ages/interactions/miscPuzzles.s", "miscPuzzles_subid21@explosionPositions", 16);
        Table("objects/veran_final_tables", rows.ToString());

        rows.Clear().Append("# name\tvalues\tsource\n");
        void Monkey(string name, string symbol, int count, string source, bool words = false)
        {
            int p = _symbols[symbol];
            var values = Enumerable.Range(0, count).Select(i => (words ? Word(p + i * 2) : _rom[p + i]).ToString("x4"));
            rows.Append($"{name}\t{string.Join(',', values)}\tobject_code/ages/interactions/{source}\n");
        }
        Monkey("positions", "interactionCode39_body@monkeyPositions", 40, "monkeyMain.s:@monkeyPositions");
        Monkey("jumps", "interactionCode39_body@jumpSpeeds", 4, "monkeyMain.s:@jumpSpeeds", words: true);
        Monkey("bowtie", "interactionCode63@data", 36, "accessory.s:@data");
        Table("objects/monkey_tables", rows.ToString());

        rows.Clear().Append("# kind\tkey\tbytes\tsource\n");
        void BytesRow(string key, string source, byte[] bytes) =>
            rows.Append($"bytes\t{key}\t{string.Join(',', bytes)}\t{source}\n");
        BytesRow("placements", "mainData.s:group2Map90ObjectData", [2, 0x90, .. Bytes("group2Map90ObjectData", 4, 1)]);
        for (int i = 1; i <= 2; i++)
        {
            int command = _symbols[i == 1 ? "gfxHeader74" : "gfxHeader75"];
            var tiles = GraphicsCommand(command);
            var flags = GraphicsCommand(command + 6);
            // the four visible rows are 20 tiles wide in a 32-tile VRAM map.
            var pairs = new byte[4 * 20 * 2];
            for (int cell = 0; cell < pairs.Length / 2; cell++)
            {
                int at = cell / 20 * 32 + cell % 20;
                pairs[cell * 2] = tiles[at];
                pairs[cell * 2 + 1] = flags[at];
            }
            BytesRow($"opening-{i}", $"gfxHeaders.s:GFXH_JABU_OPENING_{i}", pairs);
        }
        for (int i = 0; i < 5; i++)
            BytesRow($"idle-{i}", $"miscellaneous2.s:interactiondc_subid09:@tiles{i}",
                Bytes($"interactiondc_subid09@tiles{i}", i < 2 ? 8 : 16));
        BytesRow("bubble-positions", "interactions/97.s:@positions", Bytes("interaction97_subid01@positions", 48));
        Table("objects/jabu_tables", rows.ToString());
    }
}

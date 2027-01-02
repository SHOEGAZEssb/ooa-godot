using System;
using System.IO;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadSpecies()
    {
        var rows = new StringBuilder("# operand\tindex\tbyte\tsource\n");
        void Fire(string field, string label, int offset, int count = 1)
        {
            for (int i = 0; i < count; i++)
                rows.Append($"{field}\t{i}\t{Operand(label, offset + i):x2}\t{label}+{offset + i:x2}\n");
        }
        Fire("OrbitFrames", "fireKeese_state_uninitialized", 0x04);
        Fire("InitialZ", "fireKeese_state_uninitialized", 0x18);
        Fire("OrbitSpeed", "fireKeese_state_uninitialized", 0x1c);
        Fire("DiveFrames", "fireKeese_subid0_stateB", 0x0b);
        Fire("DiveSpeed", "fireKeese_subid0_stateB", 0x0f);
        Fire("RiseStep", "fireKeese_subid0_stateD", 0x05);
        Fire("CloseRange", "fireKeese_checkCloseToLink", 0x07);
        Fire("RelightFrames", "fireKeese_state9@atTargetPosition", 0x0a);
        Fire("RelightMidpoint", "fireKeese_stateA", 0x07);
        Fire("TorchTile", "fireKeese_state8@nextTile", 0x02);
        Fire("ScanTiles", "fireKeese_checkForNewlyLitTorch", 0x0c);
        Fire("LayoutSize", "fireKeese_state8@nextTile", 0x09);
        Fire("RoomWidth", "fireKeese_moveTowardCenterIfOutOfBounds", 0x0b);
        Fire("CenterX", "fireKeese_moveTowardCenterIfOutOfBounds", 0x18);
        Fire("CenterY", "fireKeese_moveTowardCenterIfOutOfBounds", 0x19);
        Fire("CorrectionSpeed", "fireKeese_moveTowardCenterIfOutOfBounds", 0x1f);
        Fire("SeekSpeed", "fireKeese_state8@torchFound", 0x06);
        Fire("GroundHigh", "fireKeese_moveToGround", 0x06);
        Fire("GroundStep", "fireKeese_moveToGround", 0x0b);
        Fire("LitDamage", "fireKeese_state_uninitialized", 0x08);
        Fire("UnlitDamage", "enemyCode39", 0x2a);
        Fire("AngleMask", "fireKeese_subid0_stateB", 0x1e);
        Fire("DiveZ", "fireKeese_subid0_zOffsets", 0x00, 6);
        if (!_ages)
        {
            Fire("GroundFlightSpeeds", "fireKeese_subid1_speeds", 0, 8);
            Fire("GroundFlightFrequencies", "fireKeese_subid1_animFrequencies", 0, 8);
        }
        Table("metadata/fire_keese", rows.ToString());

        void Field(string key, int index, string source, string symbol, int offset, int count = 1)
        {
            for (int i = 0; i < count; i++)
                rows.Append($"{key}{index + i}\t{Operand(symbol, offset + i)}\t{source}+${offset + i:x2}\n");
        }
        rows.Clear().Append("# owner`ttable`tindex`tvalue`tsource\n");
        Field("beamos\tstate-profile\t", 0, "object_code/common/enemies/beamos.s:enemyCode16@state_uninitialized", "enemyCode16@state_uninitialized", 0x06);
        Field("beamos\tstate-profile\t", 1, "object_code/common/enemies/beamos.s:enemyCode16@state9", "enemyCode16@state9", 0x09);
        Field("beamos\tstate-profile\t", 2, "object_code/common/enemies/beamos.s:enemyCode16@state9", "enemyCode16@state9", 0x0f);
        Field("beamos\tstate-profile\t", 3, "object_code/common/enemies/beamos.s:enemyCode16@checkFireBeam", "enemyCode16@checkFireBeam", 0x0e);
        Field("beamos\tstate-profile\t", 4, "object_code/common/enemies/beamos.s:enemyCode16@checkFireBeam", "enemyCode16@checkFireBeam", 0x12);
        Field("beamos\tstate-profile\t", 5, "object_code/common/enemies/beamos.s:enemyCode16@checkFireBeam", "enemyCode16@checkFireBeam", 0x09);
        Field("beamos\tstate-profile\t", 6, "object_code/common/enemies/beamos.s:enemyCode16@state9", "enemyCode16@state9", 0x20);
        Field("beamos\tangle-to-animation\t", 0, "object_code/common/enemies/beamos.s:@angleToAnimation", "enemyCode16@angleToAnimation", 0x00, 32);
        Field("beamos-beam\tstate-profile\t", 0, "object_code/common/parts/beam.s:partCode29@state0", "partCode29@state0", 0x06);
        Field("beamos-beam\tstate-profile\t", 1, "object_code/common/parts/beam.s:partCode29@state0", "partCode29@state0", 0x0b);
        Field("beamos-beam\tstate-profile\t", 2, "object_code/common/parts/beam.s:partCode29@state0", "partCode29@state0", 0x0d);
        Field("beamos-beam\tangle-to-animation\t", 0, "object_code/common/parts/beam.s:@table_5737", "partCode29@table_5737", 0x00, 16);
        Table("metadata/beamos_behavior", rows.ToString());
        rows.Clear().Append("# index`tvalue`tsource\n");
        Field("", 0, "object_code/common/enemies/arrowDarknut.s:arrowDarknut_state_uninitialized", "arrowDarknut_state_uninitialized", 0x03);
        Field("", 1, "object_code/common/enemies/arrowDarknut.s:arrowDarknut_setState8WithRandomAngleAndCounter", "arrowDarknut_setState8WithRandomAngleAndCounter", 0x06);
        Field("", 2, "object_code/common/enemies/arrowDarknut.s:arrowDarknut_setState8WithRandomAngleAndCounter", "arrowDarknut_setState8WithRandomAngleAndCounter", 0x04);
        Field("", 3, "object_code/common/enemies/moblinsAndShroudedStalfos.s:moblin_state_8", "moblin_state_8", 0x10);
        Table("metadata/moblin_behavior", rows.ToString());
        rows.Clear().Append("# table`tindex`tvalue`tsource\n");
        Field("counter-values\t", 0, "object_code/common/enemies/octorok.s:octorok_counter1Values", "octorok_counter1Values", 0x00, 8);
        Field("walk-counter-values\t", 0, "object_code/common/enemies/octorok.s:octorok_walkCounterValues", "octorok_walkCounterValues", 0x00, 4);
        Field("state-profile\t", 0, "object_code/common/enemies/octorok.s:octorok_state_08", "octorok_state_08", 0x10);
        Field("state-profile\t", 1, "object_code/common/enemies/octorok.s:octorok_state_0b", "octorok_state_0b", 0x05);
        Table("metadata/octorok_behavior", rows.ToString());

        rows.Clear().Append("# table`tindex`tfirst`tsecond`tsource\n");
        const string arrowOffsets = "partCommon_setPositionOffsetAndRadiusFromAngle@data";
        foreach (bool spawn in new[] { true, false })
        {
            string key = spawn ? "spawn-offsets" : "collision-radii";
            for (int i = 0; i < 4; i++)
            {
                int offset = i * 4 + (spawn ? 0 : 2);
                rows.Append($"{key}\t{i}\t{(sbyte)Operand(arrowOffsets, offset)}\t{(sbyte)Operand(arrowOffsets, offset + 1)}\t{PartSource}commonCode.s:{arrowOffsets}+${offset:x2}\n");
            }
        }
        const string delay = "partCode1a@subid1@state0";
        rows.Append($"launch-delay\t0\t{Operand(delay, 6)}\t0\t{PartSource}enemyArrow.s:{delay}+$06\n");
        int radius = Operand("partData", 0x1a * 8 + 2);
        rows.Append($"launch-radii\t0\t{radius >> 4}\t{radius & 15}\tdata/{_game}/partData.s:partData+$00d2\n");
        Table("metadata/enemy_arrow_behavior", rows.ToString());

        void Record(string name, string header, string source, params object[] fields) =>
            Table("metadata/" + name, header + string.Join('\t', fields) + "\t" + source + "\n");
        const string armos = "enemyCode1d";
        Record("armos", "# palette\tspeed\tactivation-counter\tactivation-y-offset\tactive-collision-mode\tactive-radius\tmovement-counter\tspawn-y-offset\tspawn-x-offset\tblue-palette\tblue-speed\tblue-mode\tblue-waits\tsource\n",
            "object_code/common/enemies/armos.s:subid00-01-state-operands",
            Operand(armos, 0x6b), Operand(armos, 0x6c), Operand(armos, 0xb9), 2,
            Operand(armos, 0xc8), Operand(armos, 0xd2), Operand(armos, 0xe1), Operand(armos, 0x18c), Operand(armos, 0x185),
            Operand(armos, 0x6d), Operand(armos, 0x6e), Operand(armos, 0x134),
            string.Join(',', Enumerable.Range(0x152, 4).Select(offset => Operand(armos, offset))));
        const string flyingTile = "enemyCode52";
        Record("flying_tile", "# initial-wait\tspawn-wait\trise-delta\trise-threshold\tcharge-wait\tspeed\treplacement-tiles\tsource\n",
            "object_code/common/enemies/flyingTile.s:state-operands",
            Operand(flyingTile, 0x3f), Operand(flyingTile, 0x5b), (sbyte)Operand(flyingTile, 0x93),
            (sbyte)Operand(flyingTile, 0x9a), Operand(flyingTile, 0xa2), Operand(flyingTile, 0x29),
            Convert.ToHexString(_rom.AsSpan(_symbols[flyingTile] + 0xd6, 5)).ToLowerInvariant());
        rows.Clear().Append("# layout\tchild-subid\tpositions\tsource\n");
        for (int layout = 0; layout < (_ages ? 3 : 4); layout++)
        {
            string label = $"flyingTile_layoutData@subid{layout}";
            int address = _symbols[label], end = address + 1;
            while (_rom[end] != 0 && end - address <= 64) end++;
            if (end - address > 64 || end == address + 1)
                throw new InvalidDataException($"Invalid native flying tile layout {label}.");
            rows.Append($"{layout}\t{_rom[address]:x2}\t{Convert.ToHexString(_rom.AsSpan(address + 1, end - address - 1)).ToLowerInvariant()}\tobject_code/common/enemies/flyingTile.s:{label}\n");
        }
        Table("metadata/flying_tile_layouts", rows.ToString());
        const string init = "enemyCode30@state_uninitialized", leap = "enemyCode30@stateA";
        int small = _symbols["enemyCode30@smallLeap"], big = _symbols["enemyCode30@bigLeap"];
        Record("tektite", "# even-wait\todd-wait\twait-mask\tcrouch\tspeed\tbig-leap-mask\tjump-sound\tsmall-speed-z\tsmall-gravity\tbig-speed-z\tbig-gravity\tsource\n", "object_code/common/enemies/tektite.s:enemyCode30",
            Operand(init, 8), Operand(init, 12), Operand(init, 17), Operand("enemyCode30@state8", 20),
            Operand(init, 23), Operand(leap, 7), Operand(leap, 31),
            (short)Word(small), _rom[small + 2], (short)Word(big), _rom[big + 2]);
        const string angle = "waterTektike_decideNewAngle", walls = "waterTektite_getAdjacentWallsBitsetGivenAngle";
        const string jump = "fish_subid00@leapOutOfWater", waits = "fish_setRandomCounter1@counter1Vals";
        const string poses = "fish_updateAnimationFromAngle@animations";
        Record("piranha", "# wait0\twait1\twait2\twait3\tair-mode\tspeed-z\tgravity\tfirst-water-tile\twater-tile-count\tright\tleft\tsource\n",
            "object_code/common/enemies/piranha.s:fish_subid00",
            Operand(waits, 0), Operand(waits, 1), Operand(waits, 2), Operand(waits, 3),
            Operand(jump, 5), (short)(Operand(jump, 13) | Operand(jump, 16) << 8), Operand("fish_subid00@state9", 1),
            Operand("fish_updatePosition", 31), Operand("fish_updatePosition", 33), Operand(poses, 1), Operand(poses, 3));
        Record("water_tektite", "# swim\trest\tangle-mask\tangle-offset\tfirst-water-tile\twater-tile-count\trecoil-speed\tsource\n", "object_code/common/enemies/waterTektite.s:enemyCode3a",
            Operand(angle, 8), Operand("waterTektike_state8", 10), Operand(angle, 19), Operand(angle, 21),
            Operand(walls, 38), Operand(walls, 40), Operand("enemyCode3a", 15));
        Record("goponga_flower", "# first-wait\topen\tfire-counter\trepeat-wait\tfire-mask\tsource\n", "object_code/common/enemies/gopongaFlower.s:enemyCode25",
            Operand("enemyCode25@state_uninitialized", 4), Operand("enemyCode25@state8", 5), Operand("enemyCode25@state9", 7),
            Operand("enemyCode25@counter1Vals", 0), Operand("enemyCode25@state9", 17));
        // rst_jumpTable leaves the low byte of the state-zero pointer in A.
        Record("keese_initialization", "# initial-speed`tsource\n", "code/bank0.s:rst_jumpTable;object_code/common/enemies/keese.s:keese_state_uninitialized->ecom_setSpeedAndState8",
            Operand("enemyCode32@normalStatus", 6).ToString("x2"));
        int start = _symbols["enemyCode18"];
        int B(int offset) => _rom[start + offset];
        Record("buzzblob_behavior", "# speed\tangle-mask\tduration-mask\tduration-base\tshock-frames\ttext-base\ttext-mask\tsource\n", "object_code/common/enemies/buzzblob.s:enemyCode18",
            B(0x61), B(0x8e), B(0x8d), B(0x95), B(0x2b), $"{B(0xd6):x2}{B(0xd3):x2}", B(0xd1));
        start = _symbols["enemyCode08"];
        Record("river_zora_behavior", "# spawn-x-limit\tspawn-y-mask\tsurfacing-frames\thidden-mask\thidden-base\twater-base\twater-count\tsource\n", "object_code/common/enemies/riverZora.s;code/bank0.s:checkTileAtPositionIsWater",
            B(0x34), 0x7f, B(0x4f), B(0x8e), B(0x90), Operand("checkTileAtPositionIsWater", 4), Operand("checkTileAtPositionIsWater", 6));
        start = _symbols["enemyCode45"];
        int extend = _ages ? 0xce : 0xbc;
        Record("pincer", "# slots\tapproach-distance\textend-step\textend-limit\thold-updates\tcooldown-updates\tbody-animation\tsplash-y-offset\tsource\n", "object_code/common/enemies/pincer.s:enemyCode45",
            B(0x31), B(0x7e), B(extend), B(extend + 2), B(extend + 13), B(extend + 33), B(extend + 50),
            _ages ? (sbyte)B(0xb6) : 0);

        void Values(string source, params int[] data)
        {
            for (int i = 0; i < data.Length; i++)
                rows.Append($"{i}\t{data[i]}\t{source}\n");
        }
        void Series(string name, string source, params int[] data)
        {
            for (int i = 0; i < data.Length; i++)
                rows.Append($"{name}\t{i}\t{data[i]}\t{source}\n");
        }
        int[] Data(string name, int count, bool signed = false) =>
            Array.ConvertAll(Bytes(name, count), b => signed ? (int)(sbyte)b : b);

        rows.Clear().Append("# table\tindex\tvalue\tsource\n");
        const string speeds = "keese_updateDeceleration@speeds", masks = "keese_updateDeceleration@bits";
        Series("deceleration-speeds", EnemySource + "keese.s:" + speeds, Data(speeds, 8));
        Series("deceleration-animation-masks", EnemySource + "keese.s:" + masks, Data(masks, 8));
        start = _symbols["enemyCode32"];
        Series("state-profile", EnemySource + "keese.s:keese_state_uninitialized", B(0x50), B(0xc5), B(0x13b),
            B(0xb7), B(0xd2), B(0xd5), B(0x52), B(0x42), B(0x88), B(0x99), B(0xa8), B(0xa4), B(0x144), B(0x149));
        CommonTable("keese_behavior", rows.ToString());

        rows.Clear().Append("# index`tvalue`tsource\n");
        start = _symbols["enemyCode10"];
        // inc (hl) on the high byte of speedZ increments it by one pixel per frame.
        Values("object_code/common/enemies/rope.s:subid00+subid01-state-operands", B(0x42), B(0xc0), B(0xdf), B(0xe3), B(0xab), B(0x1bd), B(0x1ca),
            B(0xfe), 1 << 8, B(0x11c), B(0x121));
        Table("metadata/rope_behavior", rows.ToString());
        rows.Clear().Append("# index\tvalue\tsource\n");
        start = _symbols["enemyCode31"];
        Values("object_code/common/enemies/stalfos.s:state-operands", B(0xf8), B(0xe7), B(0x52), (short)Word(start + 0x7a), B(0x90), B(0x88), B(0x146));
        Table("metadata/stalfos_behavior", rows.ToString());

        rows.Clear().Append("# subid\tmode\ttile\tdebris\tsource\n");
        const string covers = "enemyCode58@collisionAndTileData";
        const string debris = "enemyCode58@debrisTypes";
        for (int i = 0; i < 4; i++)
            rows.Append($"{i:x2}\t{Operand(covers, i * 2):x2}\t{Operand(covers, i * 2 + 1):x2}\t{Operand(debris, i):x2}\t{EnemySource}bushOrRock.s:{covers}+{i * 2:x2};{debris}+{i:x2}\n");
        Table("metadata/spiny_beetle_covers", rows.ToString());
        const string disable = "enemyCode58@checkDisableDestruction";
        const string beetleInit = "enemyCode1b@state_uninitialized", scrubInit = "dekuScrub_state_uninitialized";
        Record("enemy_cover_operands", "# rock-mode\tbeetle-var03\tscrub-var03\tsource\n",
            $"{EnemySource}bushOrRock.s:{disable}+0f;spinyBeetle.s:{beetleInit}+26;dekuScrub.s:{scrubInit}+19",
            Operand(disable, 0x0f), Operand(beetleInit, 0x26), Operand(scrubInit, 0x19));

        rows.Clear().Append("# field\tvalue\tsource\n");
        start = _symbols["enemyCode14"];
        void Beetle(string field, int value, string source = "object_code/common/enemies/spikedBeetle.s:enemyCode14") =>
            rows.Append($"{field}\t{value}\t{source}\n");
        Beetle("wander-speed", B(0x97));
        Beetle("approach-radius", B(0x9d));
        Beetle("charge-speed", B(0xda));
        Beetle("acceleration-mask", B(0x151));
        Beetle("speed-step", B(0x15a));
        Beetle("maximum-speed", B(0x157));
        Beetle("charge-counter", B(0x147));
        Beetle("wall-rest", B(0xc4));
        Beetle("flipped-wait", B(0x45));
        Beetle("shake-threshold", B(0xfc));
        Beetle("gravity", B(0x60));
        Beetle("initial-speed-z", (short)Word(start + 0x35));
        Beetle("recoil-speed", B(0x71));
        Beetle("flip-back-speed", B(0xe8));
        Beetle("landing-radius", B(0x4a));
        Beetle("flipped-mode", B(0x41));
        Beetle("armored-invincibility", 256 - Operand(DamageTable, 0x35), DamageSource + "ENEMYDMG_34");
        for (int i = 0; i < 4; i++)
            Beetle($"shake-{i}", (sbyte)Operand("enemyCode14@xOscillationOffsets", i), EnemySource + "spikedBeetle.s:@xOscillationOffsets");
        Table("metadata/spiked_beetle", rows.ToString());

        int[] Effects(int mode) => Enumerable.Range(0, CollisionTypeCount).Select(i => CollisionEffect(mode, i)).ToArray();
        int[] Mask(int id) => Enumerable.Range(0, CollisionTypeCount).Select(i => CollisionBit("enemyActiveCollisions", id, i)).ToArray();
        int Mode(int id) => Operand("enemyData", id * 4 + 1) & 0x7f;
        rows.Clear().Append("# table`tindex`tvalue`tsource\n");
        start = _symbols["enemyCode2d"];
        Series("state-profile", "object_code/common/enemies/podobooTower.s:states8-D", B(0x3a), B(0x69), B(0x6c), B(0x84), B(0xc5));
        Series("radii", EnemySource + "podobooTower.s:@data", Data("enemyCode2d@data", 15));
        Series("collision-effects", $"data/{_game}/objectCollisionTable.s:objectCollisionTable+01e0", Effects(0x0f));
        Table("metadata/podoboo_tower_behavior", rows.ToString());
        if (!_ages)
        {
            // Seasons uses the same wallmaster.s dispatch but not the legacy Ages behavior archive.
            start = _symbols["enemyCode28"];
            rows.Clear().Append("# index\tvalue\tsource\n");
            Values("object_code/common/enemies/wallmaster.s:state-entry-operands",
                B(0x6a), B(0x80), (sbyte)B(0xc6), B(0xdb), B(0xf3), B(0x102), B(0x156), B(0x144), (sbyte)B(0x161), (sbyte)B(0x166));
            Table("metadata/wallmaster_behavior", rows.ToString());
            var podoboo = new StringBuilder("# value\tsource\n");
            podoboo.Append($"{Operand("podoboo_state8",7)}\tobject_code/common/enemies/podoboo.s:podoboo_state8\n");
            podoboo.Append($"{(short)Word(_symbols["podoboo_beginMovingUp"]+16)}\tobject_code/common/enemies/podoboo.s:podoboo_beginMovingUp\n");
            podoboo.Append($"{Operand("podoboo_updatePosition",17)}\tobject_code/common/enemies/podoboo.s:podoboo_updatePosition\n");
            foreach(var value in Bytes("podoboo_counter1Vals",4)) podoboo.Append($"{value}\tobject_code/common/enemies/podoboo.s:podoboo_counter1Vals\n");
            Table("objects/podoboo_behavior",podoboo.ToString());
        }


        rows.Clear().Append("# profile\tindex\tvalue\tsource\n");
        start = _symbols["enemyCode35"];
        Series("state-profile", "object_code/common/enemies/floorMaster.s:state-profile", B(0x68), B(0xa4), B(0x86), B(0x8b), B(0x10b), B(0x165),
            B(0x17e), B(0x182), B(0x273), B(0x275), B(0xd5), B(0xdb), B(0xf9), B(0xf2), (sbyte)B(0x19), B(0x14d));
        Series("hover-z", EnemySource + "floorMaster.s:hover-z", Data("floormaster_stateA@zVals", 8, true));
        Series("chase-z", EnemySource + "floorMaster.s:chase-z", Data("floormaster_updateZPosition@zVals", 8, true));
        Series("collision-effects", $"data/{_game}/objectCollisionTable.s:ENEMYCOLLISION_FLOORMASTER", Effects(Mode(0x35)));
        Series("active-collisions", $"data/{_game}/enemyActiveCollisions.s:ENEMY_FLOORMASTER", Mask(0x35));
        start = _symbols["linkState0c"];
        Series("link-return", "object_code/common/specialObjects/link.s:linkState0c", B(11), B(21),
            Operand("enemyCode35", 0x15), B(51), B(54), B(57));
        Table("metadata/floormaster", rows.ToString());

        rows.Clear().Append("# profile\tindex\tvalue\tsource\n");
        start = _symbols["enemyCode0e"];
        const string trap = EnemySource + "bladeAndFlameTrap.s:";
        Series("blue", trap + "blue-state-operands", B(0xa2), B(0xbf), B(0xb6), B(0x100), B(0xed), B(0xe7), B(0xf3), B(0x113));
        Series("red", trap + "red-state-operands", B(0x5b), B(0x62), B(0x73));
        Series("green", trap + "green-state-operands", B(0x14f), B(0x14d), B(0x17d), B(0x18d));
        Series("gold", trap + "gold-state-operands", B(0xba));
        const string linkDamage = "applyDamageToLink@damageTypeTable";
        Series("armor", DamageSource + linkDamage, Operand(linkDamage, 0x12), Operand(linkDamage, 0x16), Operand(linkDamage, 0x1a));
        const string turn = "giantBladeTrap_subid03_state8";
        Series("giant-state", _game + ":giantBladeTrap_subid02_state8+subid03_state8+commonState9;code/collisionEffects.s:ENEMYDMG_34",
            Operand(turn, 10), Operand("giantBladeTrap_commonState9", 30), Operand(turn, 6), 256 - Operand(DamageTable, 0x35),
            Operand("enemyCode2a", 20), Operand("giantBladeTrap_subid02_state8", 6));
        const string speedsLabel = "giantBladeTrap_updateSpeed@speeds", probes = "giantBladeTrap_checkCanMoveInDirection@positionOffsets";
        Series("giant-speeds", _game + ":" + speedsLabel, Data(speedsLabel, 6));
        Series("giant-probes", _game + ":" + probes, Data(probes, 16));
        Series("giant-effects", _game + ":objectCollisionTable", Effects(Mode(0x2a)));
        Series("giant-active", _game + ":enemyActiveCollisions", Mask(0x2a));
        Table("metadata/blade_trap", rows.ToString());

        rows.Clear().Append("# index\tvalue\tsource\n");
        int index = 0;
        void Moblin(string source, params int[] data)
        {
            foreach (int value in data) rows.Append($"{index++}\t{value}\t{source}\n");
        }
        Moblin("object_code/common/enemies/boomerangMoblin.s:@state_uninitialized", Operand("enemyCode0a", 0x3b));
        Moblin(EnemySource + "boomerangMoblin.s:@counterVals", Data("enemyCode0a@counterVals", 4));
        start = _symbols["partCode21"];
        Moblin(PartSource + "moblinBoomerang.s:state-operands;partData.s:$21", B(0x28), B(0x2b), B(0x2f),
            B(0x8f), B(0x91) - B(0x8f), B(0x89), Operand("partData", 0x21 * 8 + 2) & 15, B(0x76),
            -(sbyte)Operand("partData", 0x21 * 8 + 3) / 2);
        Table("metadata/boomerang_moblin", rows.ToString());
    }
}

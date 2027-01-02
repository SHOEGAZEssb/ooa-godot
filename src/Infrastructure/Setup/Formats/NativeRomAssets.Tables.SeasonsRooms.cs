using System;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadSeasonsRooms()
    {
        if (_ages) return;
        int Extend(int offset) => Operand("interactionCodedc_subid0@state1", offset);
        int Retract(int offset) => Operand("interactionCodedc_subid0@state3", offset);
        byte[] positions = Bytes("table_675a", Extend(8));
        int puff = Operand("func_6744", 20);
        Table("objects/timed_bridge", "# positions\tbridge-tile\tgap-tile\textend-ticks\thold-ticks\tretract-ticks\n" +
            $"{string.Join(',', positions)}\t{Extend(18)}\t{Retract(19)}\t{puff}\t{Extend(27)}\t{Retract(24)}\n");

        var rows = new StringBuilder("# group\troom\tsubid\tposition\tsave-address\trewards\tsource\n");
        string rewards = string.Join(',', Bytes("interactionCode1d@state1@chosenRupeeVal", 16));
        int grid = _symbols["interactionCode1d@state0@rupeeRoomTable"];
        foreach (var (subid, room) in new[] { (0, 0x2e), (1, 0xbb) })
        {
            int p = grid + subid * 3;
            rows.Append($"4\t{room:x2}\t{subid}\t{_rom[p]:x2}\t{Word(p + 1):x4}\t{rewards}\ttileReplacement_group4Map{room:x2}\n");
        }
        Table("objects/rupee_rooms", rows.ToString());

        rows.Clear().Append("# group\troom\tceiling-masks\tsecond-ceiling-masks\tsource\n");
        foreach (var (group, room, twoFloors) in new (int, int, bool)[]
        {
            (4,0x3e,false),(4,0x3f,false),(4,0x43,false),(4,0xb4,false),(4,0xc1,false),
            (4,0xc2,false),(4,0xd3,false),(5,0x37,false),(5,0x38,true),(5,0x3a,true),
            (5,0x45,false),(5,0x49,false),(5,0x4d,false)
        })
        {
            string label = $"trampoline_group{group}Room{room:x2}";
            string Masks(int floor) => string.Join(',', Enumerable.Range(0, 11)
                .Select(y => Word(_symbols[label] + (floor * 11 + y) * 2)));
            rows.Append($"{group:x2}\t{room:x2}\t{Masks(0)}\t{(twoFloors ? Masks(1) : "-")}\t{label}\n");
        }
        Table("objects/trampoline_ceilings", rows.ToString());

        Table("objects/explorers_crypt_armos", "# positions\tsource\n" +
            $"{string.Join(',', Bytes("D7randomlyPlaceNonEnemyArmos_body@armosPositions", 8))}\tD7randomlyPlaceNonEnemyArmos_body@armosPositions\n");

        const string pattern = "d4floorTrapRoom_tilesToBreak";
        const string traps = "seasonsTable_0c_694c";
        rows.Clear().Append("# subid\tprobe-y\tsegments\tsource\n");
        foreach (int sub in new[] { 1, 2, 3 })
        {
            int p = Pointer(_symbols[traps], sub);
            var segments = new System.Collections.Generic.List<string>();
            while (_rom[p] != 0xff)
            {
                if (segments.Count >= 4 || _rom[p + 1] > 4)
                    throw new System.IO.InvalidDataException($"ENEMY $0f:${sub:x2} invalid segment.");
                segments.Add($"{(sbyte)_rom[p]},{_rom[p + 1]},{Operand("seasonsTable_0c_68ed", _rom[p + 1])}");
                p += 2;
            }
            rows.Append($"{sub:x2}\t{(sbyte)Operand("seasonsTable_0c_69c1",sub)}\t{string.Join(';',segments)}\t{traps}\n");
        }
        Table("objects/rolling_spikes", rows.ToString());
        var holes = Bytes(pattern, 37);
        if (holes[^1] != 0 || holes[..^1].Any(position => position == 0 || position >= 0xb0))
            throw new System.IO.InvalidDataException($"{pattern}: invalid floor sequence.");
        Table("objects/dancing_dragon", "# holes\tintro-base64\tsource\n" +
            $"{string.Join(',', holes[..^1])}\t{Base64(Dialogue(0x2f02))}\t{pattern}\n");

        rows.Clear().Append("# label\tvalues\n");
        void Range(string label, int length) => rows.Append($"{label}\t{string.Join(',', Bytes(label, length))}\n");
        Range("interactionCode90@jewelPositions", 9);
        Range("interactionCode90@gateOpenTiles", 16);
        Range("interactionCode90@puffPositions", 16);
        Range("interactionCode92@xPositions", 4);
        // jewel.s state0: ld l,Interaction.yh / ld (hl),$2c.
        if (Operand("interactionCode92@state0", 14) != 0x2e ||
            Operand("interactionCode92@state0", 15) != 0x4b ||
            Operand("interactionCode92@state0", 16) != 0x36)
            throw new System.IO.InvalidDataException("interactionCode92@state0: expected jewel Y write.");
        rows.Append($"interactionCode92@state0\t{Operand("interactionCode92@state0", 17)}\n");
        Table("objects/jewel_gate", rows.ToString());
        rows.Clear().Append("# label\tvalues\n");
        Range("enemyCode7d@table_7828", 6);
        Range("enemyCode7d@subid1@table_78f6", 8);
        Range("enemyCode7d@subid2@table_79d9", 4);
        Range("table_7afe", 30);
        Table("objects/manhandla", rows.ToString());
        rows.Clear().Append("# label\tvalues\n");
        Range("enemyCode77@state8@table_6169", 32);
        Range("table_62c8", 4);
        Range("table_6300", 4);
        Range("table_633e", 16);
        Range("table_6e10", 3);
        Table("objects/frypolar", rows.ToString());
        rows.Clear().Append("# label\tvalues\n");
        Range("enemyCode7f@table_7c04", 12);
        Range("table_7edf", 4);
        Table("objects/medusa_head", rows.ToString());
        rows.Clear().Append("# index\ty\tx\n");
        byte[] likeLikeSpawns=Bytes("likelike_setChildSpawnPosition@spawnPositions",8);
        for(int index=0;index<4;index++)
            rows.Append($"{index}\t{likeLikeSpawns[index*2]}\t{likeLikeSpawns[index*2+1]}\n");
        Table("objects/like_like_spawn_positions",rows.ToString());
        rows.Clear().Append("# sequence\tstep\tdirection\tseason\tsource\n");
        for(int sequence=0;sequence<2;sequence++)
        for(int step=0;step<4;step++)
        {
            string label=sequence==0?$"screenTransitionLostWoods@transition{step}":
                $"screenTransitionLostWoods@checkSwordUpgradeTransitions@transition{step}";
            if(Operand(label,0)!=1)throw new System.IO.InvalidDataException("Lost Woods source must load BC.");
            rows.Append($"{sequence}\t{step}\t{Operand(label,2)}\t{Operand(label,1)}\t{label}\n");
        }
        Table("objects/lost_woods_sequences",rows.ToString());
        rows.Clear().Append("# label\tvalues\n");
        Range("table_5e6b", 8);
        Range("table_5e73", 8);
        Range("table_5e9b", 8);
        Range("flags_5f35", 2);
        Range("table_5f37", 4);
        Range("table_601e", 16);
        Range("table_6047", 4);
        Range("seasonsTable_10_6c5b", 16);
        Table("objects/poe_sisters", rows.ToString());
        rows.Clear().Append("# label\tvalues\n");
        Range("gleeokWanderAngles", 64);
        Range("enemyCode06@subid2@stateB@var03_01@table_6a54", 8);
        Range("partCode43@table_7245", 6);
        Table("objects/gleeok", rows.ToString());
        rows.Clear().Append("# label\tvalues\n");
        Range("generalOnox_subid2@table_5c1f", 8);
        Range("generalOnox_func_5c63@table_5c71", 4);
        Range("partCode47@table_775f", 16);
        Range("partCode48@table_7847", 10);
        Range("partCode48@table_78bb", 6);
        Range("paletteData48c8", 8);
        Range("paletteData48d0", 8);
        Range("paletteData48e8", 64);
        Table("objects/onox_operands", rows.ToString());
        rows.Clear().Append("# delay\tposition\n");
        byte[] floorTrap = Bytes("partCode0a@subid4@crackedTileTable", 67);
        if (floorTrap[^1] != 0) throw new System.IO.InvalidDataException("Ancient Ruins floor trap missing terminator.");
        for (int i = 0; i < floorTrap.Length - 1; i += 2)
            rows.Append($"{floorTrap[i]}\t{floorTrap[i + 1]:x2}\n");
        Table("objects/ancient_ruins_floortrap", rows.ToString());
        rows.Clear().Append("# label\tvalues\n");
        Range("table_5053", 24);
        Range("table_50cb", 4);
        Range("table_511a", 8);
        Range("gohma_positionOffsets", 8);
        Range("gohma_decideMovementDuration@counter1Vals", 4);
        Range("gohma_counter1Vals", 8);
        Range("gohma_claw_setPositionInLunge@positions", 10);
        Range("gohma_clawSlamPositionOffsets", 8);
        Range("gohma_gel_subid0@gohma_gel_seasonsTable_0d_6e4a", 8);
        Range("gohma_gel_subid3@seasonsTable_0d_6f73", 2);
        Range("seasonsTable_0d_6f95", 16);
        Table("objects/dancing_dragon_bosses", rows.ToString());

        rows.Clear().Append("# label\tvalues\n");
        Range("screenFlashingData@data4", 8);
        Range("flameOfDestructionCutscene_state1@warpDest", 5);
        // ld bc,room / ld a,scrollX, ld (hl),n for each ball coordinate, ld bc,yx.
        Operands("bank3CutsceneLoadRoomOfRites", (1, 0x01), (2, null), (12, 0x3e));
        Operands("enemyCode7c@state1", (20, 0x36), (24, 0x36), (28, 0x36));
        Operands("seasonsFunc_0e_5523", (3, 0x01), (4, null));
        void Operands(string label, params (int Offset, int? Opcode)[] fields)
        {
            rows.Append(label).Append('\t');
            rows.AppendJoin(',', fields.Select(field =>
            {
                if (field.Opcode is int op && Operand(label, field.Offset) != op)
                    throw new System.IO.InvalidDataException($"{label}+${field.Offset:x2} expected opcode ${op:x2}.");
                return Operand(label, field.Offset + 1);
            })).Append('\n');
        }
        Range("interactionCodeb0@positions", 10);
        Range("loadInteracIdb4@subid6", 6);
        Range("twinrovaWitches_getOamFlags@oamFlagsData", 8);
        Range("magnetTilesTable", 8);
        Range("parentItemCode_magnetGloves@offsetsToCheck", 20);
        Range("interactionCode62@subid1@table_504b", 8);
        Range("interactionCode7b@table_75c1", 32);
        Range("interactionCodea2@directions", 16);
        Range("itemCode29@magnetBallSpeeds", 8);
        Range("magunesuTable_0d_6cde", 8);
        Range("magunesuTable_0d_6d14", 4);
        Range("table_5594", 8);
        Range("table_559c", 6);
        Range("table_55a2", 6);
        Range("table_55a8", 3);
        Range("table_55ab", 4);
        Range("table_55af", 16);
        Range("enemyCode7c@subid2@table_74ed", 6);
        Range("enemyCode7c@subid2@table_7524", 4);
        Range("enemyCode7c@subid2@table_75b7", 12);
        Range("table_7751", 6);
        Range("enemyCode55@seasonsTable_0d_7462", 2);
        // table_55bf also names an unrelated bank $0a table. Syger's follows table_55af.
        rows.Append($"table_55bf\t{string.Join(',', _rom.AsSpan(_symbols["table_55af"] + 16, 20).ToArray())}\n");
        Table("objects/unicorns_cave", rows.ToString());

        rows.Clear().Append("# subid\ttreasure\ttreasure-subid\tcompletion-text-id\tcompletion-message-base64\tsource\n");
        void Treasure(int subid, string label, int completion = 0, int loadBc = 0)
        {
            if (Operand(label, loadBc) != 0x01)
                throw new System.IO.InvalidDataException($"Seasons $6b:${subid:x2} {label} expected ld bc at +${loadBc:x2}.");
            string message = completion == 0 ? "" : Base64(Dialogue(completion));
            rows.Append($"{subid:x2}\t{Operand(label, loadBc + 2):x2}\t{Operand(label, loadBc + 1):x2}\t{completion:x4}\t{message}\tobject_code/seasons/interactions/miscellaneous1.s:{label}\n");
        }
        Treasure(0x05, "dragonKey");
        Treasure(0x0a, "staticHeartPiece", Operand("updateTextbox@standardTextStatef", 19));
        Treasure(0x19, "staticGashaSeed");
        Treasure(0x1a, "underwaterGashaSeed");
        Treasure(0x1f, "sidescrollingStaticGashaSeed");
        Treasure(0x20, "sidescrollingStaticSeedSatchel");
        Treasure(0x21, "mtCuccoBananaTree", loadBc: 0x0f);
        Treasure(0x22, "hardOre", loadBc: 0x08);
        Table("objects/static_treasures", rows.ToString());

        // The two native producers share the ring allocation and explicit var38 override.
        // The dig spot chooses its tier before attempting allocation, while the
        // Green Joy Ring waits for the room trigger and falls from above the screen.
        int reward = _symbols["greenJoyRing"], create = _symbols["createRingTreasure"];
        int dig = _symbols["randomRingDigSpot"], sharedCreate = _symbols["createRingTreasureAtPosition"];
        int fall = _symbols["interactionCode60@spawnMode2"];
        if (_rom[reward + 13] != 0x01 || _rom[reward + 16] != 0xcd || Word(reward + 17) != create ||
            _rom[create + 8] != 0x2d || _rom[create + 12] != 0x78 || Word(create + 13) != 0xf0cb ||
            _rom[fall + 77] != 0x30 || _rom[dig + 3] != 0xe6 || _rom[dig + 4] != 0x20 ||
            _rom[dig + 8] != 0x0e || _rom[dig + 10] != 0xcd || Word(dig + 11) != _symbols["getRandomRingOfGivenTier"] ||
            _rom[dig + 13] != 0x41 || _rom[dig + 14] != 0x0e || _rom[dig + 16] != 0xc3 ||
            Word(dig + 17) != (sharedCreate & 0x3fff) + 0x4000 ||
            _rom[sharedCreate] != 0xcd || Word(sharedCreate + 1) != create)
            throw new System.IO.InvalidDataException("Unexpected Seasons $6b ring allocation, tier selection or landing sound gate.");
        Table("objects/triggered_rings", "# subid\ttreasure\ttreasure-subid\tring\ttier\trequires-trigger\tdelay\tbounces\tgravity\tbounce-speed\tsound\tsource\n" +
            $"0d\t{_rom[create + 8]:x2}\t{_rom[reward + 14]:x2}\t{_rom[reward + 15]:x2}\tff\t1\t{_rom[fall + 17]}\t" +
            $"{_rom[fall + 28]}\t{_rom[fall + 57]}\t{(short)Word(fall + 89)}\t{_rom[fall + 19]:x2}\t" +
            "object_code/seasons/interactions/miscellaneous1.s:greenJoyRing\n" +
            $"18\t{_rom[create + 8]:x2}\t{_rom[dig + 15]:x2}\tff\t{_rom[dig + 9]:x2}\t0\t0\t0\t0\t0\t00\t" +
            "object_code/seasons/interactions/miscellaneous1.s:randomRingDigSpot\n");
    }
}

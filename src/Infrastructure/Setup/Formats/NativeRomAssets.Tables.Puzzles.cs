using System;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadPuzzles()
    {
        if (!_ages) return;
        var rows = new StringBuilder("# position\ttile\tsource\n");
        byte[] wanted = Bytes("miscPuzzles_subid0c_wantedTiles", 5);
        foreach (byte position in wanted.Skip(1))
            rows.Append($"{position:x2}\t{wanted[0]:x2}\t" + "miscPuzzles.s:miscPuzzles_subid0c_wantedTiles" + "\n");
        Table("objects/jabu_hook_key_tiles", rows.ToString());

        int dungeon = Operand("interactiondc_subid11", 10);
        Table("objects/dungeon_boss_key_mirrors", "# id\tsubid\tdungeon\tsource\n" +
            $"dc\t11\t{dungeon:x2}\t" + "object_code/ages/interactions/miscellaneous2.s:interactiondc_subid11" + "\n");
        rows.Clear().Append("# id\tsubid\tflag\ttarget-room\tsource\n");
        foreach (string label in new[] { "miscPuzzles_subid08", "miscPuzzles_subid09" })
        {
            int flag = 1 << (Operand(label, 7) >> 3 & 7);
            rows.Append($"90\t{label[^2..]}\t{flag:x2}\t{Operand(label, 10):x2}\tobject_code/ages/interactions/miscPuzzles.s:{label}\n");
        }
        Table("objects/dungeon_room_flag_mirrors", rows.ToString());

        rows.Clear().Append("# room\tflag\tbit\tsource\n");
        for (int i = 0; i < 4; i++)
        {
            // each ld l,room is followed by bit n,(hl) and a conditional set m,b.
            int start = _symbols["interaction21_subid18"] + 5 + i * 8;
            int flag = 1 << (_rom[start + 3] >> 3 & 7), bit = _rom[start + 7] >> 3 & 7;
            rows.Append($"{_rom[start + 1]:x2}\t{flag:x2}\t{bit}\t" + "object_code/ages/interactions/dungeonEvents.s:interaction21_subid18" + "\n");
        }
        Table("objects/dungeon_crystal_restore", rows.ToString());

        int eye = _symbols["screenTransitionEyePuzzle"], clear = _symbols["clearEyePuzzleVars"];
        int room = Operand("mapTransitionGroup5Data", 0);
        int required = Operand("interactionCodee2", 0xa7), spin = Operand("interactionCodee2", 0xf4), excluded = Operand("interactionCodee2", 0xb2);
        Table("objects/eye_puzzle", "# group\troom\tcounter-address\tsecond-counter-address\tcorrect-direction-address\trequired-transitions\tspin-updates\texcluded-direction\tsource\n" +
            $"5\t{room:x2}\t{Word(clear + 2):x4}\t{Word(clear + 5):x4}\t{Word(eye + 7):x4}\t{required}\t{spin}\t{excluded}\t" +
            "bank1.s:screenTransitionEyePuzzle;statueEyeball.s:$03/$04" + "\n");
        rows.Clear().Append("# group\troom\torder\tsubid\tpacked-position\tactive-counter\tgfx\tenemy-collision-mode\tradius-y\tradius-x\tsource\n");
        byte[] stats = Bytes("partData", 3, 0x46 * 8);
        int timer = Operand("partCode46", 6);
        foreach (var p in _placements.Where(p => p.Op == 8 && p.Id == 0x46))
            rows.Append($"{p.Group}\t{p.Room:x2}\t{p.Order}\t{p.Sub:x2}\t{p.Position:x2}\t{timer:x2}\t{stats[0]:x2}\t{stats[1]:x2}\t" +
                $"{stats[2] >> 4:x2}\t{stats[2] & 15:x2}\tobjects/ages/mainData.s:{p.Label};object_code/ages/parts/seedShooterEyeStatue.s:partCode46;data/ages/partData.s:partData+0230\n");
        Table("objects/seed_shooter_eye_statues", rows.ToString());

        rows.Clear().Append("# order\tposition\texpected-mask\treset-position\tsource\n");
        int iTorch = 0;
        foreach (int offset in new[] { 5, 13, 20, 27 })
        {
            int tile = Operand("miscPuzzles_subid07@checkLitTorches", offset);
            int mask = Operand("miscPuzzles_subid07@torchLightOrder", iTorch);
            int reset = Operand("miscPuzzles_subid07@litWrongTorch", 13 + 7 * iTorch);
            rows.Append($"{iTorch}\t{tile:x2}\t{mask:x2}\t{reset:x2}\t" + "object_code/ages/interactions/miscPuzzles.s:miscPuzzles_subid07" + "\n");
            iTorch++;
        }
        Table("objects/mermaid_torch_order", rows.ToString());
        rows.Clear().Append("# subid\tfirst\tsecond\tsource\n");
        byte[] torches = Bytes("slateSlot_placeSlate@torchPositions", 8);
        for (int i = 0; i < torches.Length; i += 2)
            rows.Append($"{i / 2:x2}\t{torches[i]:x2}\t{torches[i + 1]:x2}\t" + "scripts/ages/scriptHelper.s:slateSlot_placeSlate/@torchPositions" + "\n");
        Table("objects/slate_slot_torches", rows.ToString());

        var trap = _placements.Single(p => p.Op == 1 && p.Id == 0x90 && p.Sub == 0x1f);
        int interval = Operand("miscPuzzles_subid1f@state1", 5), delay = Operand("miscPuzzles_subid1f@doneCheckingIfTrapped", 24);
        string offsets = string.Join(',', Bytes("miscPuzzles_subid1f@offsetsToCheck", 8).Select(b => b.ToString("x2")));
        byte[] warp = Bytes("miscPuzzles_subid1f@warpDest", 5);
        Table("objects/puzzle_trap_resets", "# group\troom\torder\tinterval\tdelay\toffsets\tdest-group\tdest-room\tsource-transition\tdest-position\tdest-transition\tsource\n" +
            $"{trap.Group}\t{trap.Room:x2}\t{trap.Order}\t{interval}\t{delay}\t{offsets}\t{warp[0] & 0x7f}\t{warp[1]:x2}\t{warp[2]:x2}\t{warp[3]:x2}\t{warp[4]:x2}\t" +
            "objects/ages/mainData.s:group4Map9bObjectData;object_code/ages/interactions/miscPuzzles.s:miscPuzzles_subid1f" + "\n");

        int scan = Operand("findTileInRoom", 3), somaria = Operand("interactionCodebd", 0x35);
        string directions = string.Join('\t', Bytes("interactionCheckAdjacentTileIsSolid_viaDirection@dirOffsets", 4).Select(b => b.ToString("x2")));
        Table("objects/pushblock_synchronizer_rules", "# scan-start\texcluded-tile\tup-offset\tright-offset\tdown-offset\tleft-offset\tsource\n" +
            $"{scan:x2}\t{somaria:x2}\t{directions}\t" + "code/bank0.s:findTileInRoom,backwardsSearch,interactionCheckAdjacentTileIsSolid;object_code/ages/interactions/pushblockSynchronizer.s:interactionCodebd" + "\n");
        int Extend(int offset) => Operand("miscPuzzles_subid19@state2", offset);
        int Retract(int offset) => Operand("miscPuzzles_subid19@state4", offset);
        Table("objects/crown_button_bridge", "# first\tlast\tinterval\thole\tbridge\tdiamond\tsource\n" +
            $"{Extend(13):x2}\t{Retract(13):x2}\t{Extend(11)}\t{Extend(18):x2}\t{Extend(22):x2}\t{Retract(22):x2}\t" +
            "object_code/ages/interactions/miscPuzzles.s:miscPuzzles_subid19" + "\n");

        ReadWaterPushblocks();
        ReadBossPuzzles();
    }

    private void ReadWaterPushblocks()
    {
        var rows = new StringBuilder("# order\tgroup\troom\txor-mask\tsource\n");
        int Water(int offset) => Operand("interactionCode9e", offset);
        int order = 0;
        foreach (var (group, offset, line) in new[] { (1, 0x274, 423), (1, 0x27f, 427), (0, 0x28b, 432), (0, 0x296, 436) })
        {
            for (int i = 0; i < 3; i++)
            {
                // the last room falls through into the shared xor routine.
                int sourceLine = line + i + (order == 11 ? 1 : 0);
                rows.Append($"{order++}\t{group}\t{Water(offset) + i:x2}\t{Water(0x29f):x2}\twaterPushblock.s:@swapRoomLayouts:{sourceLine}\n");
            }
        }
        Table("objects/water_pushblock_rooms", rows.ToString());
        rows.Clear().Append("# name\tid\tsource\n");
        void Sound(string name, int offset) =>
            rows.Append($"{name}\t{Water(offset):x2}\t" + "waterPushblock.s:interactionCode9e" + "\n");
        Sound("SNDCTRL_STOPMUSIC", 0x80);
        Sound("SND_MOVEBLOCK", 0x85);
        Sound("SND_FLOODGATES", 0xbe);
        Sound("SNDCTRL_STOPSFX", 0x151);
        Sound("SND_SOLVEPUZZLE", 0x156);
        Table("objects/water_pushblock_sounds", rows.ToString());
    }

    private void ReadBossPuzzles()
    {
        int initial = _symbols["miscPuzzles_subid0f"], address = Word(initial + 1);
        var rows = new StringBuilder("# field\taddress\tvalue\tsource\n");
        // xor a clears the first two fields and dec a supplies the sentinels.
        void Field(string name, int value) =>
            rows.Append($"{name}\t{address++:x4}\t{value:x2}\tobject_code/ages/interactions/miscPuzzles.s:miscPuzzles_subid0f;include/wram.s:octogonBoss.{name}\n");
        Field("loadedExtraGfx", 0);
        Field("var03", 0);
        Field("direction", byte.MaxValue);
        Field("health", _rom[initial + 9]);
        Field("y", _rom[initial + 12]);
        Field("x", _rom[initial + 15]);
        Field("var30", byte.MaxValue);
        Table("objects/octogon_initial_state", rows.ToString());

        rows.Clear().Append("# profile\tindex\tvalue\tsource\n");
        void Profile(string key, string symbol, int length)
        {
            string label = symbol[symbol.IndexOf('@')..];
            for (int i = 0; i < length; i++)
                rows.Append($"{key}\t{i}\t{Operand(symbol, i):x2}\tobject_code/ages/interactions/smogBoss.s:{label}+{i:x2}\n");
        }
        Profile("tiles-0", "interactionCode33@phase0Tiles", 19);
        Profile("tiles-1", "interactionCode33@phase1Tiles", 19);
        Profile("tiles-2", "interactionCode33@phase2Tiles", 19);
        Profile("tiles-3", "interactionCode33@phase3Tiles", 43);
        Profile("counts", "interactionCode33@numEnemiesToSpawn", 4);
        Profile("spawns", "interactionCode33@smogEnemyData", 44);
        Profile("link-positions", "interactionCode33@linkPlacementPositions", 8);
        Table("objects/smog_controller", rows.ToString());
    }
}

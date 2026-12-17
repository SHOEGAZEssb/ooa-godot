using System;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadPatterns()
    {
        if (!_ages) return;
        const string events = "object_code/ages/interactions/dungeonEvents.s:";
        const string misc = "object_code/ages/interactions/miscPuzzles.s:";
        const string misc2 = "object_code/ages/interactions/miscellaneous2.s:";
        var rows = new StringBuilder("# id\tsubid\torder\ttile\tposition\tsource\n");
        void Tiles(int id, int subid, string label, string source)
        {
            int p = _symbols[label];
            int tile = _rom[p++];
            for (int i = 0; _rom[p] != 0xff && _rom[p] != 0; i++)
                rows.Append($"{id:x2}\t{subid:x2}\t{i}\t{tile:x2}\t{_rom[p++]:x2}\t{source}\n");
        }
        const string first = "interaction21_subid09@tileData";
        Tiles(0x21, 9, first, events + first);
        for (int phase = 0; phase < 2; phase++)
        for (int i = 0; i < 7; i++)
        {
            string label = (phase == 0 ? "@creation" : "@removal") + i;
            Tiles(0x23, phase * 128 + i, "interactionCode23" + label, "object_code/ages/interactions/extendableBridge.s:" + label);
        }
        const string change = "interactiondc_subid0E@state1";
        void Event(int index, int tile, int position) =>
            rows.Append($"dc\t0e\t{index}\t{Operand(change, tile):x2}\t{position:x2}\t{misc2}{change}\n");
        Event(0, 29, Operand(change, 27));
        Event(1, 35, Operand(change, 27) + 1);
        Event(2, 42, Operand(change, 40));
        Event(3, 48, Operand(change, 40) + 1);
        Table("objects/dungeon_event_tile_patterns", rows.ToString());

        // these lists use $ff between tile groups and $00 after the last group.
        void Groups(string label, Action<int, int[]> emit)
        {
            int p = _symbols[label];
            while (true)
            {
                int tile = _rom[p++], start = p;
                while (_rom[p] is not 0 and not 255) p++;
                emit(tile, Array.ConvertAll(_rom[start..p], x => (int)x));
                if (_rom[p++] == 0) return;
            }
        }
        string Hex(int[] positions) => string.Join(',', positions.Select(x => x.ToString("x2")));
        void Chest(int subid, string symbol, string path = misc)
        {
            int index = 0;
            Groups(symbol, (tile, positions) =>
            {
                foreach (int position in positions)
                    rows.Append($"{subid:x2}\t{index++}\t{position:x2}\t{tile:x2}\t{tile:x2}\t{path}{symbol}\n");
            });
        }
        rows.Clear().Append("# subid\torder\tposition\tminimum-tile\tmaximum-tile\tsource\n");
        const string check = "interaction21_subid13@next", locations = "interaction21_subid13@positionsToCheck";
        int minimum = Operand(check, 7), maximum = minimum + Operand(check, 9) - 1;
        for (int i = 0; Operand(locations, i) != 0; i++)
            rows.Append($"13\t{i}\t{Operand(locations, i):x2}\t{minimum:x2}\t{maximum:x2}\t{events}{locations}\n");
        Chest(0x14, "interaction21_subid14@tileData", events);
        Chest(0x15, "interaction21_subid15@tileData", events);
        Table("objects/crown_chest_patterns", rows.ToString());
        rows.Clear().Append("# subid\torder\tposition\tminimum-tile\tmaximum-tile\tsource\n");
        Chest(0x1a, "miscPuzzles_subid1a@wantedTiles");
        Table("objects/heros_cave_chest_pattern", rows.ToString());
        rows.Clear().Append("# subid\torder\tposition\tminimum-tile\tmaximum-tile\tsource\n");
        Chest(1, "miscPuzzles_subid01@diamondPositions");
        Chest(3, "miscPuzzles_subid03@wantedFloorTiles");
        Table("objects/mermaid_chest_patterns", rows.ToString());

        rows.Clear().Append("# order\tposition\tshow-tile\trestore-tile\tsource\n");
        int hint = _symbols["interaction21_subid16@state0"];
        for (int i = 0; i < 6; i++)
            rows.Append($"{i}\t{_rom[hint + 9 + i * 7]:x2}\t{_rom[hint + 11 + i * 7]:x2}\t{_rom[hint + 50]:x2}\t{events}interaction21_subid16\n");
        Table("objects/crown_pattern_hint", rows.ToString());

        rows.Clear().Append("# subid\tcolor\tpositions\tsource\n");
        int red = _rom[hint + 11];
        foreach (int subid in new[] { 0x0f, 0x10 })
            Groups($"interaction21_subid{subid:x2}@tileData", (tile, positions) =>
                rows.Append($"{subid:x2}\t{tile - red}\t{Hex(positions)}\t{events}interaction21_subid{subid:x2}\n"));
        Table("objects/skull_dungeon_patterns", rows.ToString());
        rows.Clear().Append("# kind\tcolor\tpositions\n");
        void Wing(string kind, string symbol, int firstColor)
        {
            string[] names = ["red", "yellow", "blue"];
            Groups(symbol, (tile, positions) => rows.Append($"{kind}\t{names[tile - firstColor]}\t{Hex(positions)}\n"));
        }
        Wing("floor-pattern-key", "subid01_tileData", red);
        Wing("colored-block-key", "interaction21_subid05@tileData", minimum);
        Table("objects/wing_dungeon_patterns", rows.ToString());

        rows.Clear().Append("# state\thalf\toffset\tvalue\tsource\n");
        const string floor = "loadD6ChangingFloorPatternToBigBuffer@changingFloorData";
        const int halfSize = 65;
        for (int state = 0; state < 2; state++)
        for (int half = 0; half < 2; half++)
        {
            int source = Pointer(_symbols[floor], state * 2 + half);
            string label = state == 1 ? "1" : half == 0 ? "0_bottomHalf" : "0_topHalf";
            for (int i = 0; i < halfSize; i++)
                rows.Append($"{state}\t{half}\t{i}\t{_rom[source + i]:x2}\tages.s:loadD6ChangingFloorPatternToBigBuffer@tiles{label}\n");
        }
        Table("objects/mermaid_changing_floor_patterns", rows.ToString());
        rows.Clear().Append("# subid\tposition\ty-step\tx-step\tbuffer-offset\tsource\n");
        int workers = _symbols["miscPuzzles_subid06@data"];
        for (int i = 0; i < 2; i++)
        {
            int p = workers + i * 4;
            rows.Append($"{i + 5:x2}\t{_rom[p]:x2}\t{_rom[p + 1]:x2}\t{_rom[p + 2]:x2}\t{_rom[p + 3]:x2}\t{misc}miscPuzzles_subid05/06@data\n");
        }
        Table("objects/mermaid_changing_floor_workers", rows.ToString());

        rows.Clear().Append("# subid\tinterval\tscript\tsource\n");
        for (int i = 0; i < 6; i++)
        {
            string script = $"@subid{i}Script";
            int p = _symbols["interactionCoded8" + script], start = p;
            while (_rom[p] != 0 || _rom[p + 1] != 0) p++;
            string data = Hex(Array.ConvertAll(_rom[start..(p + 2)], x => (int)x));
            rows.Append($"{i:x2}\t{Operand("interactionCoded8@counter2Vals", i):x2}\t{data}\tobject_code/ages/interactions/leverLavaFiller.s:{script}\n");
        }
        Table("objects/lever_lava_scripts", rows.ToString());

        rows.Clear().Append("# subid\tlinked\ttreasure-object\tsource\n");
        int contents = _symbols["interactiondc_subid15And16_setChestContents@chestContents"];
        for (int subid = 0x15; subid <= 0x16; subid++)
        for (int linked = 0; linked < 2; linked++)
        {
            int p = contents + ((subid - 0x15) ^ linked) * 2;
            string name = _symbols.Treasures[(ushort)BigWord(p)];
            rows.Append($"{subid:x2}\t{linked}\t{name}\t{misc2}interactiondc_subid{subid:x2}\n");
        }
        Table("objects/chest_contents_overrides", rows.ToString());

        rows.Clear().Append("# group\troom\tposition\tstate-mask\trequired-global-flag\trequired-global-state\tsource\n");
        int spinner = _symbols["roomSpecificCode1"];
        for (int i = 0; i < 2; i++)
        {
            int p = _symbols["roomSpecificCodeGroup4Table"] + i * 2;
            int routine = _symbols[i == 0 ? "roomSpecificCode1" : "roomSpecificCode2"];
            rows.Append($"4\t{_rom[p]:x2}\t{_rom[spinner + 15]:x2}\t{_rom[spinner + 19]:x2}\t{_rom[routine + 1]:x2}\t{(_rom[routine + 5] == 0xc8 ? 1 : 0)}\tcode/ages/roomSpecificCode.s:roomSpecificCode{_rom[p + 1]}\n");
        }
        Table("objects/dungeon_spinners", rows.ToString());

        void Wall(string name, string symbol, string path, bool collision)
        {
            int p = _symbols[symbol];
            string final = collision ? _rom[p + 48].ToString("x2") : "-";
            Table("objects/" + name + "_wall_retraction", "# initial-wait\tsecond-wait\tshake\tinterval\trectangle\tsteps\tfinal-collision\tsource\n" +
                $"{Operand("func_701d@func_702f", 26):x2}\t{Operand("func_701d@cbb3_00", 5):x2}\t{_rom[p + 1]:x2}\t{_rom[p + 10]:x2}\t{Word(p + 20):x4}\t{_rom[p + 42]:x2}\t{final}\t{path}\n");
        }
        Wall("mermaid", "func_701d@cbb3_01", "code/ages/cutscenes/miscCutscenes.s:func_701d/func_70f7", true);
        Wall("ancient_tomb", "wallRetraction_dungeon8@cbb3_01", "code/ages/cutscenes/miscCutscenes.s:wallRetraction_dungeon8->func_701d@func_702f/func_70f7/func_7098", false);

        int room = _symbols["group2Map9fObjectData"];
        int warp = _symbols["warpToMoblinKeepUnderground@warpDestVars"];
        int stage = _symbols["interactiondc_subid0B@state3"];
        var tiles = Bytes("interactiondc_subid0B@listOfTilesToBreak", 28);
        Table("objects/collapsing_floor", "# group\troom\torder\ty\tx\tradius\twait\tinterval\ttile\tclink\trumble\ttiles\tdest-group\tdest-room\tdest-transition\tdest-position\n" +
            $"2\t9f\t0\t{_rom[room + 3]:x2}\t{_rom[room + 4]:x2}\t{Operand("interactiondc_subid0B@state0", 4):x2}\t{Operand("interactiondc_subid0B@state2", 5)}\t{_rom[stage + 5]}\t{_rom[stage + 20]:x2}\t" +
            $"{Operand("interactiondc_subid0B@state1", 14)}\t{Operand("breakCrackedFloor", 6)}\t{Hex(Array.ConvertAll(tiles, x => (int)x))}\t{_rom[warp] & 7}\t{_rom[warp + 1]:x2}\t{_rom[warp + 2]:x2}\t{_rom[warp + 3]:x2}\n");
    }
}

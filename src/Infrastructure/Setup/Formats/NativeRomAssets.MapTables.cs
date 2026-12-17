using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private const int MapBuffer = 0xd000;
    private const string MenuCode = "code/bank2.s:";
    private int RelativePointer(string label, int index)
    {
        int p = _symbols[label] + index;
        return p + _rom[p];
    }

    private string HexFields(int start, int count) =>
        string.Join('\t', _rom.AsSpan(start, count).ToArray().Select(value => value.ToString("x2")));

    private void ReadMapTables()
    {
        var geometry = new StringBuilder("# group\twidth\theight\tstart-x\tstart-y\tpopup-shift-x\tpopup-shift-y\tsource\n");
        var cells = new StringBuilder("# group\troom\ttext\tpopup\tsource\n");
        var warps = new StringBuilder("# group\troom\tpopup\n");
        var trees = new StringBuilder("# era`tindex`troom`tposition`tpopup`tsource\n");
        var rules = new StringBuilder("# scope\tgroup\troom\tmask\tselector\tsource\n");
        for (int group = 0; group < 2; group++)
        {
            bool subrosia = !_ages && group != 0;
            // the standard map starts one tile inside its frame, the smaller map is centered.
            int width = _ages ? 14 : subrosia ? 11 : 16;
            int height = _ages ? 14 : subrosia ? 8 : 16;
            int x = _ages ? 3 : subrosia ? 4 : 2;
            int y = _ages ? 2 : subrosia ? 5 : 1;
            string area = subrosia ? "SUBROSIA" : "OVERWORLD";
            geometry.Append($"{group}\t{width}\t{height}\t{x}\t{y}\t{(subrosia ? 5 : 8)}\t{(subrosia ? 4 : 8)}\tconstants/common/other.s:{area}\n");
            string prefix = group == 0 ? "present" : "past";
            string text = prefix + "MapTextIndices";
            var popups = new Dictionary<int, int>();
            for (int p = _symbols[prefix + "MinimapPopups"]; _rom[p] != byte.MaxValue; p += 2)
                popups.TryAdd(_rom[p], _rom[p + 1]);
            for (int i = 0; i < width * height; i++)
            {
                int room = i / width * 16 + i % width;
                cells.Append($"{group}\t{room:x2}\t{_rom[_symbols[text] + i]:x2}\t{popups.GetValueOrDefault(room):x2}\tdata/{_game}/mapTextAndPopups.s:{text}\n");
            }
            if (subrosia) continue;
            string label = _ages ? prefix + "TreeWarps" : "treeWarps";
            int records = _ages && group == 0 ? 9 : 8;
            bool terminated = false;
            for (int i = 0; i < records; i++)
            {
                int p = _symbols[label] + i * 3;
                trees.Append($"{group}\t{i}\t{HexFields(p, 3)}\tdata/{_game}/treeWarps.s:{label}+{i}\n");
                terminated |= _rom[p] == 0;
                if (!terminated) warps.Append($"{group}\t{_rom[p]:x2}\t{_rom[p + 2]:x2}\n");
            }
            string handler = "mapMenu_state0@" + (_ages ? prefix : "overworld");
            int code = _symbols[handler] + (group == 0 ? 8 : 0);
            string scope = group == 0 ? "present" : "both";
            int mask = _rom[code + 3] == 7 ? 0x80 : 1;
            rules.Append($"{scope}\t{group}\t{_rom[code + 1]:x2}\t{mask:x2}\t{_rom[code + 5]}\t{MenuCode}{handler}\n");
        }
        Table("map/geometry", geometry.ToString());
        Table("map/cells", cells.ToString());
        Table("map/tree_warps", warps.ToString());
        Table("metadata/gale_tree_warps", trees.ToString());
        Table("map/room_flag_substitutions", rules.ToString());

        var rows = new StringBuilder("# dungeon\tgroup\troom\tfallback-text\n");
        for (int id = 0; id < (_ages ? 16 : 10); id++)
        {
            int p = _symbols["mapMenu_dungeonEntranceText"] + 2 * id;
            int packed = _rom[p + 1];
            rows.Append($"{id}\t{((packed & 128) != 0 ? 4 : 5)}\t{_rom[p]:x2}\t{packed & 127:x2}\n");
        }
        Table("map/dungeon_entrances", rows.ToString());
        rows.Clear().Append("# selector\torder\theight\twidth\tdestination\tsource-offset\tsource\n");
        const string changes = "mapMenu_tileSubstitutionTable";
        for (int id = 0; id < (_ages ? 7 : 8); id++)
        {
            int order = 0;
            for (int p = RelativePointer(changes, id); _rom[p] != 0; p += 5)
                rows.Append($"{id}\t{order++}\t{_rom[p] >> 4}\t{_rom[p] & 15}\t{Word(p + 1) - MapBuffer:x3}\t{Word(p + 3) - MapBuffer:x3}\t{MenuCode}{changes}@subst{id}\n");
        }
        Table("map/substitutions", rows.ToString());

        rows.Clear().Append("# index`tlabel`talias-of`tsprite-count`tleft-y`tleft-x`tleft-tile`tleft-attributes`tright-y`tright-x`tright-tile`tright-attributes`tsource\n");
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 0; i < 26; i++)
        {
            int p = RelativePointer("mapIconOamTable", i);
            int count = _rom[p];
            string name = $"@mapIcon{i:X2}";
            string fields = count == 0 ? string.Join('\t', Enumerable.Repeat("00", 8)) : HexFields(p + 1, 8);
            string key = $"{count}\t{fields}";
            string alias = names.TryAdd(key, name) ? "" : names[key];
            rows.Append($"{i}\t{name}\t{alias}\t{key}\t{MenuCode}mapIconOamTable{name}\n");
        }
        Table("menu/map_icons", rows.ToString());
        rows.Clear().Append("# dungeon`toffset`tsource-label`tsource\n");
        const string floors = "dungeonMapFloorListStartPositions";
        for (int i = 0; i < (_ages ? 14 : 12); i++)
            rows.Append($"{i}\t{_rom[_symbols[floors] + i]:x2}\t{floors}\t{MenuCode}{floors}+{i:x2}\n");
        Table("menu/dungeon_floor_list", rows.ToString());

        names.Clear();
        rows.Clear().Append("# dungeon`tgfx-header`tgraphic`tasset`talias-of`tsource\n");
        const int firstBlurb = 0x10;
        for (int i = 0; i < (_ages ? 16 : 12); i++)
        {
            int command = Pointer(_symbols["gfxHeaderTable"], firstBlurb + i);
            int address = Address(_rom[command] & 0x3f, BigWord(command + 1));
            const string prefix = "gfx_blurb_";
            string name = _symbols.Addresses.Single(pair => pair.Value == address &&
                pair.Key.StartsWith(prefix, StringComparison.Ordinal)).Key[prefix.Length..];
            string label = $"GFXH_DUNGEON_{i:X}_BLURB";
            string alias = names.TryAdd(name, label) ? "" : names[name];
            rows.Append($"{i}\t{label}\tgfx_blurb_{name}\t{name}\t{alias}\tdata/{_game}/gfxHeaders.s:{label}/gfx_blurb_{name}\n");
        }
        Table("menu/dungeon_blurbs", rows.ToString());
    }
}

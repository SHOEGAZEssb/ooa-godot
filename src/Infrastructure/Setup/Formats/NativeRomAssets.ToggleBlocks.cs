using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadToggleBlocks()
    {
        const string cutscene = "code/ages/cutscenes2.s:", headers = "data/ages/uncmpGfxHeaders.s:";
        string Graphic(string label, string separator)
        {
            int p = _symbols[label];
            int destination = (BigWord(p + 3) - 0x8800) / 16;
            int tile = (Address(_rom[p], BigWord(p + 1)) - _symbols["gfx_animations_2"]) / 16;
            return string.Join(separator, destination, _rom[p + 5] + 1, tile);
        }
        var rows = new StringBuilder("# dungeon\tstate\toriginal\treplacement\tdestination-tile\ttile-count\tsource-tile\tsource\n");
        int mask = Word(_symbols["dungeonsUsingToggleBlocks"]);
        for (int state = 0; state < 2; state++)
        {
            string label = $"replaceToggleBlocks@state{2 - state}", header = state == 0 ? "uncmpGfxHeader3d" : "uncmpGfxHeader3f";
            string source = $"code/ages/tileSubstitutions.s:{label};data/ages/dungeonsUsingToggleBlocks.s;{headers}{header}";
            for (int dungeon = 0; dungeon < 16; dungeon++)
            {
                if ((mask & 1 << dungeon) == 0) continue;
                for (int p = _symbols[label]; _rom[p] != 0; p += 2)
                    rows.Append($"{dungeon}\t{state}\t{_rom[p + 1]:x2}\t{_rom[p]:x2}\t{Graphic(header, "\t")}\t{source}\n");
            }
        }
        Table("metadata/dungeon_toggle_tiles", rows.ToString());
        rows.Clear().Append("# name\tvalues\tsource\n");
        rows.Append($"delay\t{_rom[_symbols["cutscene02@state0"] + 23]}\t{cutscene}@state0\n");
        rows.Append($"intermediate-graphics\t{Graphic("uncmpGfxHeader3e", ",")}\t{headers}uncmpGfxHeader3e\n");
        int changes = _symbols["cutscene02@data_7d63"];
        for (int i = 0; i < 4; i++)
            rows.Append($"tile-{_rom[changes + 2 * (i ^ 2)]:x2}\t{_rom[changes + 2 * i]},{_rom[changes + 2 * i + 1]}\t{cutscene}@data_7d63\n");
        Table("metadata/dungeon_toggle_cutscene", rows.ToString());
    }
}

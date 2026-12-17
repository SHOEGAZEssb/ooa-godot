using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadEntryPolicies()
    {
        const string label = "loadDeathRespawnBufferPreset@respawnBuffers";
        int start = _symbols[label], init = _symbols["initializeGame"];
        var presets = new StringBuilder("# index\tmask\tvalues\tsource\n");
        for (int i = 0, p = start; i < 4; i++, p += 8)
            presets.Append($"{i}\t{_rom[p]:x2}\t{HexFields(p + 1, 7).Replace('\t', ',')}\tcode/bank1.s:{label}\n");
        Table("metadata/death_respawn_presets", presets.ToString());
        var repairs = new StringBuilder("# source_group\tsource_room\tminimum_x\twrite_mask\tgroup\troom\tmodifier\tfacing\ty\tx\tcompanion_id\tsource\n");
        int preset = _rom[init + 55];
        foreach (int offset in new[] { 32, 40 })
        {
            int room = Word(init + offset), minimum = offset == 32 ? 0 : _rom[init + 51];
            repairs.Append($"{room >> 8:x2}\t{room & 255:x2}\t{minimum:x2}\t{HexFields(start + preset * 8, 8)}\tcode/bank1.s:initializeGame/@respawnBuffers[{preset:x2}]\n");
        }
        Table("metadata/death_respawn_initialization", repairs.ToString());
        var checkpoints = new StringBuilder("# group\troom\n");
        if (_ages)
        {
            var effects = new StringBuilder("# group`troom`tcode`tsource\n");
            for (int group = 0; group < 6; group++)
            for (int p = Pointer(_symbols["roomSpecificCodeGroupTable"], group); _rom[p] != 0; p += 2)
            {
                int code = _rom[p + 1];
                if (code == 6) checkpoints.Append($"{group}\t{_rom[p]:x2}\n");
                if (code is 4 or 5 or >= 8 and <= 12)
                    effects.Append($"{group}\t{HexFields(p, 2)}\tcode/ages/roomSpecificCode.s:roomSpecificCode{code:X}\n");
            }
            Table("metadata/room_entry_effects", effects.ToString());
        }
        Table("metadata/continuous_death_respawn_rooms", checkpoints.ToString());

        int heart = _symbols["updateStatusBar_body@updateHeartDisplay"];
        int key = _rom[heart + 15];
        string money;
        if (_ages)
            money = $"{_symbols["wNumRupees"] & 255:x2}\t-\t-\t{BitMask(heart + 24):x2}\t{BitMask(heart + 20):x2}\t00\t{key + 1:x2}\t-\t-\t-";
        else
        {
            int graphics = _symbols["loadCommonGraphics_body"];
            money = $"{_rom[graphics + 19]:x2}\t{_rom[graphics + 31]:x2}\t{Word(graphics + 49):x4}\t{BitMask(graphics + 21):x2}\t00\t{BitMask(graphics + 25):x2}\t{key:x2}\t{key:x2}\thud/gfx_key.bin\thud/gfx_ore_chunk.bin";
        }
        Table("hud/currency", "# rupee-selector`tore-selector`tselector-address`tdungeon-mask`tno-key-mask`tore-mask`tkey-tile`treplacement-tile`tkey-graphics`tore-graphics`tsource\n" +
            money + "\tcode/bank2.s:loadCommonGraphics_body;updateStatusBar_body@updateHeartDisplay\n");
        ReadTransitionPalettes();
    }

    private void ReadTransitionPalettes()
    {
        string source = $"data/{_game}/paletteTransitions.s";
        var rows = new StringBuilder("# group\troom\tdirection\tstate-modifier\tdisabled-flag\tsource-rgb5\tdestination-rgb5\tsource\n");
        var suppressed = new HashSet<int>();
        string flag = "-";
        if (_ages)
        {
            int city = _symbols["checkSymmetryCityPaletteTransition"];
            flag = _rom[city + 7].ToString("x2");
            for (int i = 0; i < 4; i++) suppressed.Add(_rom[city + 17 + 4 * i]);
        }
        foreach (var block in _symbols.Files[source])
        {
            int group = block.Label[^1] - '0', p = _symbols[block.Label];
            foreach (int line in block.Lines)
            {
                int room = _rom[p + (_ages ? 1 : 0)], direction = _rom[p + (_ages ? 0 : 1)];
                string disabled = group == 0 && suppressed.Contains(room) ? flag : "-";
                for (int season = _ages ? -1 : 0; season < (_ages ? 0 : 4); season++)
                {
                    int PaletteAt(int column) => _ages ? Word(p + 2 + column * 2) :
                        Word(_symbols["paletteTransitionSeasonData"] + 2 * (_rom[p + 2 + column] * 4 + season));
                    string suffix = _ages ? "" : "/season" + season;
                    rows.Append($"{group}\t{room:x2}\t{direction}\t{season}\t{disabled}\t{Colors(PaletteAt(0))}\t{Colors(PaletteAt(1))}\t{source}:{block.Label}/{line}{suffix}\n");
                }
                p += _ages ? 6 : 4;
            }
        }
        Table("metadata/screen_transition_palettes", rows.ToString());

        string Colors(int p)
        {
            Span<byte> values = stackalloc byte[24 * 3];
            ReadColors(p, values);
            return Convert.ToHexString(values);
        }
    }
}

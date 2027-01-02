using System;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadColors(int address, Span<byte> output, bool reverse = false)
    {
        const int channels = 3, bits = 5, mask = (1 << bits) - 1;
        int source = Address(_ages ? 0x17 : 0x16, address);
        for (int color = 0; color < output.Length / channels; color++)
        {
            int rgb = Word(source + (reverse ? color ^ 3 : color) * sizeof(ushort));
            for (int component = 0; component < channels; component++)
                output[color * channels + component] = (byte)((rgb >> (component * bits)) & mask);
        }
    }

    private byte[] Colors(int address, int count = 1, bool reverse = false)
    {
        var colors = new byte[count * PaletteBytes];
        ReadColors(address, colors, reverse);
        return colors;
    }

    private void ReadPalettes(NativeAssetIndex index)
    {
        void Pair(int id, string path, bool sprites = true)
        {
            var colors = Palette(id, world: false);
            Add(path + "_bg.bin", colors.Background);
            if (sprites) Add(path + "_sprites.bin", colors.Sprites);
        }
        Pair(0x01, "intro/palette_capcom", !_ages);
        Pair(0x03, "menu/palette_title");
        Pair(0x05, "menu/palette_file");
        Pair(0x06, "menu/palette_file_erase", !_ages);
        Pair(0x91, "intro/palette_temple");
        Pair(0x92, "intro/palette_closeup");
        Pair(0x93, "intro/palette_castle");
        Pair(0x94, "intro/palette_tree");
        var shock = Palette(0x0c, world: false);
        Add("metadata/electric_shock_bg_palette.bin", shock.Background);
        Add("metadata/electric_shock_obj_palette.bin", shock.Sprites);
        Add("metadata/commonBgPalette0.bin", Colors(_ages ? 0x48e0 : 0x4830));
        Add("inventory/palette_bg.bin", Palette(0x0a, world: false).Background);
        Add("inventory/palette_sprites.bin", Colors(_ages ? 0x48f0 : 0x4840, 6));
        if (!_ages)
        {
            Pair(0x90, "intro/palette_riding");
            Pair(0x96, "intro/palette_bobbing");
            byte[] textbox = new byte[3 * PaletteBytes];
            for (int slot = 0; slot < 3; slot++)
                Palette(slot == 1 ? 0x0d : 0x0e, world: false).Background.AsSpan(PaletteBytes, PaletteBytes)
                    .CopyTo(textbox.AsSpan(slot * PaletteBytes));
            Add("metadata/textboxBgPalette1.bin", textbox);
            Add("preview/din_bg_palette.bin", Colors(0x4470, 8, reverse: true));
            Add("preview/din_sprite_palette.bin", Colors(0x44b0, 7));
            Add("preview/palette_title_bg.bin", Palette(3, world: false).Background);
            Add("npcs/fountain-palette.bin", Colors(0x5c78));
            // enemyCode7c loads PALH_SEASONS_84 into OBJ palette 6.
            Add("objects/digdogger_palette.bin", Colors(0x48a8));
            // enemyCode7d loads PALH_SEASONS_85 into OBJ palette 6.
            Add("objects/manhandla_palette.bin", Colors(0x48b0));
            Add("objects/medusa_head_palette.bin", Colors(0x48c0)); // PALH_SEASONS_88, OBJ6
            Add("objects/link_stone_palette.bin", Colors(0x4888)); // PALH_SPR_LINK_STONE, OBJ7
            // PALH_ac replaces OBJ palettes 6 and 7 for the Room of Rites.
            Add("objects/rites_palette6.bin", Colors(0x5e30));
            Add("objects/rites_palette7.bin", Colors(0x5e38));
            Add("objects/king_moblin_palette.bin", Colors(0x48e0));
            Add("npcs/maku-seed-palette.bin", Colors(0x5e48));
            Add("opening/hud_palette.bin", Colors(0x4830));
            foreach (int address in new[] { 0x44e8, 0x49b0, 0x49e0, 0x4a10, 0x4a40 })
                Add($"opening/palette-{address:x4}.bin", Colors(address, 6));
            foreach (int id in new[] { 0x11, 0x12, 0x13, 0x3b, 0x5f, 0x97, 0x98, 0x99, 0x9a })
            {
                string name = index.Headers[$"PALH_{id:x2}"];
                const int winterCastle = 0x3b;
                var colors = Palette(id, underlay: id is 0x99 or 0x9a ? winterCastle : null);
                Add($"opening/{name}-bg.bin", colors.Background);
                Add($"opening/{name}-spr.bin", colors.Sprites);
            }
            return;
        }
        Pair(0x9b, "intro/palette_face");
        var horse = Palette(0x90);
        Add("intro/palette_horse_bg.bin", horse.Background);
        Add("intro/palette_horse_front_bg.bin", Palette(0x96).Background);
        Add("intro/palette_horse_sprites_0.bin", horse.Sprites);
        for (int step = 1; step <= 3; step++)
        {
            var lighter = (byte[])horse.Sprites.Clone();
            ReadColors(0x41a0 + step * 16, lighter.AsSpan(6 * PaletteBytes));
            Add($"intro/palette_horse_sprites_{step}.bin", lighter);
        }
        Add("menu/secret_list_bg.bin", Colors(0x58c8, 4));
        Add("menu/secret_list_obj.bin", Colors(0x4138, 8));
        Add("metadata/textboxBgPalette1.bin", Colors(0x4920, 3));
        Add("metadata/impa_possessed_palette.bin", Colors(0x44e0));
        Add("metadata/impa_stone_palette.bin", Colors(0x4428));
        Add("metadata/nayru_possessed_palette.bin", Colors(0x44d8));
        Add("metadata/octogon_palette.bin", Colors(0x4960));
        Add("metadata/time_warp_palettes.bin", Colors(0x5928, 2));
        // the partial Maku Tree headers leave background slots 6-7 intact.
        byte[] phases = new byte[4 * 6 * PaletteBytes];
        int phase = 0;
        foreach (int address in new[] { 0x4530, 0x4550, 0x4500, 0x4570 })
        {
            var frame = phases.AsSpan(phase++ * 6 * PaletteBytes, 6 * PaletteBytes);
            ReadColors(address, frame[..(4 * PaletteBytes)]);
            ReadColors(0x4520, frame[(4 * PaletteBytes)..]);
        }
        Add("metadata/maku_tree_disappear_palettes.bin", phases);
        Add("cutscenes/black_tower_bg_palette.bin", Colors(0x57e0, 7));
        Add("cutscenes/black_tower_seed_palette.bin", Colors(0x4178));
        Add("cutscenes/black_tower_sprite_palette.bin", Palette(0xc3).Sprites);
        Add("cutscenes/bomb_upgrade_fairy_gold_palette.bin", Colors(0x46a8));
        Add("cutscenes/maku_seed_palette.bin", Colors(0x4178));
        Add("cutscenes/nayru_intro_dark_bg_palette.bin", Colors(0x44a8, 6));
        Add("cutscenes/nayru_possessed_sprite_palette.bin", Colors(0x44d8));
        Add("cutscenes/nayru_singing_bg_palette.bin", Palette(0x95).Background);
        Add("cutscenes/nayru_singing_sprite_palette.bin", Colors(0x4470, 7));
        Add("cutscenes/nayru_stone_sprite_palette.bin", Colors(0x44e8));
        Add("cutscenes/veran_face_palettes.bin", Colors(0x4978, 2));
        Add("enemies/ramrock_palette_83.bin", Colors(0x4968));
        Add("enemies/ramrock_palette_84.bin", Colors(0x4970));
        Add("objects/color_changing_gel_palette.bin", Colors(0x4940));
        Add("objects/colored_cube_palettes.bin", Colors(0x5908, 2));
        Add("objects/dungeon_head_thwomp_palette.bin", Colors(0x4958));
        Add("objects/dungeon_subterror_palette.bin", Colors(0x4950));
        Add("objects/fountain_normal_palette.bin", Colors(0x5940));
        Add("objects/fountain_ruined_palette.bin", Colors(0x5948));
        Add("objects/ganon_background_palette_7.bin", Colors(0x5390));
        Add("objects/ganon_reverse_palettes.bin", Colors(0x5390, 8));
        Add("objects/ganon_sprite_palette_6.bin", Colors(0x4988));
        Add("objects/harmless_beetle_palette.bin", Colors(0x4948));
        Add("objects/king_moblin_palette.bin", Colors(0x4990));
        Add("objects/link_mimic_palette.bin", Colors(0x4998));
        Add("objects/maku_sprout_statue_palette.bin", Colors(0x44f0));
        Add("objects/maku_statue_present_palette.bin", Colors(0x44f8));
        Add("objects/palace_possession_palette.bin", Colors(0x44d8));
        Add("objects/ritual_palette_ac.bin", Colors(0x58f0, 2));
        Add("objects/ritual_palette_af.bin", Colors(0x5900));
        Add("objects/room5bf_block_palette.bin", Colors(0x5878));
        Add("objects/stone_panel_palette.bin", Colors(0x5918));
        Add("objects/veran_final_palettes.bin", Colors(0x4978, 2));
        Add("objects/veran_spider_palette.bin", Colors(0x4978));
    }
}

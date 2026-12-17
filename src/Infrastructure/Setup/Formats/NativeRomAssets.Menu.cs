using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadMenuTables(NativeAssetIndex index)
    {
        foreach (var layouts in NativeSymbols.MenuLayouts.Where(item => item.Ages is null || item.Ages == _ages)
            .GroupBy(item => item.Table))
        {
            string table = layouts.Key;
            string header = "# layout\tpart\ty\tx\ttile\tattributes\tsource-label\talias-of\tsource\n";
            if (table == "map" || table == "file" && _ages) header = header.Replace("\t", "`t");
            var oam = new StringBuilder(header);
            string source = table == "title" ? "code/bank3Cutscenes.s:" : MenuCode;
            foreach (var layout in layouts)
            {
                string symbol = layout.Symbol;
                int data = _symbols[symbol];
                for (int part = 0; part < _rom[data]; part++)
                {
                    int offset = 1 + part * 4;
                    string suffix = table is "title" or "file" ? "" : $"+{offset:x2}";
                    oam.Append($"{layout.Layout}\t{part}\t{HexFields(data + offset, 4)}\t{symbol}\t\t{source}{symbol}{suffix}\n");
                }
            }
            Table($"menu/{table}_oam", oam.ToString());
        }

        var rows = new StringBuilder("# index\tx\n");
        for (int i = 0; i < 4; i++)
            rows.Append($"{i}\t{_rom[_symbols["drawSecretInputCursors@lowerOptionsOffsets"] + i]}\n");
        Table("menu/secret_lower_offsets", rows.ToString());
        if (_ages)
        {
            rows.Clear().Append("# state`tscroll-y`tsource\n");
            const int registerStride = 12;
            foreach (int state in new[] { 0x02, 0x04, 0x09, 0x13 })
                rows.Append($"{state:x2}\t{_rom[_symbols["gfxRegisterStates"] + state * registerStride + 1]:x2}\tcode/bank0.s:gfxRegisterStates+{state:x2}\n");
            Table("menu/dialogue_screen_registers", rows.ToString());
            rows.Clear().Append("# linked\tindex\tname-mode\tflag\tsecret-index\tsource\n");
            for (int linked = 0; linked < 2; linked++)
            {
                string label = "secretListMenu_getSecretData@" + (linked == 0 ? "unlinked" : "linked");
                int ordinal = 0;
                for (int p = _symbols[label]; _rom[p] != 0; p += 3)
                    rows.Append($"{linked}\t{ordinal++}\t{HexFields(p, 3)}\t{MenuCode}{label}\n");
            }
            Table("menu/secret_list_entries", rows.ToString());
            rows.Clear().Append("# index\ttext-base64\tsource\n");
            for (int i = 1; i <= 0x19; i++)
            {
                string label = $"secretTextTable@text{i:x}";
                int start = _symbols[label], end = Array.IndexOf(_rom, (byte)0, start);
                rows.Append($"{i:x2}\t{Convert.ToBase64String(_rom, start, end - start)}\t{MenuCode}{label}\n");
            }
            Table("menu/secret_list_names", rows.ToString());
        }

        foreach (var (table, label, count) in new[] {
            ("inventory_item_slots", "inventorySubscreen0_drawStoredItems@itemPositions", 16),
            ("inventory_essence_tiles", "itemSubmenu2EssencePositions", 8) })
        {
            rows.Clear().Append("# index\ttilemap-offset\tsource-label\tsource\n");
            for (int i = 0; i < count; i++)
                rows.Append($"{i}\t{Word(_symbols[label] + i * 2) - MapBuffer:x3}\t{label}\t{MenuCode}{label}+{i * 2:x2}\n");
            Table($"menu/{table}", rows.ToString());
        }
        foreach (var (table, label, count, width, header) in new[] {
            ("inventory_secondary_cursors", "inventorySubmenu1_drawCursor@data", 21, 1, "index\tpacked"),
            ("inventory_essence_cursors", "inventorySubmenu2_drawCursor@offsets", 11, 2, "index\traw-y\traw-x"),
            ("ring_box_oam_offsets", "ringMenu_getSpriteOffsetForRingBoxPosition@offsets", 5, 1, "slot\tx-offset") })
        {
            rows.Clear().Append($"# {header}\tsource-label\tsource\n");
            for (int i = 0; i < count; i++)
                rows.Append($"{i}\t{HexFields(_symbols[label] + i * width, width)}\t{label}\t{MenuCode}{label}+{i * width:x2}\n");
            Table($"menu/{table}", rows.ToString());
        }
        rows.Clear().Append("# option-count\tindex\tmax-width\tx-nibble\tsource-label\tsource\n");
        for (int options = 2; options <= 5; options++)
        {
            int width = _rom[_symbols["inventoryMenuState2@itemSubmenuWidths"] + options - 2];
            int pos = Pointer(_symbols["table_5ae5"], options - 2);
            string label = $"table_5ae5@data{options}";
            for (int i = 0; i < options; i++)
                rows.Append($"{options}\t{i}\t{width:x2}\t{_rom[pos + i]:x2}\t{label}\t{MenuCode}{label}+{i:x2}\n");
        }
        Table("menu/inventory_item_submenu_layout", rows.ToString());
        rows.Clear().Append("# seed-type\ty-offset\tx-offset\ttile\tattributes\tsource-label\tsource\n");
        for (int i = 0; i < 5; i++)
        {
            string label = $"seedAndHarpSpriteTable@sprite{i}";
            rows.Append($"{i}\t{HexFields(RelativePointer("seedAndHarpSpriteTable", i) + 1, 4)}\t{label}\t{MenuCode}{label}\n");
        }
        Table("menu/inventory_seed_submenu_oam", rows.ToString());
        rows.Clear().Append("# index\ttreasure\ttreasure-id\tposition\tslot\tsource-label\tsource\n");
        const string passive = "subscreen1TreasureData";
        for (int i = 0; i < (_ages ? 32 : 27); i++)
        {
            int at = _symbols[passive] + i * 3;
            rows.Append($"{i}\t${_rom[at]:x2}\t{HexFields(at, 2)}\t{_rom[at + 2]}\t{passive}\t{MenuCode}{passive}+{3 * i:x2}\n");
        }
        Table("menu/inventory_passive_treasures", rows.ToString());
        rows.Clear().Append("# index\tsprite-0\tflags-0\tsprite-1\tflags-1\tsprite-2\tflags-2\tsprite-3\tflags-3\tsource\n");
        const string blurbs = "itemSubmenu2BlurbDisplayData";
        for (int i = 0; i < (_ages ? 2 : 4); i++)
        {
            int at = _symbols[blurbs] + i * 10;
            rows.Append($"{i}\t{HexFields(at, 4)}\t{HexFields(at + 5, 4)}\t{MenuCode}{blurbs}+{i * 10:x2}\n");
        }
        Table("menu/inventory_blurbs", rows.ToString());
        rows.Clear().Append("# index\ttext-low\tsource\n");
        const string essence = "itemSubmenu2TextIndices";
        for (int i = 0; i < 11; i++)
            rows.Append($"{i}\t{_rom[_symbols[essence] + i]:x2}\t{MenuCode}{essence}+{i:x2}\n");
        Table("menu/inventory_essence_texts", rows.ToString());
        ReadInventoryGraphics(index);
        ReadInventoryText();
    }

    private void ReadInventoryText()
    {
        string Text(int id) => _ages ? Regex.Replace(RawDialogue(id), @"\\pos\(\d\)", "") : Dialogue(id);
        var rows = new StringBuilder("# kind\tindex\tname-text-id\tdescription-text-id\tmessage-base64\n");
        for (int item = 0; item < (_ages ? 0x67 : 0x5a); item++)
        {
            int id = 0x0900 + item;
            rows.Append($"item\t{item:x2}\t{id:x4}\tffff\t{Base64(Text(id))}\n");
        }
        for (int ring = 0; ring < 64; ring++)
        {
            int name = 0x3040 + ring, description = 0x3080 + ring;
            string body = Text(name) + "\n" + Text(description);
            rows.Append($"ring\t{ring:x2}\t{name:x4}\t{description:x4}\t{Base64(body)}\n");
        }
        Table("metadata/inventory_text", rows.ToString());
    }

    private void ReadInventoryGraphics(NativeAssetIndex index)
    {
        var rows = new StringBuilder("# index\tbank\ttile\tasset\tinterleaved\tinverted\tsource\n");
        const int inventoryHeader = 8, sheetCount = 16;
        int command = Pointer(_symbols["gfxHeaderTable"], inventoryHeader);
        for (int i = 0; i < sheetCount; i++, command += GraphicsCommandBytes)
        {
            int address = Address(_rom[command] & 0x3f, BigWord(command + 1));
            int target = BigWord(command + 3);
            string path;
            if (i == 0 && _ages) path = "inventory/gfx_inventory_hud_1.png";
            else
            {
                var asset = index.Graphics.First(g => g.Address == address && g.Path.StartsWith(_game + "/", StringComparison.Ordinal)
                    && (g.Path.Contains("/inventory/") || g.Path.Contains("/gfx/spr_item_icons_")));
                path = asset.Path[(_game.Length + 1)..];
            }
            bool sprite = path.Contains("/spr_", StringComparison.Ordinal);
            int interleaved = sprite || path.EndsWith("gfx_rings.png", StringComparison.Ordinal) ? 1 : 0;
            rows.Append($"{i}\t{target & 1}\t{((target & 0xfff0) - 0x8000) >> 4:x2}\t{path}\t{interleaved}\t{(sprite ? 1 : 0)}\tdata/{_game}/gfxHeaders.s:GFXH_INVENTORY_SCREEN+{i:x2}\n");
        }
        Table("menu/inventory_graphics", rows.ToString());
        rows.Clear().Append("# palette\tshade\tred\tgreen\tblue\tsource\n");
        byte[] palette = Palette(0x0a, world: false).Sprites;
        for (int slot = 0; slot < (_ages ? 6 : 8); slot++)
        {
            if (slot == 6) continue;
            string label = slot == 7 ? "paletteData5e48" : "standardSpritePaletteData";
            for (int shade = 0; shade < 4; shade++)
            {
                int p = slot * PaletteBytes + shade * 3;
                int offset = (slot == 7 ? 0 : slot * 8) + shade * 2;
                rows.Append($"{slot}\t{shade}\t{palette[p]}\t{palette[p + 1]}\t{palette[p + 2]}\tdata/{_game}/paletteHeaders.s:PALH_0a/{label}+{offset:x2}\n");
            }
        }
        Table("menu/inventory_sprite_palettes", rows.ToString());
    }
}

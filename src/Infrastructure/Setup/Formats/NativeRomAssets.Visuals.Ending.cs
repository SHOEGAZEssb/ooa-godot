using System;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadEndingTables(NativeAssetIndex index)
    {
        if (!_ages) return;
        var sheets = index.Graphics.Where(g => g.Path.StartsWith("ages/cutscenes/ending/", StringComparison.Ordinal))
            .ToDictionary(g => g.Address);
        var graphics = new StringBuilder("# profile\tindex\tasset\ttarget\tbank\tpadding\tinvert\tinterleave\toffset\tlength\tsource\n");
        foreach (var (profile, id) in new[] { ("oracle", 0x2b), ("twinrova", 0x2c), ("closeup", 0x2d),
            ("reunion-makutree", 0x3c), ("credits-maku", 0x85), ("credits-performance", 0x87), ("credits-sword", 0x89),
            ("credits-construction", 0x8b), ("credits-maku-past", 0x84), ("credits-image0", 0x86), ("credits-image1", 0x88),
            ("credits-image2", 0x8a), ("credits-image3", 0x8c), ("credits-image4", 0x8e), ("credits-image5", 0x90),
            ("credits-image6", 0x92), ("credits-image7", 0x94), ("credits-linked7", 0x93), ("credits-linked5", 0x8f),
            ("credits-linked4", 0x8d), ("credits-linked6", 0x91), ("credits-scroll", 0x95), ("credits-waving", 0x9a),
            ("credits-linked-end", 0x99), ("hero-secret-text", 0x06), ("credits-end", 0x98), ("ending-secret", 0x97),
            ("ending-continued", 0x96) })
        {
            int p = Pointer(_symbols["gfxHeaderTable"], id);
            for (int i = 0; ; p += 6, i++)
            {
                int source = Address(_rom[p] & 63, BigWord(p + 1)), target = BigWord(p + 3);
                var sheet = sheets[source];
                int padding = sheet.Columns == 0 ? 0 : sheet.Columns * sheet.Rows - sheet.TileCount;
                int offset = 0, bank = target & 1;
                string output = (target & 0xfffe).ToString("x4");
                if (target >= 0xd000)
                {
                    (output, offset) = (target & 0xfc00) switch
                    {
                        0xd000 => ("w4TileMap", target - 0xd004),
                        0xd400 => ("w4AttributeMap", target - 0xd404),
                        0xd800 => ("w3VramTiles", target - 0xd803),
                        _ => ("w3VramAttributes", target - 0xdc03)
                    };
                    bank = 0;
                }
                int tileCount = (_rom[p + 5] & 127) + 1;
                int length = tileCount < sheet.TileCount ? tileCount * 16 : 0;
                graphics.Append($"{profile}\t{i}\t{System.IO.Path.GetFileName(sheet.Path)}\t{output}\t{bank}\t{padding}\t");
                graphics.Append($"{(sheet.Inverted ? 1 : 0)}\t{(sheet.Interleaved ? 1 : 0)}\t{offset}\t{length}\tdata/ages/gfxHeaders.s:GFXH_${id:x2}\n");
                if ((_rom[p + 5] & 128) == 0) break;
            }
        }
        Table("cutscenes/ending_graphics", graphics.ToString());

        foreach (bool linked in new[] { true, false })
        {
            var ram = new StringBuilder("# header\tindex\tbuffer\ttarget\tbank\tlength\tsource\n");
            foreach (int id in linked ? new[] { 1, 0x2c } : new[] { 0x2b })
            {
                string name = $"uncmpGfxHeader{id:x2}";
                int p = _symbols[name];
                for (int i = 0; ; p += 6, i++)
                {
                    int target = BigWord(p + 3);
                    string buffer = (_rom[p], BigWord(p + 1)) switch
                    {
                        (4, 0xd000) => "w4TileMap", (4, 0xd400) => "w4AttributeMap",
                        (3, 0xd800) => "w3VramTiles", (3, 0xdc00) => "w3TileMappingIndices",
                        (7, 0xd800) => "w7d800", _ => throw new System.IO.InvalidDataException($"Unknown RAM buffer in {name}")
                    };
                    ram.Append($"{id:x2}\t{i}\t{buffer}\t{target & 0xfffe:x4}\t{target & 1}\t{((_rom[p + 5] & 127) + 1) * 16}\tdata/ages/uncmpGfxHeaders.s:{name}\n");
                    if ((_rom[p + 5] & 128) == 0) break;
                }
            }
            Table(linked ? "cutscenes/ending_linked_ram_uploads" : "cutscenes/ending_ram_uploads", ram.ToString());
        }

        var palettes = new StringBuilder("# header\tkind\tfirst\tcount\tcolors\tsource\n");
        foreach (int id in new[] { 0x9d, 0x9e, 0x9c, 4, 5, 0x0f, 0x30, 0xc6, 0xc7, 0xc8, 0xc9, 0xa1, 0xa0, 0xa7,
            0xa9, 0x2d, 0x27, 0xae, 0xca, 0x7c, 0x7d, 0x0b, 0x9f, 0xaa, 0xab, 0xac, 0xa2 })
        for (int p = Pointer(_symbols["paletteHeaderTable"], id); ; p += 3)
        {
            int command = _rom[p], first = (command >> 3) & 7, count = (command & 7) + 1, address = Word(p + 1);
            string kind = (command & 0x40) == 0 ? "Bg" : "Spr";
            string label = (address & BankMask) == (_symbols["standardSpritePaletteData"] & BankMask) ?
                "standardSpritePaletteData" : $"paletteData{address:x4}";
            palettes.Append($"{id:x2}\t{kind}\t{first}\t{count}\t{Convert.ToHexString(Colors(address, count)).ToLowerInvariant()}\tdata/ages/paletteHeaders.s:PALH_${id:x2}/{label}\n");
            if ((command & 128) == 0) break;
        }
        Table("cutscenes/ending_palettes", palettes.ToString());

        var tiles = new StringBuilder("# phase\tx\ty\twidth\theight\ttiles-and-attributes\tsource\n");
        for (int i = 0; i < 4; i++)
        {
            string label = i == 0 ? "@rectToDraw" : $"@tiles{i - 1}";
            int p = _symbols[(i == 0 ? "roomTileChangesAfterLoad07" : "drawCrownDungeonOpeningTiles") + label];
            int pos = Word(p) - 0xd800, h = _rom[p + 2], w = _rom[p + 3];
            tiles.Append($"{i}\t{pos % 32 * 8}\t{pos / 32 * 8}\t{w}\t{h}\t");
            tiles.AppendJoin(',', Enumerable.Range(0, w * h * 2).Select(j => _rom[p + 4 + j].ToString("x2")));
            tiles.Append($"\troomGfxChanges.s:{label}\n");
        }
        Table("cutscenes/crown_dungeon_frames", tiles.ToString());

        // interactionSetAnimation leaves the first raw OAM index in C.
        // Impa's follower handler can subsequently store it in var38.
        int impaAnimations = _symbols["interaction31Animations"];
        string impaOam = string.Join('\t', Enumerable.Range(0, 4)
            .Select(direction => _rom[Pointer(impaAnimations, direction) + 1].ToString("x2")));
        Table("cutscenes/impa_intro_graphics", "# impa-header\toctorok-header\tup-oam\tright-oam\tdown-oam\tleft-oam\n" +
            $"{InteractionGraphics(0x31, 0).Graphic:x2}\t{InteractionGraphics(0x32, 0).Graphic:x2}\t{impaOam}\n");
        var flames = new StringBuilder("# scene\torder\tid\tsubid\ty\tx\tsource\n");
        foreach (var (scene, label) in new[] { ("calm", "objectData4022"), ("angry", "objectData402f") })
        {
            int p = _symbols[label], mode = 0, order = 0;
            while (_rom[p] != 255)
            {
                if (_rom[p] >= 0xf0) mode = _rom[p++];
                int id = _rom[p++], sub = _rom[p++];
                int y = mode == 0xf2 ? _rom[p++] : 0, x = mode == 0xf2 ? _rom[p++] : 0;
                flames.Append($"{scene}\t{order++}\t{id:x2}\t{sub:x2}\t{y:x2}\t{x:x2}\textraData1.s:{label}\n");
            }
        }
        Table("cutscenes/twinrova_flame_actors", flames.ToString());
    }
}

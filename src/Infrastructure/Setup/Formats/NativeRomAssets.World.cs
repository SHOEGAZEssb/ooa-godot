using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private const int LayoutHeaderSize = 8, TilesetSize = 8, PaletteBytes = 12;
    private const int DictionarySize = 0x1000;
    private const int SmallRoomSize = 0x50, LargeRoomSize = 0xb0;

    private void ReadWorld(NativeAssetIndex index)
    {
        int assignments = _ages ? 0x112d4 : 0x1133c;
        if (_ages)
        {
            const int packData = 0x1075c;
            Add("groups/roomPacksPresent.bin", _rom.AsSpan(packData, RoomsPerGroup).ToArray());
            Add("groups/roomPacksPast.bin", _rom.AsSpan(packData + RoomsPerGroup, RoomsPerGroup).ToArray());
            for (int group = 0; group < WorldGroups; group++)
                Add($"groups/group{group}Tilesets.bin", _rom.AsSpan(Pointer(assignments, group), RoomsPerGroup).ToArray());
            for (int group = 0; group < 6; group++)
            for (int room = 0; room < RoomsPerGroup; room++)
            {
                byte[] layout = ReadRoom(group, room);
                string size = layout.Length == SmallRoomSize ? "small" : "large";
                Add($"rooms/{size}/room{group:x2}{room:x2}.bin", layout);
            }
            ReadAgesTilesets();
        }
        else
        {
            const int packData = 0x1073c, packSeasons = 0x7e50, packCount = 30;
            Add("world/room_packs.bin", _rom.AsSpan(packData, RoomsPerGroup).ToArray());
            Add("world/pack_seasons.bin", _rom.AsSpan(packSeasons, packCount).ToArray());
            ReadSeasonalTilesets(assignments, index);
        }
    }

    private byte[] ReadRoom(int group, int room)
    {
        _token.ThrowIfCancellationRequested();
        int header = (_ages ? 0x10f6c : 0x10c4c) + group * LayoutHeaderSize;
        int table = Address(_rom[header + 1], Word(header + 2));
        int origin = Address(_rom[header + 4], Word(header + 5));
        if (_rom[header] == 0)
        {
            const int pointerBytes = RoomsPerGroup * sizeof(ushort);
            int relative = Word(table + DictionarySize + room * sizeof(ushort)) - pointerBytes;
            return ExpandDictionary(origin + relative, table, LargeRoomSize, wide: false);
        }
        int pointer = Word(table + room * sizeof(ushort));
        int source = origin + (pointer & BankMask);
        int maskBytes = pointer >> 14;
        if (maskBytes == 0) return _rom.AsSpan(source, SmallRoomSize).ToArray();
        if (maskBytes > 2) throw new InvalidDataException($"Unsupported room mode at ${group:x2}:${room:x2}.");
        byte[] layout = new byte[SmallRoomSize];
        int dest = 0;
        while (dest < layout.Length)
        {
            int mask = maskBytes == 1 ? _rom[source] : Word(source);
            source += maskBytes;
            byte repeat = mask == 0 ? (byte)0 : _rom[source++];
            for (int bit = 0; bit < maskBytes * 8; bit++)
                layout[dest++] = (mask & 1 << bit) != 0 ? repeat : _rom[source++];
        }
        return layout;
    }

    private byte[] ExpandDictionary(int source, int dictionary, int length, bool wide)
    {
        byte[] result = new byte[length];
        int dest = 0;
        while (dest < length)
        {
            int flags = _rom[source++];
            for (int bit = 0; bit < 8 && dest < length; bit++)
            {
                if ((flags & 1 << bit) == 0)
                {
                    result[dest++] = _rom[source++];
                    continue;
                }
                int count = wide ? _rom[source++] : (Word(source) >> 12) + 3;
                int offset = wide ? Word(source) : Word(source) & (DictionarySize - 1);
                source += sizeof(ushort);
                count = Math.Min(count, length - dest);
                _rom.AsSpan(dictionary + offset, count).CopyTo(result.AsSpan(dest));
                dest += count;
            }
        }
        return result;
    }

    private void ReadAgesTilesets()
    {
        const int tilesets = 0x10f9c, concreteCount = 0x67, tableCapacity = 128;
        const int dungeonFlag = 0x08;
        byte[] metadata = new byte[tableCapacity * TilesetSize];
        for (int id = 0; id < concreteCount; id++)
        {
            _token.ThrowIfCancellationRequested();
            int record = tilesets + id * TilesetSize;
            byte properties = _rom[record], flags = _rom[record + 1], palette = _rom[record + 4];
            byte mapping = _rom[record + 5];
            Span<byte> fields = metadata.AsSpan(id * TilesetSize, TilesetSize);
            fields[0] = mapping;
            fields[1] = _rom[record + 6];
            fields[2] = palette;
            fields[3] = 1;
            fields[4] = _rom[record + 7];
            fields[5] = (flags & dungeonFlag) != 0 ? (byte)(properties & 15) : byte.MaxValue;
            fields[6] = (byte)((properties >> 4) & 7);
            fields[7] = flags;
            var colors = Palette(palette);
            Add($"metadata/palette{id:x2}.bin", colors.Background[(2 * PaletteBytes)..]);
            ReadLayout(mapping, $"layouts/tilesetMappings{id:x2}.bin", $"layouts/tilesetCollisions{id:x2}.bin");
            string path = $"gfx/gfx_tileset{id:x2}.png";
            byte[] png = ReadAtlas(path, _rom[record + 3], _rom[record + 2]);
            Add(path, png);
            Add(path + ".bin", png);
        }
        Add("metadata/tilesets.bin", metadata);
    }

    private void ReadSeasonalTilesets(int assignments, NativeAssetIndex index)
    {
        const int tilesets = 0x10c84, seasonCount = 4, sideViewFlag = 0x20, sideViewGroup = 6;
        var layouts = new HashSet<int>();
        var mappings = new HashSet<byte>();
        var palettes = new Dictionary<byte, (byte[] Background, byte[] Sprites)>();
        var selected = new Dictionary<string, byte[]>();
        var commands = new StringBuilder("# header\torder\tasset\taddress\tsource-offset\ttile-count\n");
        var visited = new HashSet<string>();
        var sources = index.Graphics.Where(item => item.Path.StartsWith("seasons/", StringComparison.Ordinal))
            .GroupBy(item => item.Address).ToDictionary(group => group.Key, group => group.First().Path["seasons/".Length..]);
        void Export(string header, int id, bool unique)
        {
            if (!visited.Add(header) || header is "UNIQUE_GFXH_NONE" or "GFXH_DRAGON_ONOX") return;
            int p = Pointer(_symbols[unique ? "uniqueGfxHeaderTable" : "gfxHeaderTable"], id);
            int order = 0;
            while (_rom[p] != 0)
            {
                int target = BigWord(p + 3);
                if (target < 0xc000)
                {
                    int source = Address(_rom[p] & 0x3f, BigWord(p + 1));
                    bool explicitCount = _symbols.Files["gfx/explicit-count"][0].Lines.BinarySearch(p) >= 0;
                    int count = explicitCount ? (_rom[p + 5] & 127) + 1 : 0;
                    // the Biggoron header uploads a subrange of the first animation sheet.
                    int start = header == "UNIQUE_GFXH_BIGGORON" ? _symbols["gfx_animations_1"] : source;
                    string offset = start == source ? "0000" : (source - start).ToString("x2");
                    commands.Append($"{header}\t{order++}\t{sources[start]}\t{target:x4}\t{offset}\t{count:x2}\n");
                }
                if ((_rom[p + 5] & 0x80) == 0) break;
                p += GraphicsCommandBytes;
            }
        }
        var table = new StringBuilder("# room\tseason\ttileset\tlayout-group\tunique-header\tgraphics-header\tpalette-header\tanimation\tactive-collisions\tflags\tlayout\tmapping\tpost-scroll-gfx\tgroup\tdungeon\tsource\tsupport\n");
        for (int group = 0; group < WorldGroups; group++)
        for (int room = 0; room < RoomsPerGroup; room++)
        for (int season = 0; season < seasonCount; season++)
        {
            byte assignment = _rom[Pointer(assignments, group) + room];
            int tileset = assignment & 0x7f;
            int row = tilesets + tileset * TilesetSize;
            if (_rom[row] == byte.MaxValue) row = Pointer(row + 1, 0) + season * TilesetSize;
            if (group >= sideViewGroup && (_rom[row + 1] & sideViewFlag) == 0) continue;
            byte palette = _rom[row + 4], mapping = _rom[row + 5], layoutGroup = _rom[row + 6];
            string path = $"world/rooms/room{layoutGroup:x2}{room:x2}";
            if (layouts.Add(layoutGroup * RoomsPerGroup + room)) Add(path + ".bin", ReadRoom(layoutGroup, room));
            if (mappings.Add(mapping))
                ReadLayout(mapping, $"world/rooms/mappings-{mapping:x2}.bin", $"world/rooms/collisions-{mapping:x2}.bin");
            if (!palettes.TryGetValue(palette, out var colors)) palettes.Add(palette, colors = Palette(palette));
            // several assignments resolve to the same output. Preserve the reference traversal order.
            selected[$"{path}-{season}-bg.bin"] = colors.Background;
            selected[$"{path}-{season}-spr.bin"] = colors.Sprites;
            string unique = index.Headers[$"UNIQUE_GFXH_{_rom[row + 2]:x2}"];
            string graphics = index.Headers[$"GFXH_{_rom[row + 3]:x2}"];
            Export(unique, _rom[row + 2], true);
            Export(graphics, _rom[row + 3], false);
            string colorsName = index.Headers[$"PALH_{palette:x2}"];
            int dungeon = _rom[row] & 15;
            if (dungeon == 15) dungeon = byte.MaxValue;
            const string source = "data/seasons/tilesetAssignments.s";
            string support = graphics == "GFXH_DRAGON_ONOX"
                ? $"data/seasons/gfxHeaders.s:{graphics}: custom WRAM renderer destinations w6DragonOnoxTileMap1,w6DragonOnoxTileAttr1,w6DragonOnoxTileMap2,w6DragonOnoxTileAttr2 are not implemented"
                : (group < 4) != (layoutGroup < 5)
                    ? $"{source}: group {group} room ${room:x2} selects incompatible layout group {layoutGroup}"
                    : "navigation";
            table.Append($"{room:x2}\t{season}\t{tileset:x2}\t{layoutGroup}\t{unique}\t{graphics}\t{colorsName}\t{_rom[row + 7]:x2}\t{_rom[row] >> 4:x2}\t{_rom[row + 1]:x2}\troom{layoutGroup:x2}{room:x2}\t{mapping:x2}\t{assignment >> 7}\t{group}\t{dungeon:x2}\t{source}:group{group}Tilesets/tileset${tileset:x2}\t{support}\n");
        }
        Table("world/rooms", table.ToString());
        // loadTilesetData.s selects a replacement layout group while keeping Natzu graphics.
        const int keepRooms = 5, layoutOffset = 6;
        var destroyed = new StringBuilder("# room\tlayout\tsource\n");
        foreach (byte room in _rom.AsSpan(_symbols["moblinKeepRooms"], keepRooms))
        {
            int layout = _rom[_symbols["moblinKeepSeasons"] + layoutOffset];
            for (int season = 0; season < seasonCount; season++)
            {
                int normal = tilesets + (_rom[Pointer(assignments, 0) + room] & 0x7f) * TilesetSize;
                int row = Pointer(normal + 1, 0) + season * TilesetSize;
                int after = _symbols["moblinKeepSeasons"] + season * TilesetSize;
                for (int i = 0; i < TilesetSize; i++)
                    if (_rom[after + i] != (i == layoutOffset ? layout : _rom[row + i]))
                        throw new InvalidDataException($"moblinKeepSeasons: unexpected tileset change at ${room:x2} season {season}.");
            }
            string name = $"room{layout:x2}{room:x2}";
            if (layouts.Add(layout * RoomsPerGroup + room)) Add($"world/rooms/{name}.bin", ReadRoom(layout, room));
            destroyed.Append($"{room:x2}\t{name}\tloadTilesetData.s:moblinKeepRooms\n");
        }
        Table("world/destroyed_keep", destroyed.ToString());
        ReadMoblinHouseBackdrop();
        foreach (int id in new[] { 0x2f, 0x2e, 0x24, 0x25, 0x26, 0x27, 0x28, 0x29, 0x2a })
            Export(index.Headers[$"GFXH_{id:x2}"], id, false);
        Table("world/graphics", commands.ToString());
        foreach (var pair in selected) Add(pair.Key, pair.Value);
    }

    private void ReadMoblinHouseBackdrop()
    {
        const string handler = "roomTileChangesAfterLoad05";
        const int houseChange = 5, headerOperand = 7, pairBytes = 2, rectangleHeader = 4;
        int groups = _symbols["applyRoomSpecificTileChangesAfterGfxLoad@tileChangesGroupTable"];
        int rect = _symbols[handler + "@rect"];
        int position = Word(rect) - _symbols["w3VramTiles"];
        int height = _rom[rect + 2], width = _rom[rect + 3];
        string pairs = Convert.ToHexStringLower(_rom.AsSpan(rect + rectangleHeader, width * height * pairBytes));
        // loadObjectGfxHeaderToSlot4 takes the header immediately before the first sheet.
        int header = _rom[_symbols[handler] + headerOperand] + 1;
        string sprite = SpriteName(default(VisualProperties) with { Graphic = header });
        var rows = new StringBuilder("# group\troom\tposition\twidth\tpairs\tsprite\tinverted\tsource\n");
        for (int group = 0; group < WorldGroups; group++)
        for (int p = Pointer(groups, group); _rom[p] != 0; p += pairBytes)
            if (_rom[p + 1] == houseChange)
                rows.Append($"{group}\t{_rom[p]:x2}\t{position:x4}\t{width}\t{pairs}\t{sprite}\t{(_symbols.SpriteInversions[sprite] ? 1 : 0)}\tcode/seasons/roomGfxChanges.s:{handler}\n");
        Table("world/moblin_house", rows.ToString());
    }

    private (byte[] Background, byte[] Sprites) Palette(int id, bool world = true, int? underlay = null)
    {
        const int slots = 8, spriteFlag = 0x40, moreFlag = 0x80, defaultSeasonsPalette = 0x0f;
        byte[] background = new byte[slots * PaletteBytes], sprites = new byte[slots * PaletteBytes];
        if (world && !_ages) Apply(defaultSeasonsPalette);
        if (underlay.HasValue) Apply(underlay.Value);
        Apply(id);
        return (background, sprites);

        void Apply(int header)
        {
            int entry = Pointer(_ages ? 0x632c : 0x6290, header);
            int command;
            do
            {
                command = _rom[entry];
                byte[] target = (command & spriteFlag) != 0 ? sprites : background;
                int output = ((command >> 3) & 7) * PaletteBytes;
                ReadColors(Word(entry + 1), target.AsSpan(output, ((command & 7) + 1) * PaletteBytes));
                entry += 3;
            } while ((command & moreFlag) != 0);
        }
    }

    private void ReadLayout(int layout, string mappingPath, string collisionPath)
    {
        int headers = Pointer(_ages ? 0x787e : 0x7964, layout);
        int tileBank = _ages ? 0x18 : 0x17;
        int start = tileBank * BankSize;
        int tiles = Pointer(start, 0), attributes = Pointer(start, 1);
        byte[] indices = Expand(headers);
        const int cells = 4, recordSize = cells * 2;
        byte[] mappings = new byte[indices.Length / sizeof(ushort) * recordSize];
        for (int i = 0; i < indices.Length; i += sizeof(ushort))
        {
            int index = BinaryPrimitives.ReadUInt16LittleEndian(indices.AsSpan(i));
            int entry = start + 2 * sizeof(ushort) + index * 3;
            // two 12-bit indices share the middle byte.
            int tileIndex = _rom[entry] | ((_rom[entry + 1] & 0xf0) << 4);
            int attributeIndex = _rom[entry + 2] | ((_rom[entry + 1] & 15) << 8);
            int dest = i / sizeof(ushort) * recordSize;
            _rom.AsSpan(tiles + tileIndex * cells, cells).CopyTo(mappings.AsSpan(dest));
            _rom.AsSpan(attributes + attributeIndex * cells, cells).CopyTo(mappings.AsSpan(dest + cells));
        }
        Add(mappingPath, mappings);
        Add(collisionPath, Expand(headers + LayoutHeaderSize));

        byte[] Expand(int header)
        {
            int descriptor = Pointer(_ages ? 0x7870 : 0x794e, _rom[header]);
            int dictionary = Address(_rom[descriptor] & 0x7f, BigWord(descriptor + 1));
            int source = Address(_rom[header + 1], BigWord(header + 2));
            return ExpandDictionary(source, dictionary, BigWord(header + 6) & 0x7fff, (_rom[descriptor] & 0x80) != 0);
        }
    }

    private byte[] ReadAtlas(string path, int main, int unique)
    {
        const int mainHeaders = 0x69da, uniqueHeaders = 0x11b28, vramStart = 0x8800;
        byte[] vram = new byte[0x1000];
        Upload(Pointer(mainHeaders, main));
        if (unique != 0) Upload(Pointer(uniqueHeaders, unique));
        return ImportGraphics.EncodeTileset(path, vram);

        void Upload(int entry)
        {
            const int headerSize = 6;
            while (_rom[entry] != 0)
            {
                int mode = _rom[entry] >> 6;
                int source = Address(_rom[entry] & 0x3f, BigWord(entry + 1));
                int target = BigWord(entry + 3);
                int count = _rom[entry + 5];
                if ((target & 15) != 1) throw new InvalidDataException($"Unexpected tileset VRAM target ${target:x4}.");
                ImportGraphics.ExpandGraphics(_rom, source, (count & 0x7f) + 1, mode)
                    .CopyTo(vram, (target & 0xfff0) - vramStart);
                if ((count & 0x80) == 0) return;
                entry += headerSize;
            }
        }
    }
}

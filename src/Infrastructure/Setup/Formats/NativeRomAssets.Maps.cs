using System;
using System.IO;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private byte[] Bytes(string symbol, int count, int offset = 0) =>
        _rom.AsSpan(_symbols[symbol] + offset, count).ToArray();

    private byte[] PointerRows(string symbol, int count, int size)
    {
        byte[] result = new byte[count * size];
        for (int i = 0; i < count; i++)
            _rom.AsSpan(Pointer(_symbols[symbol], i), size).CopyTo(result.AsSpan(i * size));
        return result;
    }

    private const int GraphicsCommandBytes = 6;

    private void ReadTransitionGraphics()
    {
        int[] counts = new int[_ages ? 21 : 41];
        var uploads = new StringBuilder("# unique-gfx\torder\tvram-address\ttiles\tpalette-header\tdata\tsource\n");
        for (int id = 0; id < counts.Length; id++)
        {
            string source = $"data/{_game}/uniqueGfxHeaders.s:uniqueGfxHeader{id:x2}";
            int command = Pointer(_symbols["uniqueGfxHeaderTable"], id);
            while (true)
            {
                uploads.Append($"{id:x2}\t{counts[id]++}\t");
                if (_rom[command] == 0)
                {
                    uploads.Append($"0000\t0\t{_rom[command + 1]:x2}\t-\t{source}\n");
                    break;
                }
                byte[] tiles = GraphicsCommand(command);
                int target = BigWord(command + 3) & 0xfff0;
                uploads.Append($"{target:x4}\t{tiles.Length / 16}\t-\t{Convert.ToHexString(tiles)}\t{source}@{(command & BankMask) + BankSize:x4}\n");
                if ((_rom[command + 5] & 0x80) == 0) break;
                command += GraphicsCommandBytes;
            }
        }
        Table("metadata/screen_transition_uploads", uploads.ToString());
        var rows = new StringBuilder("# tileset\tstate-modifier\tunique-gfx\tentries\tpalette-header\tsource\n");
        int tilesets = _ages ? 0x67 : 0x63;
        for (int id = 0; id < tilesets; id++)
        {
            int at = _symbols["tilesetData"] + id * TilesetSize;
            bool seasonal = _rom[at] == byte.MaxValue;
            if (seasonal) at = Pointer(at + 1, 0);
            for (int state = seasonal ? 0 : -1; state < (seasonal ? 4 : 0); state++, at += TilesetSize)
            {
                int unique = _rom[at + 2];
                rows.Append($"{id:x2}\t{state}\t{unique:x2}\t{counts[unique]}\t{_rom[at + 4]:x2}\tdata/{_game}/tilesets.s:tilesetData/{id:x2}\n");
            }
        }
        Table("metadata/screen_transition_graphics", rows.ToString());
    }

    private byte[] GraphicsCommand(int command)
    {
        int bankMode = _rom[command];
        int offset = Address(bankMode & 0x3f, BigWord(command + 1));
        return ImportGraphics.ExpandGraphics(_rom, offset, (_rom[command + 5] & 0x7f) + 1, bankMode >> 6);
    }

    private void ReadMapAssets()
    {
        const int vramBankBytes = 0x2000, vramStart = 0x8000, firstMapHeader = 0x0d, firstMapPalette = 7;
        int graphics = _symbols["gfxHeaderTable"];
        string[] modes = ["present", "past", "dungeon"];
        for (int i = 0; i < modes.Length; i++)
        {
            string mode = modes[i];
            int command = Pointer(graphics, firstMapHeader + i);
            var vram = new byte[vramBankBytes * 2];
            while (true)
            {
                int target = BigWord(command + 3);
                int address = target & 0xfff0, bank = target & 15;
                if (bank < 2 && address >= vramStart && address < vramStart + vramBankBytes)
                    GraphicsCommand(command).CopyTo(vram, bank * vramBankBytes + address - vramStart);
                // WRAM map and attribute sheets are already decoded by the graphics bindings.
                else if (target is not (0xd004 or 0xd404))
                    throw new InvalidDataException($"Unsupported map upload to ${target:x4}.");
                if ((_rom[command + 5] & 0x80) == 0) break;
                command += GraphicsCommandBytes;
            }
            Add($"map/vram_{mode}.bin", vram);
            var colors = Palette(firstMapPalette + i, world: false);
            Add($"map/bg_{mode}.bin", colors.Background);
            Add($"map/spr_{mode}.bin", colors.Sprites);
        }
        Add("map/gasha_rooms.bin", Bytes("gashaSpotRooms", 16));
        int shop = _symbols["mapGetRoomText@specialCode4"];
        byte visited = _rom[shop + 6] == 0x0d ? (byte)(_rom[shop + 4] - 1) : _rom[shop + 7];
        Add("map/popup_operands.bin", [_rom[_symbols["mapGetRoomText@specialCode2"] + 4],
            _rom[_symbols["mapGetRoomText@specialCode3"] + 6], _rom[shop + 4], visited, _rom[_symbols["checkAdvanceShopVisited"] + 1]]);
        Add("menu/dungeon_floor_names.bin", Bytes("dungeonMapFloorNameTiles", 22));
        Add("menu/dungeon_symbols.bin", Bytes("dungeonMapSymbolPositions", _ages ? 28 : 24));
        var flags = new byte[WorldGroups * RoomsPerGroup];
        const int shopHandler = 4, shopFlag = 2;
        for (int group = 0; group < WorldGroups; group++)
        {
            int p = Pointer(_symbols["applyRoomSpecificTileChangesAfterGfxLoad@tileChangesGroupTable"], group);
            for (; _rom[p] != 0; p += 2)
                if (_rom[p + 1] == shopHandler) flags[group * RoomsPerGroup + _rom[p]] = shopFlag;
        }
        Add("metadata/roomShopFlags.bin", flags);
        Add("metadata/seed_satchel_capacities.bin", Bytes("giveTreasure_body@seedSatchelCapacities", 4, -1));
        Add("metadata/beetle_counters.bin", Bytes("beetle_chooseRandomAngleAndCounter1@counter1Vals", 8));
        Add("metadata/water_tektite_speeds.bin", Bytes("waterTektike_setSpeedFromCounter1@speedVals", 16));
        const int boomerangSize = 64;
        Add("metadata/boomerang_gfx_0.bin", Bytes("spr_boomerang", boomerangSize));
        Add("metadata/rooms_in_alt_world.bin", PointerRows("roomsInAltWorldTable", WorldGroups, RoomsPerGroup / 8));
        if (!_ages)
        {
            Add("metadata/grass_modifiers.bin", Bytes("updateGrassAnimationModifier@grassAnimationValues", 4));
            Add("metadata/boomerang_gfx_1.bin", Bytes("spr_boomerang", boomerangSize, boomerangSize));
            Add("map/jewel_locations.bin", Bytes("mapMenu_drawJewelLocations@jewelLocations", 8));
            Add("effects/moblin_cannon_offsets.bin", Bytes("table_67f0", 8));
            Add("hud/gfx_key.bin", Bytes("gfx_key_orechunk", 16));
            Add("hud/gfx_ore_chunk.bin", Bytes("gfx_key_orechunk", 16, 16));
            Add("opening/din-height.bin", Bytes("objectOscillateZ_body@zOffsets", 8));
            Add("opening/onox-flash.bin", Bytes("screenFlashingData@data1", 8));
            return;
        }
        Add("metadata/jabu_flooded_floors.bin", Bytes("checkTilesetOverride@checkJabuFlooded@jabuBitset", 3));
        Add("objects/twinrova_lava_layout.bin", GraphicsCommand(Pointer(graphics, 0xb8)));
        Add("objects/twinrova_normal_layout.bin", GraphicsCommand(Pointer(graphics, 0xb9)));
        foreach (var (name, header, room) in new[] { ("mermaid", 0x72, "room0543"), ("ancient_tomb", 0x73, "room0595") })
        {
            int entry = Pointer(graphics, header);
            Add($"objects/{name}_wall_map.bin", GraphicsCommand(entry));
            Add($"objects/{name}_wall_flg.bin", GraphicsCommand(entry + GraphicsCommandBytes));
            // wall retraction uses the compressed layout as scratch data across the room boundary.
            Add($"objects/{name}_wall_layout_scratch.bin", Bytes(room, LargeRoomSize));
        }
    }
}

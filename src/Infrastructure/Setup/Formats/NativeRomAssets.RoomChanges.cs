using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    // Each handler has its own branch layout. Read its immediate operands, pointed
    // rectangles and contiguous writes in the order used by the room interpreter.
    private void ReadRoomChanges()
    {
        var rows = new StringBuilder("# group\troom\tconditions\toperations\tsource\n");
        static string Routine(int id) => $"tileReplacement_group{id >> 8}Map{id & 255:x2}";
        int At(int id, string suffix = "") => _symbols[Routine(id) + suffix];
        int B(int id, int offset) => _rom[At(id) + offset];
        string X(int id, int offset) => B(id, offset).ToString("x2");
        void Rule(int id, string condition, string operations, int? alias = null) =>
            rows.Append($"{id >> 8}\t{id & 255:x2}\t{condition}\t{operations}\t{Routine(alias ?? id)}\n");

        string Rect(int at, bool draw = false)
        {
            string dimensions = $"{_rom[at]:x2}:{_rom[at + 1]:x2}:{_rom[at + 2]:x2}";
            return draw ? $"draw:{dimensions}:{HexFields(at + 3, _rom[at + 1] * _rom[at + 2]).Replace('\t', ',')}"
                : $"fill:{dimensions}:{_rom[at + 3]:x2}";
        }
        string Fill(int id, int count) => $"fill:{X(id, 7)}:01:{count:x2}:{X(id, 10)}";
        string Replace(int at) => $"replace:{_rom[at + 1]:x2}:{_rom[at]:x2}";
        string Writes(int id, int offset, int count) => TileWrites(At(id) + offset, count);
        string Global(int id) => $"global_set:{X(id, 1)}";
        const string opened = "current_room_set:80", raised = "current_room_set:40", lowered = "current_room_clear:40";
        Rule(0x44c, "runtime_mask_eq:cdd3:01:00", Writes(0x44c, 6, 3) + $"|fill:{X(0x44c, 19)}:01:04:{X(0x44c, 21)}");
        Rule(0x44e, "runtime_mask_eq:cdd3:02:02", Fill(0x44e, 4) + "|" + Writes(0x44e, 14, 6));
        Rule(0x076, "wram_mask_ne:c612:ff:00,wram_mask_eq:c790:40:00,room_set:0:ba:40", Writes(0x076, 9, 2));
        Rule(0x158, "always", Writes(0x158, 4, 1));
        const string shop = "wram_mask_eq:c642:0f:0f";
        string shopTiles = Rect(At(0x27e, "@data")) + "|" + Writes(0x27e, 14, 3);
        Rule(0x27e, shop, shopTiles);
        Rule(0x41b, opened, Writes(0x41b, 6, 2));
        Rule(0x41b, opened + "," + shop, shopTiles);
        Rule(0x4c9, raised, Fill(0x4c9, 4));
        Rule(0x4c7, "runtime_mask_eq:cdd3:01:00", Fill(0x4c7, 4) + "|" + Writes(0x4c7, 14, 4));
        Rule(0x459, opened, Replace(At(0x459, "@replacementTiles")));
        Rule(0x538, raised, Writes(0x538, 6, 4));
        string edges = "|" + Rect(At(0x543, "@wallEdge1")) + "|" + Rect(At(0x543, "@wallEdge2"));
        Rule(0x525, lowered, Rect(Pointer(At(0x525) + 7, 0)) + edges);
        Rule(0x543, lowered, Rect(Pointer(At(0x543) + 8, 0)) + edges);
        Rule(0x543, raised, Replace(At(0x543, "@tilesToReplace")));
        Rule(0x595, lowered, Writes(0x595, 6, 2) + "|" + Rect(At(0x595, "@wallInterior")) + "|" + Rect(At(0x595, "@wallEdge")));
        string Block(int start, int at, int height, int width) => "set:" + string.Join(",",
            Enumerable.Range(0, height * width).Where(i => _rom[at + i] != 0)
                .Select(i => $"{start + i / width * 16 + i % width:x2}:{_rom[at + i]:x2}"));
        Rule(0x5c3, raised, Block(B(0x5c3, 13), At(0x5c3, "@boulderReplacementTiles"), 3, 5));
        Rule(0x74a, opened, Rect(At(0x74a, "@ladderRect")));
        foreach (int id in new[] { 0x54c, 0x54d, 0x55c, 0x55d })
        {
            bool platform = id >= 0x55c;
            string operation = Rect(At(id, platform ? "@platformRect" : "@rect"), platform);
            if (id == 0x54c) operation += "|" + Writes(id, 12, 1);
            string condition = platform ? "wram_mask_eq_floor:c6e9:07" : "wram_mask_ne:c6e9:07:00";
            Rule(id, condition, operation);
            if (platform) Rule(id + 0x15, condition, operation, id);
        }
        Rule(0x05c, opened, Writes(0x05c, 6, 1) + "," + string.Join(",", Enumerable.Range(0, 3)
            .Select(i => $"{B(0x05c, 13) + i:x2}:{X(0x05c, 10)}")));
        Rule(0x073, opened, Writes(0x073, 6, 5));
        Rule(0x0ac, "current_room_clear:80", Writes(0x0ac, 6, 4));
        void Reset(int id) => Rule(id, "always", $"runtime_set:{Word(At(id) + 2):x4}:00");
        Reset(0x054);
        Rule(0x054, raised, Writes(0x054, 10, 7));
        Rule(0x5c2, opened, Fill(0x5c2, 4));
        Rule(0x5e3, opened, Fill(0x5e3, 3));
        Rule(0x290, "current_room_set:02", Rect(At(0x290, "@rect"), true));
        Rule(0x18c, opened, Writes(0x18c, 6, 6));
        Reset(0x29e);
        Rule(0x29e, raised, $"fill:{X(0x29e, 11)}:01:06:{X(0x29e, 14)}");
        Rule(0x4ea, raised, string.Join("|", new[] { 7, 20, 32 }.SelectMany((o, i) =>
            new[] { o + 2, o + (i == 0 ? 8 : 7) }.Select(p => $"fill:{X(0x4ea, p)}:01:03:{X(0x4ea, o)}"))));
        Rule(0x460, Global(0x460), Rect(At(0x460, "@rect")) + "|" + Writes(0x460, 26, 4));
        foreach (bool on in new[] { false, true })
            Rule(0x460, Global(0x460) + (on ? ",current_room_set:20" : ",current_room_clear:20"),
                $"set:{X(0x460, 23)}:{B(0x460, 18) + (on ? 0 : 1):x2}");
        Rule(0x452, Global(0x452), "copy_original:" + X(0x452, 7));
        Rule(0x038, Global(0x038), Fill(0x138, 4));
        Rule(0x138, opened, Fill(0x138, 4));
        Rule(0x048, Global(0x048), Fill(0x048, 4));
        Rule(0x025, Global(0x025), Writes(0x025, 6, 6));
        Rule(0x03a, Global(0x03a), Writes(0x03a, 6, 1));
        Rule(0x00b, "room_set:0:0a:40", Writes(0x00b, 6, 1));
        int plant = At(0x127, "@locFunc");
        foreach (int start in new[] { 3, 15, 27, 39 })
        {
            int pair = start + (start == 39 ? 6 : 7);
            Rule(0x127, "room_set:1:" + X(0x127, start + 1) + ":80",
                $"set:{X(0x127, pair + 1)}:{_rom[plant + 4]:x2},{X(0x127, pair)}:{_rom[plant + 8]:x2}");
        }
        Rule(0x0a5, "room_set:1:a5:80", Writes(0x0a5, 6, 2));
        foreach (string condition in new[] { "wram_mask_eq:c646:20:20", "wram_mask_eq:c646:01:00", "treasure_set:" + X(0x098, 12) })
            Rule(0x098, condition, TileWrites(At(0x098, "@removeDirt"), 1));

        int vine = _symbols["replaceVineTiles"], replacements = Pointer(vine + 19, 0);
        string replaceVine = string.Concat(Enumerable.Range(0, 3).Select(i => "|" + Replace(replacements + 2 * i))) +
            $"|set_below_last:{_rom[vine + 25]:x2}:{_rom[vine + 35]:x2}";
        int vineBase = Word(_symbols["getVinePosition"] + 2);
        string Withered(int address) => $"set_wram_position_if_clear:{address:x4}:{_rom[_symbols["setTileToWitheredVine"] + 12]:x2}";
        foreach (int id in new[] { 0x02c, 0x01c, 0x0ba, 0x0aa, 0x0cc, 0x0bc, 0x0da, 0x0ca })
        {
            bool lower = B(id, 6) == 0xc2;
            int pos = lower ? 10 : 8;
            int first = B(id, pos), tiles = Pointer(At(id) + pos + 2, 0);
            int address = vineBase + B(id, 2);
            string test = $"{address:x4}:ff:{X(id, 1)}";
            var writes = new List<string>();
            for (int i = 0; i < 4 && _rom[tiles + i] != 0; i++)
                writes.Add($"{first + (i / 2 * 16) + (i % 2 * 2):x2}:{_rom[tiles + i]:x2}");
            Rule(id, "wram_mask_eq:" + test, "set:" + string.Join(",", writes) + replaceVine +
                (id == 0x0ba ? "|" + Writes(id, 17, 1) : ""));
            if (lower) Rule(id, "wram_mask_ne:" + test, Withered(address));
        }
        foreach (int id in new[] { 0x061, 0x051 })
        {
            int address = vineBase + B(id, 2);
            string Test(int offset) => $"{address:x4}:ff:{X(id, offset)}";
            for (int i = 0; i < 2; i++)
                Rule(id, "wram_mask_eq:" + Test(1 + i * 8),
                    TileWrites(At(id, (id == 0x061 ? "@vine" : "@vines") + (i + 1)), id == 0x061 ? 7 : 3));
            if (id == 0x061)
                Rule(id, $"wram_mask_ne:{Test(1)},wram_mask_ne:{Test(9)}", Withered(address));
        }
        int afterEssence = Pointer(At(0x5c3) + 1, 0);
        Rule(0x5c3, "essence_set:" + _rom[afterEssence + 1], Block(_rom[afterEssence + 13], At(0x5c3, "@newTiles"), 4, 4));
        Rule(0x5b9, "essence_set:" + B(0x5b9, 1), Block(B(0x5b9, 13), At(0x5b9, "@replacementTiles"), 2, 5));
        foreach (var (id, index, offset) in new[] { (0x0e0, 4, 6), (0x0e1, 0, 10), (0x0e1, 1, 17), (0x0e2, 2, 12) })
            Rule(id, $"essence_set:{index}", $"set:{X(id, offset)}:{_rom[_symbols["setTileToDoor"] + 3]:x2}");
        Rule(0x2f7, "current_room_set:20", $"set:{X(0x2f7, 10)}:{X(0x2f7, 8)},{X(0x2f7, 17)}:{X(0x2f7, 15)}");
        string wall = $"draw:{X(0x2f7, 41)}:{X(0x2f7, 44)}:{X(0x2f7, 48)}:" +
            HexFields(At(0x2f7, "@wallInsertion"), 20).Replace('\t', ',');
        Rule(0x2f7, "current_room_clear:20," + lowered, wall);
        Rule(0x2f7, "current_room_clear:20,current_room_set:40,current_room_clear:80,runtime_mask_eq:cc4d:01:00", wall);
        Table("metadata/room_tile_changes", rows.ToString());
    }

    // Decode just the linear LD / INC sequences which paint individual layout cells.
    private string TileWrites(int pc, int count)
    {
        int position = -1, tile = -1;
        var writes = new List<string>();
        while (writes.Count < count)
        {
            byte opcode = _rom[pc++];
            switch (opcode)
            {
                case 0x21: position = _rom[pc]; pc += 2; continue;
                case 0x2e: position = _rom[pc++]; continue;
                case 0x2c: position++; continue;
                case 0x3e: tile = _rom[pc++]; continue;
                case 0xea: position = _rom[pc]; pc += 2; break;
                case 0x77: case 0x22: case 0x36: break;
                default: throw new InvalidDataException($"Unexpected tile instruction 0x{opcode:x2} at 0x{pc - 1:x}");
            }
            int value = opcode == 0x36 ? _rom[pc++] : tile;
            if (position < 0 || value < 0) throw new InvalidDataException($"Missing tile operand at 0x{pc - 1:x}");
            writes.Add($"{position:x2}:{value:x2}");
            if (opcode == 0x22) position++;
        }
        return "set:" + string.Join(",", writes);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadFloodTiles()
    {
        const string prefix = "tileReplacement_group";
        var rows = new StringBuilder("# group\troom\tflag-group\tflag-room\tmask\tposition\ttile\tmatch\tseason\tsource\n");
        string label = prefix + "2_3Mapa4";
        int p = _symbols[label];
        void Tile(int group, int room, int flags, int flagRoom, int mask, int position, int tile, int whenSet,
            string season = "*", string suffix = "", int requireClear = 0) =>
            rows.Append($"{group}\t{room:x2}\t{flags}\t{flagRoom:x2}\t{mask | requireClear:x2}\t{position:x2}\t{tile:x2}\t{(whenSet == 1 ? mask : 0):x2}\t{season}\t{label}{suffix}\n");
        int[] caves = [2, 3];
        foreach (int group in caves) Tile(group, 0xa4, 1, 0xa4, _rom[p + 4], _rom[p + 7], _rom[p + 10], 1);
        label = prefix + "2_3Mapab";
        p = _symbols[label];
        foreach (int group in caves)
        {
            for (int i = 0; i < 3; i++) Tile(group, 0xab, 1, 0xab, _rom[p + 4], _rom[p + 7] + i, _rom[p + 10], 1);
            for (int i = 17; i <= 26; i += 3) Tile(group, 0xab, 1, 0xab, _rom[p + 4], _rom[p + i], _rom[p + 15], 1);
        }
        label = prefix + "1Map35";
        p = _symbols[label];
        Tile(1, 0x35, 4, _rom[p + 1], _rom[p + 4], _rom[p + 7], _rom[p + 10], 1);
        label = prefix + "0Map62";
        p = _symbols[label];
        int flagRoom = _rom[p + 3];
        void Rect(int pointer, int room, int flags, int flagId, int mask, int when, string suffix, string season = "*")
        {
            int area = Pointer(p + pointer, 0);
            for (int y = 0; y < _rom[area + 1]; y++)
            for (int x = 0; x < _rom[area + 2]; x++)
                Tile(0, room, flags, flagId, mask, _rom[area] + y * 16 + x, _rom[area + 3], when, season, suffix);
        }
        Rect(8, 0x62, 1, flagRoom, BitMask(p + 5), 0, "");
        Tile(0, 0x62, 1, flagRoom, BitMask(p + 5), _rom[p + 14], _rom[p + 17], 0);
        label = prefix + "2_3Mapb5";
        p = _symbols[label];
        foreach (int group in caves)
            Tile(group, flagRoom, 1, flagRoom, BitMask(p + 4), _rom[p + 7], _rom[p + 10], 0);
        foreach (int room in new[] { 0x60, 0x61, 0x70, 0x71 })
        {
            label = prefix + $"0Map{room:x2}";
            p = _symbols[label];
            bool second = _rom[p + 11] == 0xcd;
            Rect(9, room, 0, _rom[p + 1], BitMask(p + 6), 0, second ? "@rect1" : "@rect");
            if (second) Rect(15, room, 0, _rom[p + 1], BitMask(p + 6), 0, "@rect2");
        }
        const int keyhole = 0x81;
        label = prefix + "0Map81";
        p = _symbols[label];
        Rect(8, keyhole, 0, keyhole, BitMask(p + 4), 0, "@rect1");
        for (int season = 0; season < 4; season++)
        {
            bool winter = season == _rom[p + 20];
            Rect(winter ? 14 : 24, keyhole, 0, keyhole, BitMask(p + 4), 1, winter ? "@rect3" : "@rect2", season.ToString());
        }
        // the two halves of the D4 waterfall use independent room flags.
        const int above = 0x0d, entrance = 0x1d;
        foreach (int room in new[] { above, entrance })
        {
            label = prefix + $"0Map{room:x2}";
            p = _symbols[label];
            int mask = BitMask(p + 4);
            Rect(7, room, 0, room, mask, 0, "@rect");
            if (room != entrance) continue;
            // ld l,pos / ld a,bottom / ld (hl),a followed by a run of three.
            int bottom = _rom[p + 15];
            Tile(0, room, 0, room, mask, _rom[p + 13], bottom, 0);
            for (int x = 0; x < 3; x++)
                Tile(0, room, 0, room, mask, _rom[p + 18] + x, bottom, 0);
        }
        // Tarm Ruins: the winter statue path is selected by independent room bits.
        label = prefix + "0Map42";
        p = _symbols[label];
        Tile(0, 0x42, 0, 0x42, 0, _rom[p + 0x01], _rom[p + 0x04], 1);
        Tile(0, 0x42, 0, 0x42, _rom[p + 0x09], _rom[p + 0x0d], _rom[p + 0x10], 1);
        Tile(0, 0x42, 0, 0x42, _rom[p + 0x09], _rom[p + 0x14], _rom[p + 0x17], 0);
        Tile(0, 0x42, 0, 0x42, _rom[p + 0x1c], _rom[p + 0x20], _rom[p + 0x23], 1);
        Tile(0, 0x42, 0, 0x42, _rom[p + 0x1c], _rom[p + 0x26], _rom[p + 0x29], 0);
        const int jewelBridge = 0xe4;
        label = prefix + "0Mape4";
        p = _symbols[label];
        Tile(0, jewelBridge, 0, jewelBridge, _rom[p + 4], _rom[p + 8], _rom[p + 11], 1);
        for (int pair = Pointer(p + 14, 0); _rom[pair] != 0; pair += 2)
        for (int x = 0; x < 2; x++)
            Tile(0, jewelBridge, 0, jewelBridge, _rom[p + 4], _rom[pair] + x, _rom[pair + 1], 0, "*", "@table_group0Mape4");
        const int jewelRoom = 0xf4;
        label = prefix + "0Mapf4";
        p = _symbols[label];
        int defeated = BitMask(p + 4);
        Tile(0, jewelRoom, 0, jewelRoom, defeated, _rom[p + 11], _rom[p + 14], 1, requireClear: BitMask(p + 7));
        for (int x = 0; x < 2; x++)
            Tile(0, jewelRoom, 0, jewelRoom, defeated, _rom[p + 16] + x, _rom[p + 19 + x * 3], 1);
        for (int x = 0; x < 3; x++)
            Tile(0, jewelRoom, 0, jewelRoom, defeated, _rom[p + 24] + x, _rom[p + 26 + x * 3], 1);
        label = prefix + "4Map78";
        p = _symbols[label];
        Tile(4, 0x78, 4, 0x78, BitMask(p + 4), _rom[p + 7], _rom[p + 10], 0);
        label = prefix + "4Map61@rect";
        p = _symbols[label];
        const int solved = 0x80;
        if (_rom[p + 1] != 1) throw new System.IO.InvalidDataException($"{label}: expected a horizontal bridge.");
        for (int x = 0; x < _rom[p + 2]; x++)
            Tile(4, 0x61, 4, 0x61, solved, _rom[p] + x, _rom[p + 3], 1);
        label = prefix + "4Map64@tileReplaceTable";
        p = _symbols[label];
        if (_rom[p + 2] != 0) throw new System.IO.InvalidDataException($"{label}: expected one torch replacement.");
        byte[] hallway = _files["seasons/world/rooms/room0564.bin"];
        for (int i = 0; i < hallway.Length; i++)
            if (hallway[i] == _rom[p + 1]) Tile(4, 0x64, 4, 0x64, solved, i, _rom[p], 1);
        // tileReplacement_group0Map56 returns before either branch for Dimitri.
        const int natzu = 0x56;
        label = prefix + "0Map56";
        p = _symbols[label];
        if (_rom[p + 8] != 0x0c || _rom[p + 14] != 0x40 ||
            _rom[p + 22] != 0x22 || _rom[p + 27] != 0x22)
            throw new System.IO.InvalidDataException($"{label}: expected Dimitri gate and two water pairs.");
        foreach (int row in new[] { 20, 25 })
        for (int x = 0; x < 2; x++)
            Tile(0, natzu, 0, natzu, _rom[p + 14], _rom[p + row] + x, _rom[p + 18], 0);
        Tile(0, natzu, 0, natzu, _rom[p + 14], _rom[p + 33], _rom[p + 31], 1);
        // D8: freeze the connected pool from the original room flags and lists.
        void LavaList(int room, int owner, string list)
        {
            label = prefix + $"5Map{room:x2}" + list;
            int start = _symbols[label];
            for (int i = start + 1; _rom[i] != 0xff; i++)
                Tile(5, room, 5, owner, 0x40, _rom[i], _rom[start], 1);
        }
        void LavaReplacements(int room, int owner, int start, int end, bool face)
        {
            var layout = _files[$"seasons/world/rooms/room06{room:x2}.bin"];
            int table = _symbols["d8LavaRoomsReplaceLavaSpewingFace@tileReplacetable"];
            int lava = _symbols["replaceAllLavaTilesInGivenRange"];
            for (int i = start; i < Math.Min(end, layout.Length); i++)
            {
                int tile = layout[i];
                if (face)
                    for (int j = table; _rom[j] != 0; j += 2)
                        if (tile == _rom[j + 1]) Tile(5, room, 5, owner, 0x40, i, _rom[j], 1);
                if (tile >= _rom[lava + 2] && tile < _rom[lava + 2] + _rom[lava + 4])
                    Tile(5, room, 5, owner, 0x40, i, _rom[lava + 8], 1);
            }
        }
        label = prefix + "5Map65";
        // The left room has explicit coordinate lists, not a whole-room substitution.
        int faceTable = _symbols["d8LavaRoomsReplaceLavaSpewingFace@tileReplacetable"];
        var leftLayout = _files["seasons/world/rooms/room0665.bin"];
        for (int i = 0; i < leftLayout.Length; i++)
            for (int j = faceTable; _rom[j] != 0; j += 2)
                if (leftLayout[i] == _rom[j + 1]) Tile(5, 0x65, 5, 0x65, 0x40, i, _rom[j], 1);
        LavaList(0x65, 0x65, "@leftLava");
        LavaList(0x65, 0x66, "@bottomRightLava");
        LavaList(0x67, 0x65, "@topLeftLava");
        LavaList(0x67, 0x66, "@topRightLava");
        LavaList(0x67, 0x6a, "@bottomLava");
        label = prefix + "5Map68";
        LavaReplacements(0x68, 0x66, 0, 0x70, false);
        LavaReplacements(0x68, 0x6b, 0x70, 0x100, false);
        foreach (int room in new[] { 0x66, 0x6a, 0x6b })
        {
            label = prefix + $"5Map{room:x2}";
            LavaReplacements(room, room, 0, 0x100, true);
        }
        Table("world/room_flag_tiles", rows.ToString());
        var freeze = new StringBuilder("# variant\tupper-room\tpositions\tsource\n");
        int upper = _symbols["interactionCode69@subid0@state0@table_5976"];
        int pointers = _symbols["table_5b0d"];
        for (int i = 0; i < 4; i++)
        {
            int list = Pointer(pointers + i * 2, 0), end = list;
            while (_rom[end] != 0) end++;
            freeze.Append($"{i}\t{_rom[upper + i]:x2}\t{Convert.ToHexString(_rom.AsSpan(list, end - list))}\tobject_code/seasons/interactions/swordShieldMazeFreezingLavaEvent.s:table_5b0d\n");
        }
        Table("objects/d8_freezing_lava", freeze.ToString());
        var paths = new StringBuilder("# pattern\tpositions\tsource\n");
        int pathPointers = _symbols["interactionCode67@table_579a"];
        for (int i = 0; i < 4; i++)
        {
            int list = Pointer(pathPointers + i * 2, 0), end = list;
            while (_rom[end++] != 0x1c) { }
            paths.Append($"{i}\t{Convert.ToHexString(_rom.AsSpan(list, end - list))}\tobject_code/seasons/interactions/swordShieldMazeArmosPatternPuzzle.s:table_579a\n");
        }
        Table("objects/d8_armos_paths", paths.ToString());

        rows.Clear().Append("# position\tangle\thalf-steps\n");
        foreach (int offset in new[] { 36, 44 })
        {
            p = _symbols["horonVillagePortalBridgeSpawner"] + offset;
            rows.Append($"{_rom[p]:x2}\t{_rom[p + 1]}\t{_rom[p + 3]}\n");
        }
        Table("objects/horon_portal_bridge", rows.ToString());
    }
}

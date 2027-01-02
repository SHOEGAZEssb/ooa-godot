using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadSeasonsOpening()
    {
        const string lightning = "seasonsTable_09_7f33";
        var rows = new StringBuilder("# duration\tpalette\tnative-address\tsource\n");
        for (int p = _symbols[lightning]; _rom[p] != 0xff; p += 2)
            rows.Append($"{_rom[p]}\t{_rom[p + 1]}\t{(p & 0x3fff) + 0x4000:x4}\tobject_code/seasons/interactions/88.s:{lightning}\n");
        Table("opening/castle_lightning", rows.ToString());
        rows.Clear().Append("# index\tregisters\tsource\n");
        for (int i = 0; i < 23; i++)
            rows.Append($"{i:x2}\t{HexFields(_symbols["gfxRegisterStates"] + i * 12, 12).Replace('\t', ',')}\tcode/bank0.s:gfxRegisterStates\n");
        Table("opening/gfx_registers", rows.ToString());
        rows.Clear().Append("# index\tid\tsubid\ty\tx\tsource\n");
        for (int i = 0, p = _symbols["objectData7e4e"]; _objectInstructions[p].Op == 2; i++)
        {
            var obj = _objectInstructions[p];
            rows.Append($"{i}\t{obj.Id:x2}\t{obj.Sub:x2}\t{obj.Y:x2}\t{obj.X:x2}\tobjects/seasons/extraData3.s:objectData7e4e\n");
            p = obj.Next;
        }
        Table("opening/troupe", rows.ToString());

        // room admission is a port policy. Resolve side-view aliases through each group's native root.
        rows.Clear().Append("# group\troom\tsource\n");
        void Admit(int group, params int[] rooms)
        {
            int root = Pointer(_symbols["objectDataGroupTable"], group);
            int owner = Enumerable.Range(0, WorldGroups).First(g => Pointer(_symbols["objectDataGroupTable"], g) == root);
            foreach (int room in rooms)
                rows.Append($"{group}\t{room:x2}\tobjects/seasons/mainData.s:group{owner}Map{room:x2}ObjectData\n");
        }
        Admit(0, 0x8d, 0x8e, 0x97, 0x98, 0xa7, 0xb6, 0xb5, 0xb4, 0xc4, 0xc3, 0xd3, 0xd4, 0xcb, 0xbb, 0xab, 0x9b, 0x9a);
        foreach (var (first, last) in new[] { (2, 8), (0xa, 0x1c), (0x1f, 0x25), (0x27, 0x39), (0x3e, 0x59) })
            Admit(4, Enumerable.Range(first, last - first + 1).ToArray());
        Admit(6, 0x3a, 0x3b, 0x3c, 0x3d, 0x1d, 0x1e, 1, 9);
        Admit(6, 0x5c, 0x5d);
        Admit(4, Enumerable.Range(0x5e, 0x83 - 0x5e + 1).ToArray());
        // Unicorn's Cave. Side-view object roots alias group $04.
        Admit(6, 0x84, 0x85, 0x86, 0x87, 0x8b, 0xa8, 0xa9);
        Admit(4, 0x88, 0x89, 0x8a);
        Admit(4, Enumerable.Range(0x8c, 0xa7 - 0x8c + 1).ToArray());
        // Ancient Ruins: source-bound stairs, platforms, trampoline and Vire rooms.
        Admit(4, 0xaa, 0xab, 0xac, 0xad, 0xae, 0xaf, 0xb0, 0xb2, 0xb3, 0xb4, 0xb5, 0xb6, 0xb7, 0xb8, 0xb9,
            0xba, 0xbb, 0xbc, 0xbd, 0xbe, 0xbf, 0xc0, 0xc1, 0xc2, 0xc3, 0xc4, 0xc5, 0xc6, 0xc7, 0xc8, 0xc9,
            0xca, 0xcb, 0xcc, 0xcd, 0xce, 0xcf, 0xd0, 0xd1, 0xd2, 0xd3, 0xd4, 0xd5, 0xd6);
        // Explorer's Crypt: three floors of its original dungeon map.
        Admit(5, Enumerable.Range(0x35, 0x5b - 0x35 + 1).ToArray());
        // Sword & Shield Maze puzzle rooms, admitted as their real native bindings are implemented.
        Admit(5, 0x5c, 0x5d, 0x5e, 0x5f, 0x60, 0x61, 0x62, 0x63, 0x64, 0x65, 0x66, 0x67, 0x68, 0x69, 0x6a, 0x6b, 0x6c, 0x6d, 0x6e,
            0x70, 0x71, 0x72, 0x73, 0x74, 0x75, 0x76, 0x77, 0x78, 0x79, 0x7a, 0x7b, 0x7c, 0x7d, 0x7e, 0x7f,
            0x80, 0x81, 0x82, 0x83, 0x84, 0x85, 0x86, 0x87, 0x88, 0x89, 0x8a, 0x8b, 0x8c, 0x8d, 0x8e);
        Admit(7, 0x5c, 0x5d, 0x60, 0x61, 0x62);
        // Onox Castle gauntlet, before the final boss chamber is admitted.
        Admit(5, 0x90, 0x92, 0x93, 0x94, 0x95, 0x96, 0x97, 0x98);
        Admit(4, 0x26, 0xb1);
        Admit(5, 0x6f);
        Admit(4, 0xe7);
        Admit(5, 3, 5, 6, 7, 8, 0x0e, 0xbb, 0xf0);
        Admit(1, 5, 0x98);
        // Ancient Ruins' outdoor Essence chamber shares the group $01 object root.
        Admit(2, 0x98);
        Admit(3, 0x95, 0x91, 0x98);
        Table("opening/supported_object_rooms", rows.ToString());

        rows.Clear().Append("# room\tkind\tposition\ttile\tattribute\tsource\n");
        foreach (var (room, label) in new[] { (0x98, "dinsTroupeVramAndCollisions"), (0x97, "roomTileChangesAfterLoad0e@vramTilesAndCollisions") })
        {
            string source = "code/seasons/roomGfxChanges.s:" + label;
            int p = _symbols[label];
            while (_rom[p] != 0)
            {
                int position = Word(p) - _symbols["w3VramTiles"];
                p += 2;
                for (; _rom[p] != 0; p += 2)
                    rows.Append($"{room:x2}\tmapping\t{position++:x3}\t{HexFields(p, 2)}\t{source}\n");
                p++;
            }
            for (p++; _rom[p] != 0; p++)
                rows.Append($"{room:x2}\tcollision\t{_rom[p] & 127:x3}\t{(_rom[p] >= 128 ? 5 : 15):x2}\t00\t{source}\n");
        }
        const string change = "code/seasons/roomSpecificTileChanges.s:tileReplacement_group0Map";
        int gate = _symbols["tileReplacement_group0Mapd9"];
        foreach (int index in new[] { 7, 14 })
        for (int i = 0; i < 2; i++)
            rows.Append($"d9\tgate-tile\t{_rom[gate + index] + i:x3}\t{_rom[gate + (index == 7 ? 10 : 16)] + (index == 7 ? 0 : i):x2}\t00\t{change}d9\n");
        int tarm = _symbols["tileReplacement_group0Map63"];
        // tileReplacement_group0Map63 writes the same open metatile in two rows on flag80.
        if (_rom[tarm + 6] != 0x21 || _rom[tarm + 9] != 0x3e || _rom[tarm + 13] != 0x2e)
            throw new System.IO.InvalidDataException("tileReplacement_group0Map63: expected gate layout writes.");
        foreach (int index in new[] { 7, 14 })
        for (int i = 0; i < 2; i++)
            rows.Append($"63\tgate-tile\t{_rom[tarm + index] + i:x3}\t{_rom[tarm + 10]:x2}\t00\t{change}63\n");
        int door = _symbols["tileReplacement_group0Map7f"];
        rows.Append($"7f\tseason-tile\t{_rom[door + 7]:x3}\t{_rom[door + 10]:x2}\t{_rom[door + 4]:x2}\t{change}7f\n");
        Table("world/scenery", rows.ToString());

        int rod = _symbols["itemAttributes"] + 7 * 4;
        Table("rod/weapon", "# tile-base\tflags\tcollision\tdamage\thealth\tsource\n" +
            $"{HexFields(_symbols["itemData"] + 22, 2)}\t{_rom[rod]:x2}\t{HexFields(rod + 2, 2)}\tdata/seasons/itemData.s;data/seasons/itemAttributes.s:ITEM_ROD_OF_SEASONS\n");
        rows.Clear().Append("# name\tbytes\tsource\n");
        void Record(string name, string label, int size, string source) =>
            rows.Append($"{name}\t{HexFields(_symbols[label], size).Replace('\t', ',')}\t{source}\n");
        Record("sparkles", "interactionCodee6_state0@sparklesData", 16, "getRodOfSeasons.s:@sparklesData");
        Record("bob", "interactionCodee6_state1@rodOfSeasons@seasonsTable_15_705f", 16, "getRodOfSeasons.s:@@seasonsTable_15_705f");
        Record("swing", "label_07_227@data", 24, "postUpdate.s:updateSwingableItemAnimation.@data");
        Record("oscillation", "objectOscillateZ_body@zOffsets", 8, "seasonsFairy.s:objectOscillateZ_body.@zOffsets");
        Table("rod/native_tables", rows.ToString());

        int move = _symbols["interactionCodec6@state1"], warp = _symbols["interactionCodec6@warpDestVariables"];
        int entry = _symbols["interactionCode12@subid00"];
        const string cave = "herosCaveSwordChest.s:";
        rows.Clear().Append("# key\tvalue\tsource\n");
        rows.Append($"move-wait\t{_rom[move + 26]}\t{cave}@state1\nreturn-wait\t{_rom[_symbols["interactionCodec6@state3"] + 14]}\t{cave}@state3\n");
        rows.Append($"move-speed\t{_rom[move + 22]}\t{cave}SPEED_40\ninput-mask\t{_rom[move + 6]}\t{cave}@state1\n");
        rows.Append($"entry-min-y\t{_rom[entry + 17]}\tdungeonStuff.s:@subid00\nentry-radius\t{_rom[entry + 25]}\tdungeonStuff.s:@subid00\n");
        string[] fields = ["group", "room", "arrival", "position", "source"];
        for (int i = 0; i < fields.Length; i++)
            rows.Append($"warp-{fields[i]}\t{(i == 0 ? _rom[warp] & 7 : _rom[warp + i])}\t{cave}@warpDestVariables\n");
        Table("heros_cave/constants", rows.ToString());
    }
}

using System;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private int DungeonFor(int group, int room)
    {
        int tileset = _files[$"ages/groups/group{group}Tilesets.bin"][room] & 0x7f;
        return _files["ages/metadata/tilesets.bin"][tileset * TilesetSize + 5];
    }

    private void ReadDungeonEntries()
    {
        var entries = new StringBuilder("# dungeon\ttext-id\tutf8-base64\tspinner-state\n");
        var pairs = new StringBuilder("# dungeon\tminiboss-room\tentrance-room\n");
        int initialized = _symbols["interactionCode12@initialized"];
        for (int i = 0; i < 16; i++)
        {
            int id = 0x200 + _rom[_symbols["interactionCode12@dungeonTextIndices"] + i];
            int spinner = _ages ? _rom[_symbols["interactionCode12@initialSpinnerValues"] + i] :
                i == _rom[initialized - 8] ? _rom[initialized - 4] : 0;
            entries.Append($"{i}\t{id:x4}\t{Base64(RawDialogue(id))}\t{spinner:x2}\n");
            if (i < 9) pairs.Append($"{i}\t{HexFields(_symbols["interactionCode7e@dungeonRoomTable"] + i * 2, 2)}\n");
        }
        Table("objects/dungeon_entry_data", entries.ToString());
        Table("objects/miniboss_portal_pairs", pairs.ToString());
        var shared = new StringBuilder("# group\troom\torder\tkind\tid\tsubid\ty\tx\tdungeon\tsource\n");
        foreach (var obj in _placements)
        {
            if (obj.Op is not (1 or 2) || !_ages && (obj.Group != 4 || obj.Room != 0x1c)) continue;
            string? kind = (obj.Id, obj.Sub) switch
            {
                (0x12, 0) => "entry", (0xe2, 1 or 3) => "eye-spawner", (0x7e, 0) => "miniboss-portal", _ => null
            };
            if (kind == null) continue;
            int dungeon = _ages ? DungeonFor(obj.Group, obj.Room) : 1;
            string position = obj.Op == 1 || !_ages && obj.Id == 0xe2 ? "--\t--" : $"{obj.Y:x2}\t{obj.X:x2}";
            string file = _ages ? "mainData.s" : "objects/seasons/mainData.s";
            shared.Append($"{obj.Group}\t{obj.Room:x2}\t{obj.Order}\t{kind}\t{obj.Id:x2}\t{obj.Sub:x2}\t{position}\t{dungeon}\t{file}:{obj.Label}\n");
        }
        Table("objects/dungeon_shared_placements", shared.ToString());
    }

    private void ReadSecretFields()
    {
        const string fields = "index\taddress\tbits\tsource\n";
        var rings = new StringBuilder("# " + fields);
        ReadFields(rings, "", "entry2");
        Table("objects/linked_secret_ring_fields", rings.ToString());
        Spacing("ring", "entry2");
        if (!_ages) return;
        var transfer = new StringBuilder("# stream\t" + fields);
        ReadFields(transfer, "header\t", "header");
        ReadFields(transfer, "body\t", "entry1");
        Table("objects/linked_secret_transfer_fields", transfer.ToString());
        Spacing("transfer", "entry1");

        void ReadFields(StringBuilder rows, string prefix, string entry)
        {
            string label = "secretDataToEncodeTable@" + entry;
            int start = _symbols[label];
            for (int i = 0, p = start + 1; i < _rom[start]; i++, p += 2)
            {
                int address = 0xc600 + _rom[p];
                string variable = _ages ? " / include/wram.s:" + _symbols.Files[label][i].Label : "";
                rows.Append($"{prefix}{i}\t{address:x4}\t{_rom[p + 1]}\tcode/bank3.s:{label}{variable}\n");
            }
        }

        void Spacing(string type, string entry)
        {
            var rows = new StringBuilder("# index\tvalue\tsource\n");
            string label = "convertSecretBufferToText@" + entry;
            for (int i = 0, p = _symbols[label]; ; i++, p++)
            {
                rows.Append($"{i}\t{_rom[p]:x2}\tcode/bank3.s:{label}\n");
                if (_rom[p] == 0) break;
            }
            Table($"objects/linked_secret_{type}_spacing", rows.ToString());
        }
    }
}

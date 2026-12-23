using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using static Oracles.Importer.NativeSymbols;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadSceneTables()
    {
        const string arrays = "scene-array/", placements = "scene-placements/";
        foreach (var (key, records) in _symbols.Files)
        {
            if (key.StartsWith(arrays, StringComparison.Ordinal)) SceneArray(key[arrays.Length..], records);
            else if (key.StartsWith(placements, StringComparison.Ordinal)) ScenePlacements(key[placements.Length..], records);
        }
        if (!_ages) return;
        ReadRemoteMaku();
        ReadSceneRecords();
        ReadEvents();
        var inputs = new StringBuilder("# stream\tindex\tframes\tkeys\tsource\n");
        int stream = 0;
        foreach (var record in _symbols.Files["scene-inputs"])
        {
            stream++;
            int offset = record.Lines[0];
            for (int i = 0; ; i++, offset += 3)
            {
                int frames = Word(offset);
                int keys = frames == ushort.MaxValue ? 0 : _rom[offset + 2];
                inputs.Append($"{stream}\t{i}\t{frames}\t{keys:x2}\t{record.Label}\n");
                if (frames == ushort.MaxValue) break;
            }
        }
        Table("cutscenes/black_tower_ending_inputs", inputs.ToString());
    }

    private void SceneArray(string table, List<Block> records)
    {
        bool words = table == "cutscenes/nayru_rescue_tables";
        string columns = table switch
        {
            "cutscenes/black_tower_seed_tables" or "cutscenes/post_d7_rabbit_tables" => "key\tvalues",
            "npcs/native_tables" => "name\tbytes",
            _ => "profile\tvalues"
        };
        var result = new StringBuilder($"# {columns}\tsource\n");
        foreach (var entry in records)
        {
            string[] identity = entry.Label.Split('\t');
            int pointer = entry.Lines[0];
            result.Append(identity[0]).Append('\t');
            switch (identity[0])
            {
                case "jewel-bridge-torch":
                    int script = _symbols["jewelHelperScript_createBridgeToXJewelMoldorm"];
                    const int bridgeSubId = 0x02;
                    if (Word(_symbols["interactionCode90@scriptTable"] + bridgeSubId * sizeof(ushort)) !=
                        BankSize + (script & BankMask) || _rom[pointer + 13] != 0x06)
                        throw new System.IO.InvalidDataException("Unexpected jewelHelper.s $90:$02 script or PART $06.");
                    int position = (_rom[pointer + 17] & 0xf0) | (_rom[pointer + 21] >> 4);
                    result.Append($"{_rom[pointer + 4]:x2},{position:x2}");
                    break;
                case "jewel-moldorm":
                    int entryPoint = _symbols["jewelHelperScript_XjewelMoldorm"];
                    const int moldormSubId = 0x03;
                    if (Word(_symbols["interactionCode90@scriptTable"] + moldormSubId * sizeof(ushort)) !=
                        BankSize + (entryPoint & BankMask) || _rom[pointer + 5] != 0x4f)
                        throw new InvalidDataException("Unexpected jewelHelper.s $90:$03 script or ENEMY $4f.");
                    result.Append($"{_rom[pointer + 5]:x2},{_rom[pointer + 9]:x2},{_rom[pointer + 13]:x2}");
                    break;
                case "buried-moldorm":
                    const int buried = 0x2b;
                    int radiusY = _rom[_symbols["partData"] + buried * 8 + 2] >> 4;
                    if (_rom[pointer + 31] != 0xee || _rom[pointer + 6] != 0x9a)
                        throw new InvalidDataException("Expected PART $2b var3f bit 5 and Mystery Seed hit $9a.");
                    result.Append($"{PartMode(buried):x2},{radiusY:x2},{_rom[pointer + 27]:x2},{_rom[pointer + 6]:x2}");
                    break;
                case "mr-write-torch":
                    int tile = (_rom[pointer + 20] & 0xf0) | (_rom[pointer + 24] >> 4);
                    result.Append($"{_rom[pointer + 4]:x2},{tile:x2}");
                    break;
                case "repeat-text":
                    int linked = Address(pointer / BankSize, Word(pointer + 4));
                    result.Append($"05{_rom[pointer + 7]:x2},05{_rom[linked + 1]:x2}");
                    break;
                default:
                    bool jumpWords = identity[0] == "monkey-jumps";
                    bool counted = identity[0].StartsWith("zelda-villagers-", StringComparison.Ordinal);
                    int count = counted ? _rom[pointer++] * 4 : entry.Lines[1];
                    for (int i = 0; i < count; i++)
                    {
                        if (i != 0) result.Append(',');
                        int value = jumpWords ? Word(pointer + i * 2) : _rom[pointer + i];
                        result.Append(value.ToString(words ? "x4" : "x2"));
                    }
                    break;
            }
            result.Append('\t').Append(identity[1]).Append('\n');
        }
        Table(table, result.ToString());
    }

    private void ScenePlacements(string name, List<Block> records)
    {
        string columns = name switch
        {
            "black_tower_ending_placements" => "scene\tindex\tid\tsubid\ty\tx",
            "maku_seed_placements" => "scene\torder\tid\tsubid\ty\tx",
            "post_d7_placements" => "scene\torder\tid\tsubid\ty\tx\tvar03",
            "black_tower_escape_placements" => "id\tsubid\ty\tx",
            "keyhole_controllers" => "group\troom\torder\tid\tsubid\tx\ty",
            "companion_forest_rooms" or "fairies_woods_controllers" => "group\troom\torder\tid\tsubid\ty\tx",
            _ => "order\tid\tsubid\ty\tx"
        };
        var result = new StringBuilder($"# {columns}\tsource\n");
        foreach (var entry in records)
        {
            string[] parts = entry.Label.Split('\t');
            var placement = parts.Length == 1
                ? _placements.First(x => x.Line == entry.Lines[0])
                : _objectInstructions.Where(x => x.Key >= entry.Lines[0]).OrderBy(x => x.Key).ElementAt(entry.Lines[1]).Value;
            if (columns.StartsWith("group", StringComparison.Ordinal)) result.Append($"{placement.Group}\t{placement.Room:x2}\t");
            if (columns.StartsWith("scene", StringComparison.Ordinal)) result.Append(parts[0]).Append('\t');
            if (!columns.StartsWith("id", StringComparison.Ordinal)) result.Append(placement.Order).Append('\t');
            result.Append($"{placement.Id:x2}\t{placement.Sub:x2}\t");
            result.Append(name == "keyhole_controllers" ? $"{placement.X:x2}\t{placement.Y:x2}" : $"{placement.Y:x2}\t{placement.X:x2}");
            if (name == "post_d7_placements") result.Append($"\t{placement.Parameter:x2}");
            result.Append('\t').Append(parts[^1]).Append('\n');
        }
        Table("cutscenes/" + name, result.ToString());
    }
}

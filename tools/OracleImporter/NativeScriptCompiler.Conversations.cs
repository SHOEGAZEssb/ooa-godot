using System.Collections;
using System.Buffers.Binary;
using static Oracles.Importer.NativeSymbols;

namespace Oracles.Importer;

internal static partial class NativeIndexCompiler
{
    private static void BindConversations(string folder, Hashtable symbols, NativeSymbols bindings, byte[] rom)
    {
        int At(string label) => symbols[label] is int value ? value :
            throw new InvalidDataException($"Missing conversation symbol {label}.");
        int MainScript(int p) => 0x30000 + (BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(p)) & 0x3fff);
        int Hex(string value) => Convert.ToInt32(value, 16);
        foreach (string name in NativeRomAssets.ConversationSymbols) bindings.Addresses[name] = At(name);
        IEnumerable<string[]> Rows(string table) => File.ReadLines(Path.Combine(folder, "objects", table + ".tsv"))
            .Skip(1).Select(line => line.Split('\t'));
        var main = bindings.Files["objects/ages/mainData.s"].ToDictionary(b => b.Label);
        bindings.Files["companion-gates"] = Rows("companion_barriers").Concat(Rows("companion_tutorials")).Select(row =>
            new Block(row[^1], [main[$"group{row[0]}Map{row[1]}ObjectData"].Lines[int.Parse(row[2])]])).ToList();
        var secretSites = bindings.Files["secret-npcs"] = [];
        foreach (string[] row in Rows("linked_game_npcs"))
        {
            (string symbol, int offset) = (row[2], row[3]) switch
            {
                ("cb", _) => ("interactionCodecb", 16),
                ("d5", _) => ("greatFairy_subid0", 18),
                ("66", _) => ("goronSubid0f", 11),
                ("4e", _) => ("subrosian_subid" + row[3], 9),
                ("3d", _) => ("interactionCode3d@initSubid" + row[3][1], 1),
                ("3b", _) => ("interactionCode3b@initSubid06", 1),
                ("cd", _) => ("interactionCodecd", 11),
                ("d6", _) => ("interactionCoded6", 14),
                _ => throw new InvalidDataException($"Unknown linked NPC {row[2]}:{row[3]}.")
            };
            secretSites.Add(new($"group{row[0]}Map{row[1]}ObjectData|{row[^1]}", [At(symbol) + offset, Hex(row[2]), Hex(row[3])]));
        }

        var messages = bindings.Files["npc-dialogue"] = [];
        foreach (string[] row in Rows("npc_dialogue"))
        {
            int id = Hex(row[0]), sub = Hex(row[1]), state = Hex(row[4]);
            string source = row[7], label = source.Split(':')[^1];
            int operand;
            switch (row[3])
            {
                case "zora-world": operand = At("zora_textIndices") + sub * 4 + state; break;
                case "water-pollution": operand = At("zora_subid1B@textTable") + (sub - 0x13) * 2 + state; break;
                case "current-room-flag": operand = At("hardhatWorkerSubid02Script@alreadySawCutscene") + 2; break;
                case "global-flag" when id == 0xad: operand = At("zelda_state0@initSubid07") + 22; break;
                case "global-flag":
                    operand = MainScript(At(label) + 2) + (id is 0x40 or 0x44 ? 2 : 1);
                    break;
                default:
                    if (label.StartsWith('@')) label = "interactionCode" + row[0] + label;
                    int script = At(label);
                    if (id != 0x4e)
                    {
                        int index = id switch { 0x41 => sub, 0x3a when sub == 8 => state - 4, _ => state };
                        script = MainScript(script + 2 * index);
                        if (rom[script] == 0xcb) script = row[5] == "1" ? MainScript(script + 4) : script + 6;
                    }
                    if (rom[script] != 0x97) throw new InvalidDataException($"Unexpected NPC {id:x2}:{sub:x2} at {script:x}.");
                    operand = script + (id is 0x38 or 0x41 or 0x43 or 0x45 or 0x4e ? 1 : 2);
                    break;
            }
            string route = string.Join('\t', row.Take(6));
            messages.Add(new(route + "|" + source, [operand, Hex(row[6]) >> 8]));
        }
    }
}

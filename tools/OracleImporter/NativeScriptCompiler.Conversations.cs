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
        var companions = DefinitionFields(folder, "companions.bindings").ToLookup(row => row[0]);
        var main = bindings.Files["objects/ages/mainData.s"].ToDictionary(b => b.Label);
        bindings.Files["companion-gates"] = companions["gate"].Select(row =>
            new Block(row[2], [main[row[2].Split(';')[0].Split(':')[1]].Lines[int.Parse(row[1])]])).ToList();
        var secretSites = bindings.Files["secret-npcs"] = [];
        foreach (string[] row in companions["linked"])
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
            secretSites.Add(new($"{row[1]}|{row[^1]}", [At(symbol) + offset, Hex(row[2]), Hex(row[3])]));
        }

        var messages = bindings.Files["npc-dialogue"] = [];
        // these progress hosts share a script pointer table across adjacent subids.
        // one branch per link mode appears only when the script actually tests that mode.
        Progress(1, 0x3a, [3], "villager.s:@subid03ScriptTable");
        Progress(1, 0x3a, [4,5], "villager.s:@subid4And5ScriptTable");
        Progress(1, 0x3b, [1,2], "femaleVillager.s:@subid1And2ScriptTable");
        Progress(1, 0x3c, [2], "boy.s:boySubid02ScriptTable");
        Progress(1, 0x44, [2,3], "miscMan2.s:lynnaMan2ScriptTable");
        for (int sub = 1; sub <= 6; sub++) Progress(1, 0x41, [sub], "miscMan.s:@scriptTable", sub - 1, sub);
        Progress(2, 0x3a, [6,7], "villager.s:@subid6And7ScriptTable");
        Progress(2, 0x38, [0], "pastGirl.s:@scriptTable");
        Progress(2, 0x3b, [5], "femaleVillager.s:@subid5ScriptTable");
        Progress(2, 0x3b, [3,4], "femaleVillager.s:@subid3And4ScriptTable");
        Progress(2, 0x44, [4], "miscMan2.s:pastHoboScriptTable");
        Progress(2, 0x43, [1,2], "pastGuy.s:@subid1And2ScriptTable");
        Add(0x4e, 0, "game-progress-2", 7, "1", "subrosian.s:subrosian_subid00;scripts.s:subrosianInVillageScript_postGame",
            At("subrosianInVillageScript_postGame") + 1);
        Progress(2, 0x3a, [8], "villager.s:@subid08ScriptTable", 4);
        Progress(2, 0x45, [1], "pastOldLady.s:@subid1ScriptTable", 0, 4);
        Global(0x40,0,"soldierSubid00Script");
        Global(0x40,1,"soldierSubid01Script");
        Global(0x44,0,"pastHobo2Script");
        Global(0x42,0,"mustacheManScript");
        Global(0x43,0,"pastGuySubid0Script");
        Add(0xad,7,"global-flag",bindings.Flags.IndexOf("GLOBALFLAG_SAVED_NAYRU"),"*","zelda.s:@initSubid07",
            At("zelda_state0@initSubid07") + 22);
        Add(0x58,2,"current-room-flag",0x80,"*","hardhatWorkerSubid02Script:@alreadySawCutscene",
            At("hardhatWorkerSubid02Script@alreadySawCutscene") + 2);
        for (int sub = 0; sub <= 9; sub++)
        for (int state = 0; state < 3; state++)
            Add(0xab,sub,"zora-world",state,"*","zora.s:zora_textIndices",At("zora_textIndices") + sub * 4 + state);
        for (int sub = 0x13; sub <= 0x1b; sub++)
        for (int state = 0; state < 2; state++)
            Add(0xab,sub,"water-pollution",state,"*","zora.s:@textTable",At("zora_subid1B@textTable") + (sub - 0x13) * 2 + state);

        void Global(int id, int sub, string label)
        {
            int script = MainScript(At(label) + 2);
            Add(id, sub, "global-flag", bindings.Flags.IndexOf("GLOBALFLAG_0b"), "*", "scripts.s:" + label,
                script + (id is 0x40 or 0x44 ? 2 : 1));
        }

        void Progress(int table, int id, int[] subs, string source, int first = 0, int end = 0)
        {
            string label = source.Split(':')[^1];
            if (label.StartsWith('@')) label = $"interactionCode{id:x2}" + label;
            if (end == 0) end = table == 1 ? 6 : 8;
            for (int state = first; state < end; state++)
            {
                int index = id switch { 0x41 => subs[0], 0x3a when subs[0] == 8 => state - 4, _ => state };
                int entry = MainScript(At(label) + 2 * index);
                bool branch = rom[entry] == 0xcb;
                for (int linked = 0; linked <= (branch ? 1 : 0); linked++)
                foreach (int sub in subs)
                {
                    int script = branch ? linked == 1 ? MainScript(entry + 4) : entry + 6 : entry;
                    if (rom[script] != 0x97) throw new InvalidDataException($"Unexpected NPC {id:x2}:{sub:x2} at {script:x}.");
                    Add(id,sub,"game-progress-" + table,state,branch ? linked.ToString() : "*",source,
                        script + (id is 0x38 or 0x41 or 0x43 or 0x45 ? 1 : 2));
                }
            }
        }

        void Add(int id, int sub, string type, int state, string linked, string source, int operand)
        {
            // low-index text opcodes use the high byte loaded by the actor's initializer.
            // full text operands store it immediately before the low byte.
            int bank = id switch
            {
                0x3a or 0x3b or 0x3c or 0x44 or 0x40 => rom[operand - 1],
                0x41 or 0x43 => rom[At($"interactionCode{id:x2}@initGraphicsIncStateAndLoadScript") + 7],
                0x38 => rom[At("interactionCode38@state0") + 10],
                0x4e => rom[At("subrosian_subid00@state0") + 10],
                0x45 => rom[At("interactionCode45@initGraphicsTextAndScript") + 7],
                0x42 => rom[At("interactionCode42@initGraphicsAndScript") + 7],
                0xad => rom[At("zelda_state0@actAsGenericNpc") + 5],
                0x58 => rom[At("interactionCode58@loadScriptAndInitGraphics") + 7],
                0xab => rom[At("zora_commonInit") + 12],
                _ => throw new InvalidDataException($"Missing NPC text bank {id:x2}.")
            };
            messages.Add(new($"{id:x2}\t{sub:x2}\t*\t{type}\t{state:x2}\t{linked}|{source}", [operand, bank]));
        }
    }
}

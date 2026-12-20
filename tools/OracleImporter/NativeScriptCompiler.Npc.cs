using System.Collections;
using System.Buffers.Binary;
using static Oracles.Importer.NativeSymbols;

namespace Oracles.Importer;

internal static partial class NativeIndexCompiler
{
    private static void BindNpcDispatch(string game, string folder, Hashtable symbols, NativeSymbols bindings, byte[] rom)
    {
        int At(string label) => symbols[label] is int value ? value :
            throw new InvalidDataException($"Missing {game} NPC symbol {label}.");
        void Bind(string name) => bindings.Addresses[name] = At(name);
        foreach (string name in new[] { "interactionCode28@scriptTable", "interactionCode2b@scriptTable", "childScriptTable",
            "childDetermineAnimationBase@animations", "childHyperactiveMovementAngles" }) Bind(name);
        for (int i = 0; i < 5; i++) Bind("childLoadPositionListPointer@list" + i);

        var names = bindings.Files["npc-script-names"] = [];
        void Script(string name)
        {
            int scriptBank = game == "ages" ? 0x0c : 0x0b;
            int at = symbols[$"bank:{scriptBank:x2}:{name}"] is int local ? local : At(name);
            if (!names.Any(entry => entry.Label == name)) names.Add(new(name, [at]));
        }
        for (int i = 0; i < (game == "ages" ? 4 : 3); i++) Script("bipinScript" + i);
        for (int i = 0; i < 10; i++) Script("blossomScript" + i);
        Script("childScript00");
        for (int stage = 4; stage <= 9; stage++)
        {
            string[] variants = stage < 7 ? ["hyperactive", "shy", "curious"] : ["slacker", "warrior", "arborist", "singer"];
            foreach (string variant in variants) Script($"childScript_stage{stage}_{variant}");
        }
        if (game == "ages")
        {
            BindConversations(folder, symbols, bindings, rom);
            return;
        }

        int Misc(int id, int state)
        {
            int root = At("miscNPC_scriptTable");
            int p = BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(root + 2 * (id - 0x24)));
            return (root & ~0x3fff) + (p & 0x3fff) + 2 * state;
        }
        var selectors = bindings.Files["npc-script-selectors"] = [];
        var labels = bindings.Scripts.Single(t => t.Path == "npcs/commands.tsv").Sites
            .Select(s => s.Program).Distinct(StringComparer.Ordinal).ToDictionary(name => At(name) & 0x3fff);
        foreach (string[] rule in DefinitionFields(folder, "selectors.bindings"))
        {
            string source = rule[2];
            int id = Convert.ToInt32(rule[1], 16), variant = Convert.ToInt32(rule[3], 16);
            if (rule[0] == "select")
            {
                foreach (string value in rule[4].Split(',')) Slot(id, variant, int.Parse(value), source, null);
                continue;
            }
            int state = int.Parse(rule[4]);
            switch (rule[0])
            {
                case "direct": Slot(id, variant, state, source, rule[5]); break;
                case "states":
                    for (int i = 0; i < int.Parse(rule[5]); i++) Slot(id, variant, state + i, source, null);
                    break;
                case "variants":
                    for (int i = 0; i < int.Parse(rule[5]); i++) Slot(id, variant + i, state, source, null);
                    break;
                default: throw new InvalidDataException($"Unknown NPC selector {rule[0]}.");
            }
        }

        void Slot(int id, int variant, int state, string source, string? direct)
        {
            string label = source.Split(':')[^1];
            int Table() => symbols[$"interactionCode{id:x2}"] is int actor &&
                symbols[$"bank:{actor / 0x4000:x2}:{label}"] is int local ? local : At(label);
            int pointer = source switch
            {
                _ when direct != null => 0,
                _ when source.StartsWith("miscNpcs.s:", StringComparison.Ordinal) => Misc(id, state),
                _ => id switch
                {
                    // ld hl,script immediately precedes jp interactionSetScript.
                    0x71 => At(variant switch
                    {
                        0 => "companionScript_subid01",
                        2 => "companionScript_subid02@func_6d72",
                        3 => "companionScript_subid03@state2",
                        5 => "companionScript_subid07",
                        6 => "companionScript_subid06@state1",
                        _ => throw new InvalidDataException($"Unknown companion script $71:${variant:x2}.")
                    }) - 5,
                    0x3b => At(state == 0 ? "interactionCode3b@biggoronColdNotHealed" : "interactionCode3b@biggoronColdHealed") + 2 * variant,
                    0x8d => At("interactionCode8d@masterDiverScripts") + 2 * state,
                    0x9d when variant == 2 => Table() + 16,
                    0x30 or 0x40 or 0x44 or 0x76 or 0x81 or 0x99 or 0xb1 or 0xb8 or 0xbc or 0xbd or 0xbe => Table() + 2 * variant,
                    _ => Table() + 2 * state
                }
            };
            string slot = $"{id:x2}\t{variant:x2}\t{state}\t{source}";
            if (direct != null)
            {
                _ = At(direct);
                selectors.Add(new(slot + "\t" + direct, []));
            }
            else
            {
                int target = BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(pointer)) & 0x3fff;
                if (!labels.TryGetValue(target, out string? name))
                    throw new InvalidDataException($"Unbound NPC {id:x2} dispatch {target:x4} at {pointer:x}.");
                Script(name);
                selectors.Add(new(slot, [pointer]));
            }
        }
    }
}

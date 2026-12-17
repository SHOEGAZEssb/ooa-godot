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
        foreach (string name in File.ReadLines(Path.Combine(folder, "cutscenes/family_actor_scripts.tsv")).Skip(1))
            Script(name.Split('\t')[2]);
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
        foreach (string line in File.ReadLines(Path.Combine(folder, "npcs/selectors.tsv")).Skip(1))
        {
            // actor, variant and state identify the host slot. Native dispatch tables supply
            // script pointers. Direct host entries retain a single named method binding.
            string[] row = line.Split('\t');
            int id = Convert.ToInt32(row[0], 16), variant = Convert.ToInt32(row[1], 16), state = int.Parse(row[2]);
            string source = row[4], label = source.Split(':')[^1];
            int Table() => symbols[$"interactionCode{id:x2}"] is int actor &&
                symbols[$"bank:{actor / 0x4000:x2}:{label}"] is int local ? local : At(label);
            int pointer = source switch
            {
                _ when source.StartsWith("scripts/", StringComparison.Ordinal) || source.StartsWith("object_code/", StringComparison.Ordinal) => 0,
                _ when source.StartsWith("miscNpcs.s:", StringComparison.Ordinal) => Misc(id, state),
                _ => id switch
                {
                    0x71 => At(variant == 3 ? "companionScript_subid03@state2" : "companionScript_subid01") - 5,
                    0x3b => At(state == 0 ? "interactionCode3b@biggoronColdNotHealed" : "interactionCode3b@biggoronColdHealed") + 2 * variant,
                    0x8d => At("interactionCode8d@masterDiverScripts") + 2 * state,
                    0x9d when variant == 2 => Table() + 16,
                    0x30 or 0x40 or 0x44 or 0x81 or 0x99 or 0xb1 or 0xb8 or 0xbc or 0xbd or 0xbe => Table() + 2 * variant,
                    _ => Table() + 2 * state
                }
            };
            string slot = $"{id:x2}\t{variant:x2}\t{state}\t{source}";
            if (pointer == 0)
            {
                _ = At(row[3]);
                selectors.Add(new(slot + "\t" + row[3], []));
            }
            else
            {
                Script(row[3]);
                if ((BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(pointer)) & 0x3fff) != (At(row[3]) & 0x3fff))
                    throw new InvalidDataException($"Unexpected NPC {id:x2} target for {row[3]} at {pointer:x}.");
                selectors.Add(new(slot, [pointer]));
            }
        }
    }
}

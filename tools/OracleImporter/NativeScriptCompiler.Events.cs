using System.Collections;
using static Oracles.Importer.NativeSymbols;

namespace Oracles.Importer;

internal static partial class NativeIndexCompiler
{
    private static void BindEvents(string folder, Hashtable symbols, NativeSymbols bindings, byte[] rom)
    {
        foreach (string label in NativeRomAssets.EventSymbols.Concat(NativeRomAssets.StorySymbols)
            .Concat(NativeRomAssets.ExtraSymbols).Concat(NativeRomAssets.QuestSymbols))
            bindings.Addresses[label] = symbols[label] is int value ? value :
                throw new InvalidDataException($"Missing event symbol {label}.");
        var events = DefinitionFields(folder, "events.bindings").Chunk(2).ToDictionary(pair => pair[0][1]);
        foreach (string name in NativeRomAssets.Events.Concat(NativeRomAssets.StoryEvents).Concat(NativeRomAssets.QuestEvents))
        {
            var definition = events[name];
            string[] eventFields = definition[0], columns = definition[1];
            if (eventFields[0] != "event" || columns[0] is not ("columns" or "escaped"))
                throw new InvalidDataException($"Invalid event definition {name}.");
            string header = "# " + string.Join(columns[0] == "escaped" ? "`t" : "\t", columns.Skip(1));
            string location = eventFields[2], sprite = eventFields[3] == "-" ? "" : eventFields[3];
            var sheet = eventFields.Skip(4).Select(key => ScriptAnimation(key, "ages", symbols, rom)).ToList();
            bindings.EventAnimations.Add(name, sheet);
            bindings.Files["event/" + name] = [new Block(header, []), new Block(location, []), new Block(sprite, [])];
        }
    }
}

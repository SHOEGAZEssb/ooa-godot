using System.Collections;
using static Oracles.Importer.NativeSymbols;

namespace Oracles.Importer;

internal static partial class NativeIndexCompiler
{
    private static void BindEvents(string folder, Hashtable symbols, NativeSymbols bindings)
    {
        foreach (string label in NativeRomAssets.EventSymbols.Concat(NativeRomAssets.StorySymbols)
            .Concat(NativeRomAssets.ExtraSymbols).Concat(NativeRomAssets.QuestSymbols))
            bindings.Addresses[label] = symbols[label] is int value ? value :
                throw new InvalidDataException($"Missing event symbol {label}.");
        foreach (string name in NativeRomAssets.Events.Concat(NativeRomAssets.StoryEvents).Concat(NativeRomAssets.QuestEvents))
        {
            string table = "cutscenes/" + name + (name == "bomb_upgrade_fairy" ? "" : "_event");
            string[] lines = File.ReadAllLines(Path.Combine(folder, table + ".tsv"));
            string[] fields = lines[1].Split('\t');
            var sheet = new List<NativeAnimation>();
            foreach (string field in fields)
            {
                if (name == "moosh_rescue" && field == fields[28]) continue;
                if (field.Length == 0 || !char.IsAsciiDigit(field[0]) || !field.Contains('@')) continue;
                if (TryBindAnimation(bindings, field, out var animation)) sheet.Add(animation);
                else throw new InvalidDataException($"Unsupported animation in {table}.");
            }
            string sprite = fields.FirstOrDefault(x => x.StartsWith("spr_", StringComparison.Ordinal)) ?? "";
            string location = $"group{fields[0]}Map{fields[1]}ObjectData";
            bindings.EventAnimations.Add(name, sheet);
            bindings.Files["event/" + name] = [new Block(lines[0], []), new Block(location, []), new Block(sprite, [])];
        }
    }
}

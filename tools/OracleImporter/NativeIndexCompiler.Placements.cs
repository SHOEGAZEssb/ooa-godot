using System.Text.RegularExpressions;

namespace Oracles.Importer;

internal static partial class NativeIndexCompiler
{
    // Selectors describe the port's named handlers and ordered subsets.
    // The runtime reads message bodies and object operands from the ROM.
    private static IEnumerable<string[]> Selectors(string folder, string file, string header)
    {
        string path = Path.Combine(folder, file);
        using var reader = File.OpenText(path);
        if (reader.ReadLine() != "# " + header) throw new InvalidDataException($"Invalid selector header in {path}.");
        int count = header.Split('\t').Length;
        for (int line = 2; reader.ReadLine() is string row; line++)
        {
            string[] fields = row.Split('\t');
            if (fields.Length != count || fields.Any(string.IsNullOrEmpty))
                throw new InvalidDataException($"{path}:{line} expected {count} fields.");
            yield return fields;
        }
    }

    internal static void BindPlacements(string folder, NativeSymbols bindings)
    {
        var main = bindings.Files["objects/ages/mainData.s"].ToDictionary(block => block.Label);
        var selections = Selectors(folder, "placements.tsv", "table\tgroup-room\torder\thandler\tcondition")
            .ToLookup(fields => fields[0], StringComparer.Ordinal);
        if (!NativeSymbols.PlacementTables.ToHashSet(StringComparer.Ordinal).SetEquals(selections.Select(s => s.Key)))
            throw new InvalidDataException("Placement selectors do not match the supported tables.");
        foreach (string name in NativeSymbols.PlacementTables)
        {
            var rows = bindings.Files["placements/" + name] = [];
            foreach (string[] fields in selections[name])
            {
                string room = fields[1];
                if (!Regex.IsMatch(room, "^[0-7][0-9a-f]{2}$") ||
                    !main.TryGetValue($"group{room[0]}Map{room[1..]}ObjectData", out var block) ||
                    !int.TryParse(fields[2], out int order) || (uint)order >= block.Lines.Count)
                    throw new InvalidDataException($"Missing {name} placement 0x{room} at index {fields[2]}.");
                bool hasHandler = name.EndsWith("_objects", StringComparison.Ordinal) || name == "shared_interactions";
                if (fields.Skip(3).Any(field => hasHandler ? !Regex.IsMatch(field, "^[a-z][a-z0-9-]+$") : field != "-"))
                    throw new InvalidDataException($"Invalid placement handler in {name} at 0x{room}.");
                rows.Add(new(hasHandler ? fields[3] + "/" + fields[4] : "", [block.Lines[order]]));
            }
        }
    }

    internal static void BindDialogue(string folder, NativeSymbols bindings)
    {
        foreach (var group in Selectors(folder, "dialogue.tsv", "table\tcolumns\tseparator\tmessage-ids\tsource")
            .GroupBy(fields => fields[0], StringComparer.Ordinal))
        {
            var schema = group.First();
            string separator = schema[2] switch
            {
                "escaped" => "`t", "tab" => "\t",
                _ => throw new InvalidDataException($"Unknown separator for {group.Key}.")
            };
            if (!Regex.IsMatch(group.Key, @"^\w+/\w+$") ||
                !Regex.IsMatch(schema[1], @"^(text-id|id) ((position|text-position|textbox-position) )?(message|text|utf8)-base64( source)?$"))
                throw new InvalidDataException($"Invalid dialogue schema for {group.Key}.");
            string header = "# " + schema[1].Replace(" ", separator);
            var table = new NativeSymbols.DialogueTable(group.Key + ".tsv", header, []);
            foreach (string[] row in group)
            {
                string origin = row[4] == "-" ? "" : row[4];
                if (schema[1] != row[1] || schema[2] != row[2] ||
                    row[1].EndsWith(" source", StringComparison.Ordinal) != (origin.Length != 0) ||
                    (origin.Length != 0 && !origin.Contains('/') && !origin.Contains(".s:")))
                    throw new InvalidDataException($"Invalid dialogue source in {group.Key}.");
                foreach (string range in row[3].Split(','))
                {
                    if (!Regex.IsMatch(range, "^[0-9a-f]{4}(-[0-9a-f]{4})?$"))
                        throw new InvalidDataException($"Invalid message selector {range} in {group.Key}.");
                    int first = Convert.ToInt32(range[..4], 16), last = Convert.ToInt32(range[^4..], 16);
                    if (last < first) throw new InvalidDataException($"Reversed message range {range} in {group.Key}.");
                    for (int id = first; id <= last; id++)
                        table.Entries.Add(((ushort)id, origin.Replace("{id}", id.ToString("x4"))));
                }
            }
            bindings.Dialogue.Add(table);
        }
    }
}

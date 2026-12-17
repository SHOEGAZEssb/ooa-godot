using System.Text.RegularExpressions;

namespace Oracles.Importer;

internal static partial class NativeIndexCompiler
{
    // the port binds selected source instructions to named handlers in a curated order.
    // preserve that dispatch and the debug location, never the object's operands.
    private static void BindPlacements(string folder, NativeSymbols bindings)
    {
        var main = bindings.Files["objects/ages/mainData.s"].ToDictionary(block => block.Label);
        foreach (string name in NativeSymbols.PlacementTables)
        {
            var rows = bindings.Files["placements/" + name] = [];
            foreach (string line in File.ReadLines(Path.Combine(folder, "objects", name + ".tsv")).Skip(1))
            {
                string[] fields = line.Split('\t');
                string label = $"group{fields[0]}Map{fields[1]}ObjectData";
                int location = main[label].Lines[int.Parse(fields[2])];
                string handler = "";
                if (name.EndsWith("_objects", StringComparison.Ordinal) || name == "shared_interactions")
                {
                    if (!Regex.IsMatch(fields[3], "^[a-z][a-z0-9-]+$") || !Regex.IsMatch(fields[8], "^[a-z][a-z0-9-]+$"))
                        throw new InvalidDataException($"Invalid placement handler in {name}.");
                    handler = fields[3] + "/" + fields[8];
                }
                rows.Add(new(handler, [location]));
            }
        }
    }
}
